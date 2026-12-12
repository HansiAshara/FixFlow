using System.Buffers.Text;
using System.Security.Cryptography;
using FixFlow.Api.Modules.Identity.Application;

namespace FixFlow.Api.Modules.Identity.Infrastructure.Security;

/// <summary>
/// Generates cryptographically secure refresh tokens using <see cref="RandomNumberGenerator"/>
/// and unpadded Base64URL encoding.
/// </summary>
public sealed class RefreshTokenGenerator : IRefreshTokenGenerator
{
    public const int TokenByteLength = 64;

    public string GenerateToken()
    {
        Span<byte> randomBytes = stackalloc byte[TokenByteLength];
        try
        {
            RandomNumberGenerator.Fill(randomBytes);
            return Base64Url.EncodeToString(randomBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(randomBytes);
        }
    }
}
