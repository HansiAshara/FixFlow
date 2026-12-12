# FixFlow - Security Architecture & File Upload Guidelines

## 1. Authentication Security
- **ASP.NET Core Identity & JWT**: Secure cryptographic JWT bearer tokens signed with HMAC-SHA256 (32+ byte keys).
- **Password Policies**: Mandatory 8+ character complexity with hashed storage using PBKDF2 with SHA-512 salt.
- **Rate Limiting**: Rate limiters applied to `/api/auth/login` and `/api/auth/register`.

---

## 2. JWT Configuration & Secret Management

### Required JWT Settings (`Jwt` Section)
All JWT issuance and validation settings are bound to strongly typed `JwtOptions` and validated at application startup (`JwtOptionsValidator` via `AddOptionsWithValidateOnStart`):

| Key | Requirement |
| :--- | :--- |
| `Jwt:SecretKey` | Required. At least 32 UTF-8 bytes (256+ bits). Never committed to source control. Placeholder/development secrets are rejected outside `Development`. |
| `Jwt:Issuer` | Required non-empty string (e.g. `FixFlow.Api`). |
| `Jwt:Audience` | Required non-empty string (e.g. `FixFlow.Web`). |
| `Jwt:ExpiryMinutes` | Integer greater than `0`. |
| `Jwt:RefreshTokenExpiryDays` | Integer greater than `0`. |

### Local Development Secret Setup
Signing keys must never be committed to `appsettings.json`, `.env.example`, or source code. Treat any previously committed development key as compromised and generate a fresh key locally.

Generate a cryptographically random 48-byte (64-character Base64) secret in PowerShell using `RandomNumberGenerator`:
```powershell
$bytes = [byte[]]::new(48); [System.Security.Cryptography.RandomNumberGenerator]::Fill($bytes); [Convert]::ToBase64String($bytes)
```
Or via OpenSSL:
```bash
openssl rand -base64 48
```

Store the generated key using **.NET User Secrets** (recommended for running `FixFlow.Api` directly):
```powershell
dotnet user-secrets set "Jwt:SecretKey" "<your-generated-secret>" --project apps/api/FixFlow.Api.csproj
```
Or inside your gitignored local `.env` file (`Jwt__SecretKey=<your-generated-secret>`).

### Docker Environment Configuration
`docker-compose.yml` requires `Jwt__SecretKey` to be supplied via `.env` or host environment variables (`${Jwt__SecretKey:?...}`), with no hardcoded fallback key. Copy `.env.example` to `.env` and replace the `Jwt__SecretKey` placeholder before running `docker compose up`.

### Production Secret Management Expectations
- Supply `Jwt__SecretKey` exclusively via the production secret store or platform environment injection (e.g., Azure Key Vault, AWS Secrets Manager, Kubernetes Secrets, or protected CI/CD environment secrets).
- Use unique, high-entropy keys (>= 32 UTF-8 bytes, recommended 48–64 random bytes) per environment and rotate keys according to incident and lifecycle policies.
- Never log, print, or include `Jwt:SecretKey` in error responses or container images.

---

## 3. Server-Side File Upload Guidelines
When file attachments (evidence, images, certificates) are processed in future feature milestones:
1. **MIME Allowlist**: Strictly enforce allowed image/document MIME types (`image/jpeg`, `image/png`, `image/webp`, `application/pdf`).
2. **Rejection of Executables**: Reject `.exe`, `.dll`, `.sh`, `.bat`, `.cmd`, `.js`, `.vbs`, etc.
3. **Server-Generated Filenames**: Never store files using client-supplied file names. Generate unique GUID filenames (e.g. `evidence_{guid}.pdf`).
4. **Size Caps**: Cap uploads at 10MB per file.
5. **Authorization Checks**: Access to uploaded documents must verify caller ownership or admin role.
