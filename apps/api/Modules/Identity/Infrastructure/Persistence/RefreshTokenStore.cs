using FixFlow.Api.Infrastructure.Persistence;
using FixFlow.Api.Modules.Identity.Application;
using FixFlow.Api.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace FixFlow.Api.Modules.Identity.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core persistence implementation for <see cref="IRefreshTokenStore"/>.
/// </summary>
public sealed class RefreshTokenStore(FixFlowDbContext dbContext) : IRefreshTokenStore
{
    public async Task AddAsync(
        RefreshToken refreshToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(refreshToken);
        await dbContext.RefreshTokens.AddAsync(refreshToken, cancellationToken);
    }

    public async Task<RefreshToken?> GetByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        return await dbContext.RefreshTokens
            .FirstOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
