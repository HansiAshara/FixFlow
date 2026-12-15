using FixFlow.Api.Modules.Identity.Domain;

namespace FixFlow.Api.Modules.Identity.Application;

/// <summary>
/// Application-layer persistence contract for storing and retrieving <see cref="RefreshToken"/> records.
/// </summary>
public interface IRefreshTokenStore
{
    Task AddAsync(
        RefreshToken refreshToken,
        CancellationToken cancellationToken = default);

    Task<RefreshToken?> GetByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
