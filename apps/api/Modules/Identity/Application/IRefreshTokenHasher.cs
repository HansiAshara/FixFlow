namespace FixFlow.Api.Modules.Identity.Application;

/// <summary>
/// Produces deterministic cryptographic hashes for opaque refresh tokens prior to persistence or lookup.
/// </summary>
public interface IRefreshTokenHasher
{
    /// <summary>
    /// Computes the SHA-256 hexadecimal hash of a raw refresh token.
    /// </summary>
    /// <param name="token">The raw opaque refresh token.</param>
    /// <returns>A 64-character lowercase hexadecimal SHA-256 digest.</returns>
    string HashToken(string token);
}
