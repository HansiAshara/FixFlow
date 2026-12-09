using FixFlow.Api.Common.Domain;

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

    public bool IsExpired => DateTime.UtcNow >= ExpiresAtUtc;
    public bool IsRevoked => RevokedAtUtc != null;
    public bool IsActive => !IsRevoked && !IsExpired;

    private RefreshToken() { } // Required for EF Core materialization

    public RefreshToken(
        Guid id,
        Guid userId,
        string tokenHash,
        DateTime expiresAtUtc,
        string? createdByIp = null) : base(id == Guid.Empty ? Guid.NewGuid() : id)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        }

        if (string.IsNullOrWhiteSpace(tokenHash))
        {
            throw new ArgumentException("Token hash cannot be empty or whitespace.", nameof(tokenHash));
        }

        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAtUtc = expiresAtUtc.Kind != DateTimeKind.Utc ? expiresAtUtc.ToUniversalTime() : expiresAtUtc;
        CreatedByIp = createdByIp;
    }

    public static RefreshToken Create(
        Guid userId,
        string tokenHash,
        DateTime expiresAtUtc,
        string? createdByIp = null,
        Guid? id = null)
    {
        return new RefreshToken(id ?? Guid.NewGuid(), userId, tokenHash, expiresAtUtc, createdByIp);
    }

    public void Revoke(string? reason = null, string? replacedByTokenHash = null)
    {
        if (IsRevoked)
        {
            throw new InvalidOperationException("Token has already been revoked.");
        }

        RevokedAtUtc = DateTime.UtcNow;
        ReasonRevoked = string.IsNullOrWhiteSpace(reason) ? "Revoked" : reason;
        ReplacedByTokenHash = replacedByTokenHash;
        MarkUpdated();
    }

    public void Rotate(string replacementTokenHash, string reason = "Rotated")
    {
        if (string.IsNullOrWhiteSpace(replacementTokenHash))
        {
            throw new ArgumentException("Replacement token hash cannot be empty or whitespace.", nameof(replacementTokenHash));
        }

        if (IsRevoked)
        {
            throw new InvalidOperationException("Cannot rotate an already revoked token.");
        }

        if (IsExpired)
        {
            throw new InvalidOperationException("Cannot rotate an expired token.");
        }

        Revoke(reason, replacementTokenHash);
    }
}
