namespace FixFlow.Api.Modules.Identity.Application;

/// <summary>
/// Strongly typed configuration settings for JWT access-token issuance and validation.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string SecretKey { get; init; } = string.Empty;
    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;
    public int ExpiryMinutes { get; init; }
    public int RefreshTokenExpiryDays { get; init; }
}
