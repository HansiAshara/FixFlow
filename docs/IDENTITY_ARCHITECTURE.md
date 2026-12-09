# FixFlow – Identity Architecture & Refresh Token Specification

This document details the Identity domain model, refresh token mechanics, database schema, lifecycle state machine, and security invariants implemented in FixFlow.

---

## 1. Architectural Overview

FixFlow enforces a **Modular Monolith** architecture. The **Identity Module** (`apps/api/Modules/Identity`) serves as the sole authoritative boundary for user authentication, credential verification, and token lifecycle management.

Key invariants:
- Direct database mutations to Identity tables from other modules are prohibited.
- User identity is represented across domains via immutable `Guid` identifiers (`UserId`, `ReporterId`, `TechnicianId`).
- Domain logic is decoupled from persistence infrastructure.
- Raw refresh tokens are **never** persisted in the database; only cryptographic hashes (SHA-256) are stored.

---

## 2. Refresh Token Domain Entity

The `RefreshToken` entity resides at `apps/api/Modules/Identity/Domain/RefreshToken.cs` and inherits from `Entity<Guid>`.

### Entity Definition & Encapsulation

```csharp
namespace FixFlow.Api.Modules.Identity.Domain;

public class RefreshToken : Entity<Guid>
{
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; private set; }
    public string? CreatedByIp { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? ReplacedByTokenHash { get; private set; }
    public string? ReasonRevoked { get; private set; }

    // Evaluated state properties
    public bool IsExpired => DateTime.UtcNow >= ExpiresAtUtc;
    public bool IsRevoked => RevokedAtUtc != null;
    public bool IsActive => !IsRevoked && !IsExpired;
}
```

### Domain Invariants & Business Rules

1. **User Association**: A refresh token must strictly belong to an existing application user (`UserId != Guid.Empty`).
2. **Hash Integrity**: The `TokenHash` property is required and cannot be empty or whitespace.
3. **UTC Consistency**: All temporal attributes (`CreatedAtUtc`, `ExpiresAtUtc`, `RevokedAtUtc`, `UpdatedAtUtc`) are strictly stored and compared in UTC (`DateTimeKind.Utc`).
4. **Auditable Revocation**: Revocation is explicit. Calling `Revoke(reason, replacedByTokenHash)` sets `RevokedAtUtc = DateTime.UtcNow`, records the audit reason, and marks the entity updated.
5. **No Double Revocation**: Attempting to revoke an already revoked token throws an `InvalidOperationException`.
6. **Controlled Rotation**: Token rotation via `Rotate(replacementTokenHash, reason)` ensures that:
   - The token is active (not revoked and not expired).
   - An expired token cannot be rotated (`InvalidOperationException`).
   - An already revoked token cannot be rotated (`InvalidOperationException`).
   - The relationship between the retired token and the new replacement token is permanently preserved via `ReplacedByTokenHash`.

---

## 3. Database Schema & Persistence

The table `refresh_tokens` is managed via Entity Framework Core migrations (`AddRefreshTokensTable`), preserving the original `InitialCreate` baseline.

### PostgreSQL Table Schema (`refresh_tokens`)

| Column Name | Data Type | Nullable | Description / Constraints |
| :--- | :--- | :---: | :--- |
| `Id` | `uuid` | No | Primary Key (`PK_refresh_tokens`) |
| `UserId` | `uuid` | No | Foreign Key to `AspNetUsers.Id` (`ON DELETE CASCADE`) |
| `TokenHash` | `varchar(128)` | No | SHA-256 hash of the refresh token. Unique index |
| `ExpiresAtUtc` | `timestamp with time zone` | No | Token expiration timestamp in UTC |
| `CreatedByIp` | `varchar(50)` | Yes | IP address of the client issuing the token request |
| `RevokedAtUtc` | `timestamp with time zone` | Yes | Timestamp when the token was revoked |
| `ReplacedByTokenHash` | `varchar(128)` | Yes | SHA-256 hash of the replacement token (RTR audit trail) |
| `ReasonRevoked` | `varchar(256)` | Yes | Reason for revocation (e.g. `Rotated`, `UserLogout`, `CompromiseDetected`) |
| `CreatedAtUtc` | `timestamp with time zone` | No | Timestamp of creation in UTC |
| `UpdatedAtUtc` | `timestamp with time zone` | Yes | Timestamp of last modification in UTC |

### Indexes

```sql
CREATE UNIQUE INDEX "IX_refresh_tokens_TokenHash" ON refresh_tokens ("TokenHash");
CREATE INDEX "IX_refresh_tokens_UserId" ON refresh_tokens ("UserId");
```

---

## 4. Token Lifecycle State Machine

```
               [ Create Token ]
                      │
                      ▼
               ┌──────────────┐
               │    ACTIVE    │
               └──────┬───────┘
                      │
         ┌────────────┼────────────┐
         │            │            │
         ▼            ▼            ▼
   [ User Logout /    [ Token     [ Clock Reaches ]
   Admin Ban ]        Rotation ]  ExpiresAtUtc
         │            │            │
         ▼            ▼            ▼
   ┌───────────┐ ┌──────────┐ ┌─────────┐
   │  REVOKED  │ │ ROTATED  │ │ EXPIRED │
   │ (Manual)  │ │ (Revoked)│ │         │
   └───────────┘ └──────────┘ └─────────┘
         │            │
         ▼            ▼
   [ Replay Attempt Detected ] ──► [ Token Family Revocation ]
```

### State Transitions

- **ACTIVE**: `RevokedAtUtc == null && DateTime.UtcNow < ExpiresAtUtc`.
- **EXPIRED**: `DateTime.UtcNow >= ExpiresAtUtc`. Token cannot be rotated or used to issue access tokens.
- **REVOKED**: `RevokedAtUtc != null`. Token was manually invalidated (logout) or replaced during rotation.
- **REPLAY DETECTED**: If a token with `RevokedAtUtc != null` is presented to `/api/auth/refresh`, the system triggers an emergency **Token Family Revocation**, revoking all active refresh tokens for the compromised user account.

---

## 5. Refresh Token Rotation (RTR) & Security Mechanics

1. **Cryptographic Generation**:
   - The API generates a cryptographically secure 64-byte random sequence (using `RandomNumberGenerator`).
   - The plain token is returned only once to the client in the HTTP response.
   - The database stores only `SHA-256(plainToken)`.
2. **Single-Use Rotation**:
   - When the client exchanges a refresh token for a new access token, the current refresh token is immediately invalidated (`Revoke("Rotated", newHash)`).
   - A new refresh token is issued and persisted.
3. **Breach Mitigation (Token Reuse Detection)**:
   - If an attacker obtains an in-flight refresh token and uses it after the legitimate client has rotated it, the incoming token will match a `REVOKED` record.
   - The server detects the reuse anomaly, assumes client credential compromise, and invalidates all remaining active tokens for that `UserId`.

---

## 6. Secure Refresh Token Generation

Refresh token generation is isolated behind `IRefreshTokenGenerator` (`apps/api/Modules/Identity/Application/IRefreshTokenGenerator.cs`) and implemented by `RefreshTokenGenerator` (`apps/api/Modules/Identity/Infrastructure/Security/RefreshTokenGenerator.cs`).

### Component Responsibility

- `RefreshTokenGenerator` is solely responsible for generating high-entropy, URL-safe opaque refresh token strings (`GenerateToken()`).
- It is stateless and independent of HTTP requests, endpoints, JWT signing, hashing, and database persistence.
- Intermediate stack-allocated byte buffers are zeroed immediately after encoding (`CryptographicOperations.ZeroMemory`), and generated tokens are never logged.

### Security Design Rationale

1. **Why Cryptographically Secure Randomness is Required**:
   - Refresh tokens are long-lived bearer credentials. If an attacker can predict or guess future or existing token values, they can forge sessions and obtain new access tokens without knowing the user's password.
2. **Why `RandomNumberGenerator` is Used Instead of `System.Random`**:
   - `System.Random` is a deterministic pseudo-random number generator (PRNG) designed for statistical simulation, not security; observing outputs or knowing the seed allows an attacker to predict subsequent values.
   - `System.Security.Cryptography.RandomNumberGenerator` delegates to the operating system's cryptographically secure PRNG (CSPRNG), making generated byte sequences computationally infeasible to predict.
3. **Why 64 Random Bytes Are Generated**:
   - 64 bytes provide **512 bits of entropy**, giving an astronomical search space ($2^{512}$) that renders brute-force and collision attacks infeasible even at large scale.
4. **Why Base64URL Encoding (`System.Buffers.Text.Base64Url`) is Used**:
   - Raw cryptographic bytes cannot be safely transmitted in JSON payloads, HTTP headers, cookies, or query parameters without encoding.
   - Standard Base64 uses `+`, `/`, and `=` padding characters, which can be mangled or require percent-encoding in URLs and cookies.
   - Unpadded Base64URL replaces `+` with `-` and `/` with `_` and omits `=`, yielding an 86-character URL-safe string with zero loss of entropy.

---

## 7. Migration History

| Migration | Timestamp | Description |
| :--- | :--- | :--- |
| `InitialCreate` | `20261004102801` | Baseline ASP.NET Identity tables and core domain tables |
| `AddRefreshTokensTable` | `20261118174044` | Adds `refresh_tokens` table with foreign key to `AspNetUsers`, unique index on `TokenHash`, and cascade deletion |
