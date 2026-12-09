using System.Security.Cryptography;
using System.Text;
using FixFlow.Api.Modules.Identity.Application;

namespace FixFlow.Api.Modules.Identity.Infrastructure.Security;

/// <summary>
/// Computes deterministic SHA-256 hashes of high-entropy refresh tokens using built-in .NET cryptographic APIs.
/// </summary>
public sealed class RefreshTokenHasher : IRefreshTokenHasher
{
    public string HashToken(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        var tokenBytes = Encoding.UTF8.GetBytes(token);
        Span<byte> hashBytes = stackalloc byte[SHA256.HashSizeInBytes];

        try
        {
            SHA256.HashData(tokenBytes, hashBytes);
            return Convert.ToHexStringLower(hashBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(tokenBytes);
            CryptographicOperations.ZeroMemory(hashBytes);
        }
    }
}
