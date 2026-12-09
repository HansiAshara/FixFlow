namespace FixFlow.Api.Modules.Identity.Application;

/// <summary>
/// Generates cryptographically secure, URL-safe opaque refresh tokens.
/// </summary>
public interface IRefreshTokenGenerator
{
    /// <summary>
    /// Generates a new cryptographically random refresh token encoded as Base64URL.
    /// </summary>
    /// <returns>A URL-safe Base64URL string representing 64 random bytes.</returns>
    string GenerateToken();
}
