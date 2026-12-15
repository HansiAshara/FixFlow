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
# FixFlow – Task 1.2.4.1: Implement Refresh Token Persistence

Act as a senior .NET backend engineer implementing the refresh-token persistence layer in FixFlow.

## Objective

Implement a small, maintainable persistence abstraction for the existing `RefreshToken` domain entity using EF Core and the existing `FixFlowDbContext`.

The architecture inspection is complete. Follow its findings and existing project conventions.

## 1. Create IRefreshTokenStore

Create:

`apps/api/Modules/Identity/Application/IRefreshTokenStore.cs`

Define these methods:

```csharp
Task AddAsync(
    RefreshToken refreshToken,
    CancellationToken cancellationToken = default);

Task<RefreshToken?> GetByHashAsync(
    string tokenHash,
    CancellationToken cancellationToken = default);

Task SaveChangesAsync(
    CancellationToken cancellationToken = default);
```

Use the appropriate namespace and imports.

The interface belongs to the Application layer and must not depend on EF Core types.

## 2. Implement RefreshTokenStore

Create:

`apps/api/Modules/Identity/Infrastructure/Persistence/RefreshTokenStore.cs`

Requirements:

- Implement `IRefreshTokenStore`.
- Inject `FixFlowDbContext`.
- Use `FixFlowDbContext.RefreshTokens`.
- `AddAsync` should add the entity to the DbContext without independently saving changes.
- `GetByHashAsync` should retrieve by `TokenHash` and return a tracked entity.
- `SaveChangesAsync` should delegate to the DbContext.
- Pass cancellation tokens through to EF Core operations.
- Follow existing naming, namespace and coding conventions.

Do not introduce a generic repository or additional abstraction.

## 3. Register Dependency Injection

Modify:

`apps/api/Program.cs`

Register:

```csharp
builder.Services.AddScoped<IRefreshTokenStore, RefreshTokenStore>();
```

Place it in the appropriate Identity service-registration section.

Ensure there are no duplicate registrations.

## 4. Integration Tests

Create:

`tests/FixFlow.IntegrationTests/Identity/RefreshTokenPersistenceTests.cs`

Follow the existing `FixFlowWebApplicationFactory` and integration-test conventions.

Use PostgreSQL and the existing test database setup.

Cover these behaviours:

1. **Persistence and retrieval**
   - Create a valid test user.
   - Create a refresh token using `RefreshToken.Create(...)`.
   - Persist it using `AddAsync` and `SaveChangesAsync`.
   - Retrieve it using `GetByHashAsync`.
   - Verify the stored token hash, user ID and expiry.

2. **Domain update persistence**
   - Retrieve a tracked refresh token.
   - Call its domain `Revoke(...)` method.
   - Call `SaveChangesAsync`.
   - Verify the revocation timestamp, reason and updated timestamp are persisted.

3. **Unique token hash constraint**
   - Attempt to persist two refresh-token records with the same token hash.
   - Verify that the database unique constraint rejects the duplicate.

4. **User relationship**
   - Verify that a refresh token cannot reference a nonexistent user.
   - Verify that deleting a user cascades to their associated refresh-token records, if consistent with the existing test setup.

Use isolated test data and clean up appropriately.

Do not create tests that depend on a running external production database.

## 5. Documentation

Update:

`docs/IDENTITY_ARCHITECTURE.md`

Document:

- The purpose of `IRefreshTokenStore`.
- The Infrastructure implementation.
- How refresh-token hashes are persisted and retrieved.
- Why raw refresh tokens are not stored in the database.
- How tracked entities allow domain revocation changes to be persisted.

## Strict Scope Restrictions

This task is ONLY for refresh-token persistence.

Do not:

- Modify `AuthEndpoints.cs`.
- Change `AuthResponse`.
- Implement refresh-token issuance.
- Implement refresh endpoints.
- Implement token rotation.
- Implement token reuse detection.
- Implement logout or revocation endpoints.
- Add `RevokeAllActiveForUserAsync`.
- Change database entities, configurations or migrations.
- Change JWT validation or token-generation logic.
- Modify unrelated modules.
- Upgrade .NET.

Reuse the existing `RefreshToken`, `IRefreshTokenGenerator`, `IRefreshTokenHasher` and `FixFlowDbContext` implementations.

Follow AGENTS.md and existing project conventions.

## Verification

Run:

1. Release solution build.
2. Unit tests.
3. Architecture tests.
4. Refresh-token persistence integration tests, if PostgreSQL is available.
5. Formatting verification.

Clearly distinguish integration tests that actually executed from tests that only compiled.

## Final Report

Provide:

1. Files created and modified.
2. Explanation of the store interface and implementation.
3. Dependency injection registration.
4. Integration tests and their results.
5. Build, unit, architecture and formatting results.
6. Any remaining concerns.
7. Confirmation that no unrelated tasks were implemented.

Stop after Task 1.2.4.1. Do not proceed to refresh-token issuance or any subsequent task.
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

## 7. Secure Refresh Token Hashing

Refresh token hashing is abstracted via `IRefreshTokenHasher` (`apps/api/Modules/Identity/Application/IRefreshTokenHasher.cs`) and implemented by `RefreshTokenHasher` (`apps/api/Modules/Identity/Infrastructure/Security/RefreshTokenHasher.cs`).

### Component Responsibilities

- **`IRefreshTokenHasher`**: Defines the application-layer contract (`string HashToken(string token)`) for converting raw opaque refresh tokens into deterministic digests without exposing hashing details to use cases.
- **`RefreshTokenHasher`**:
  - Validates that the input token is non-null, non-empty, and non-whitespace via `ArgumentException.ThrowIfNullOrWhiteSpace(token)` without echoing the raw token in exception messages or logs.
  - Converts the token to UTF-8 bytes, computes the SHA-256 digest via `SHA256.HashData()`, and returns a 64-character lowercase hexadecimal string via `Convert.ToHexStringLower()`.
  - Clears temporary byte buffers in a `finally` block using `CryptographicOperations.ZeroMemory()`.
  - Operates statelessly and independently of database persistence and HTTP endpoints.

### Security Design Rationale

1. **Purpose of Refresh Token Hashing & Never Storing Raw Tokens**:
   - Storing raw refresh tokens in PostgreSQL creates a high-impact credential exposure risk: if database backups, logs, or read replicas leak, attackers could immediately impersonate active user sessions.
   - Hashing tokens before storage ensures compromised database records cannot be replayed directly as bearer tokens.
2. **Why SHA-256 is Appropriate for High-Entropy Refresh Tokens**:
   - Refresh tokens generated by `RefreshTokenGenerator` contain 64 bytes (512 bits) of CSPRNG entropy, so precomputation, dictionary, and brute-force attacks against unsalted SHA-256 digests are computationally infeasible.
3. **Why Password Hashing Algorithms Are Not Used**:
   - Slow, salted adaptive algorithms (PBKDF2, BCrypt, Argon2) are designed to protect low-entropy human-chosen passwords and deliberately add random salts and high CPU/memory cost.
   - Because refresh tokens already have 512 bits of uniform random entropy, adaptive key stretching adds unnecessary latency without meaningful security gain, and random salts would break direct indexed lookup.
4. **Why Deterministic Hashing is Required**:
   - Refresh token validation requires looking up an incoming token hash directly against `refresh_tokens.TokenHash` (indexed via `IX_refresh_tokens_TokenHash`). Deterministic, unsalted SHA-256 guarantees identical input tokens always map to the same 64-character lowercase hex digest (`varchar(128)` compatible).

---

## 8. Runtime JWT Validation & Security-Stamp Enforcement

Access tokens signed by `JwtTokenService` embed the user's ASP.NET Core Identity `SecurityStamp` under the `AppClaimTypes.SecurityStamp` (`"security_stamp"`) claim. Token issuance rejects any `ApplicationUser` with a missing or whitespace `SecurityStamp`.

### Purpose of the `security_stamp` Claim

- `SecurityStamp` is an opaque random identifier managed by ASP.NET Core Identity (`UserManager`) that rotates automatically on security-sensitive account mutations such as password changes, password resets, role updates, or explicit stamp invalidation (`UpdateSecurityStampAsync`).
- Embedding `security_stamp` inside each JWT binds the token to the user's current security epoch rather than relying solely on token expiration.

### Runtime Validation Flow (`OnTokenValidated`)

1. Standard `JwtBearerHandler` cryptographic signature, issuer, audience, and lifetime checks execute first.
2. Once signature and lifetime pass, `JwtBearerEvents.OnTokenValidated` extracts the user ID (`NameIdentifier` / `sub`) and `security_stamp` claim from `context.Principal`.
3. A scoped `IJwtUserValidator` (`JwtUserValidator`) is resolved from `context.HttpContext.RequestServices` and performs a lightweight `AsNoTracking()` projection of `{ IsActive, SecurityStamp }` from `FixFlowDbContext.Users` (`AspNetUsers`).
4. The request is rejected (`context.Fail(...)` → `401 Unauthorized`) if:
   - The user ID is missing or not a valid `Guid`.
   - The `security_stamp` claim is missing or whitespace.
   - The user no longer exists in PostgreSQL.
   - `IsActive` is `false` (suspended/deactivated account).
   - The database `SecurityStamp` is missing or does not match the token's `security_stamp` (ordinal comparison).
   - Database lookup fails or is cancelled (fail-closed behavior without leaking internal errors).

### Single-Source Access-Token Expiry (`AccessTokenResult`)

- `ITokenService.GenerateAccessToken(ApplicationUser, IEnumerable<string>)` returns `AccessTokenResult(string AccessToken, DateTime ExpiresAtUtc)`.
- `JwtTokenService` computes the token lifetime once from `JwtOptions.ExpiryMinutes`, builds the JWT, and reads `ExpiresAtUtc` directly from the generated token's `ValidTo` property (matching the JWT's whole-second `exp` claim precision).
- Both `POST /api/auth/register` and `POST /api/auth/login` in `AuthEndpoints` populate `AuthResponse.AccessToken` and `AuthResponse.ExpiresAtUtc` directly from `AccessTokenResult` rather than calculating expiration independently.

### Bearer Pipeline Hardening & Claim Resolution

- **HS256 Algorithm Pinning:** `TokenValidationParameters.ValidAlgorithms` explicitly restricts accepted JWT signing algorithms to `[SecurityAlgorithms.HmacSha256]`, rejecting other symmetric or asymmetric algorithms (such as `HS512`) even if signed with the same key.
- **No Bearer Token Caching (`SaveToken = false`):** Raw bearer tokens are not retained inside `AuthenticationProperties` after request authentication.
- **Environment-Aware `RequireHttpsMetadata`:** Configured as `!builder.Environment.IsDevelopment()` so non-development environments enforce HTTPS metadata retrieval if discovery metadata is used, while local development retains HTTP flexibility.
- **Email Claim Resolution Fallback:** `CurrentUserProvider.Email` resolves `ClaimTypes.Email` with a fallback to the standard JWT `"email"` claim, matching the `"sub"` fallback used for `UserId` without disabling `MapInboundClaims`.

### Account Deactivation, Stamp Changes & Deployment Rollout

- **Account Deactivation:** Setting `ApplicationUser.IsActive = false` invalidates all active JWT access tokens immediately on the user's next API request, not only at login.
- **Security-Stamp Rotation:** Any operation that rotates `SecurityStamp` immediately invalidates previously issued access tokens.
- **Post-Deployment Token Invalidation:** JWTs issued prior to this enforcement lack the `security_stamp` claim and are rejected with `401 Unauthorized`; existing users must sign in again to obtain tokens containing `security_stamp`.

---

## 9. Refresh Token Persistence Store

Refresh-token persistence is abstracted via `IRefreshTokenStore` (`apps/api/Modules/Identity/Application/IRefreshTokenStore.cs`) and implemented by `RefreshTokenStore` (`apps/api/Modules/Identity/Infrastructure/Persistence/RefreshTokenStore.cs`).

### Responsibilities & Separation

- **`IRefreshTokenStore`**: Application-layer persistence contract (`AddAsync`, `GetByHashAsync`, `SaveChangesAsync`) with zero EF Core dependencies.
- **`RefreshTokenStore`**: Scoped Infrastructure implementation delegating to `FixFlowDbContext.RefreshTokens`.
  - `AddAsync` stages a new `RefreshToken` entity in the `DbContext` without calling `SaveChangesAsync` prematurely.
  - `GetByHashAsync` queries `refresh_tokens` by `TokenHash` and returns a tracked entity.
  - `SaveChangesAsync` persists staged inserts and domain updates to PostgreSQL.

### Hash-Only Persistence & Tracked Domain Updates

- Raw opaque refresh tokens generated by `IRefreshTokenGenerator` are never passed to or persisted by `IRefreshTokenStore`. Callers must hash raw tokens via `IRefreshTokenHasher` before creating `RefreshToken` entities or calling `GetByHashAsync`.
- Because `GetByHashAsync` returns an EF Core tracked entity, invoking domain state transitions (`RefreshToken.Revoke(...)` or `Rotate(...)`) followed by `SaveChangesAsync()` automatically persists `RevokedAtUtc`, `ReasonRevoked`, `ReplacedByTokenHash`, and `UpdatedAtUtc` while preserving domain encapsulation.

---

## 10. Migration History

| Migration | Timestamp | Description |
| :--- | :--- | :--- |
| `InitialCreate` | `20261004102801` | Baseline ASP.NET Identity tables and core domain tables |
| `AddRefreshTokensTable` | `20261118174044` | Adds `refresh_tokens` table with foreign key to `AspNetUsers`, unique index on `TokenHash`, and cascade deletion |
