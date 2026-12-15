using FixFlow.Api.Infrastructure.Persistence;
using FixFlow.Api.Modules.Identity.Application;
using FixFlow.Api.Modules.Identity.Domain;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FixFlow.IntegrationTests.Identity;

public class RefreshTokenPersistenceTests(FixFlowWebApplicationFactory factory)
    : IClassFixture<FixFlowWebApplicationFactory>
{
    private async Task<ApplicationUser> CreateTestUserAsync()
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var email = $"rt-persist-{Guid.NewGuid():N}@fixflow.test";
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = "Refresh Token Persistence User",
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var result = await userManager.CreateAsync(user, "FixFlowTest123!");
        result.Succeeded.Should().BeTrue();
        return user;
    }

    private async Task DeleteTestUserIfExistsAsync(Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not null)
        {
            await userManager.DeleteAsync(user);
        }
    }

    private string CreateHashedToken()
    {
        using var scope = factory.Services.CreateScope();
        var generator = scope.ServiceProvider.GetRequiredService<IRefreshTokenGenerator>();
        var hasher = scope.ServiceProvider.GetRequiredService<IRefreshTokenHasher>();
        return hasher.HashToken(generator.GenerateToken());
    }

    [Fact]
    public async Task AddAndGetByHash_WithValidUserAndHashedToken_PersistsAndRetrievesToken()
    {
        var user = await CreateTestUserAsync();

        try
        {
            var tokenHash = CreateHashedToken();
            var expiresAtUtc = DateTime.UtcNow.AddDays(7);

            using (var writeScope = factory.Services.CreateScope())
            {
                var store = writeScope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
                var refreshToken = RefreshToken.Create(user.Id, tokenHash, expiresAtUtc, "127.0.0.1");

                await store.AddAsync(refreshToken);
                await store.SaveChangesAsync();
            }

            using var readScope = factory.Services.CreateScope();
            var readStore = readScope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
            var retrieved = await readStore.GetByHashAsync(tokenHash);

            Assert.NotNull(retrieved);
            retrieved.TokenHash.Should().Be(tokenHash);
            retrieved.UserId.Should().Be(user.Id);
            retrieved.ExpiresAtUtc.Should().BeCloseTo(expiresAtUtc, TimeSpan.FromSeconds(1));
            retrieved.CreatedByIp.Should().Be("127.0.0.1");
            retrieved.IsActive.Should().BeTrue();
        }
        finally
        {
            await DeleteTestUserIfExistsAsync(user.Id);
        }
    }

    [Fact]
    public async Task Revoke_OnTrackedToken_PersistsRevocationAndUpdatedTimestamps()
    {
        var user = await CreateTestUserAsync();

        try
        {
            var tokenHash = CreateHashedToken();
            var replacementHash = CreateHashedToken();

            using (var setupScope = factory.Services.CreateScope())
            {
                var store = setupScope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
                var refreshToken = RefreshToken.Create(user.Id, tokenHash, DateTime.UtcNow.AddDays(7));
                await store.AddAsync(refreshToken);
                await store.SaveChangesAsync();
            }

            using (var updateScope = factory.Services.CreateScope())
            {
                var store = updateScope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
                var tracked = await store.GetByHashAsync(tokenHash);
                Assert.NotNull(tracked);

                tracked.Revoke("UserLoggedOut", replacementHash);
                await store.SaveChangesAsync();
            }

            using var verifyScope = factory.Services.CreateScope();
            var verifyStore = verifyScope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
            var persisted = await verifyStore.GetByHashAsync(tokenHash);

            Assert.NotNull(persisted);
            persisted.IsRevoked.Should().BeTrue();
            persisted.IsActive.Should().BeFalse();
            persisted.RevokedAtUtc.Should().NotBeNull();
            persisted.ReasonRevoked.Should().Be("UserLoggedOut");
            persisted.ReplacedByTokenHash.Should().Be(replacementHash);
            persisted.UpdatedAtUtc.Should().NotBeNull();
        }
        finally
        {
            await DeleteTestUserIfExistsAsync(user.Id);
        }
    }

    [Fact]
    public async Task SaveChangesAsync_WithDuplicateTokenHash_ThrowsDbUpdateException()
    {
        var user = await CreateTestUserAsync();

        try
        {
            var duplicateHash = CreateHashedToken();

            using (var firstScope = factory.Services.CreateScope())
            {
                var store = firstScope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
                await store.AddAsync(RefreshToken.Create(user.Id, duplicateHash, DateTime.UtcNow.AddDays(7)));
                await store.SaveChangesAsync();
            }

            using var duplicateScope = factory.Services.CreateScope();
            var duplicateStore = duplicateScope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
            await duplicateStore.AddAsync(RefreshToken.Create(user.Id, duplicateHash, DateTime.UtcNow.AddDays(7)));

            var act = async () => await duplicateStore.SaveChangesAsync();
            await act.Should().ThrowAsync<DbUpdateException>();
        }
        finally
        {
            await DeleteTestUserIfExistsAsync(user.Id);
        }
    }

    [Fact]
    public async Task SaveChangesAsync_WithNonexistentUserId_ThrowsDbUpdateException()
    {
        var tokenHash = CreateHashedToken();
        var nonexistentUserId = Guid.NewGuid();

        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
        await store.AddAsync(RefreshToken.Create(nonexistentUserId, tokenHash, DateTime.UtcNow.AddDays(7)));

        var act = async () => await store.SaveChangesAsync();
        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task DeleteUser_CascadesToAssociatedRefreshTokens()
    {
        var user = await CreateTestUserAsync();

        try
        {
            var tokenHash = CreateHashedToken();

            using (var setupScope = factory.Services.CreateScope())
            {
                var store = setupScope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
                await store.AddAsync(RefreshToken.Create(user.Id, tokenHash, DateTime.UtcNow.AddDays(7)));
                await store.SaveChangesAsync();
            }

            await DeleteTestUserIfExistsAsync(user.Id);

            using var verifyScope = factory.Services.CreateScope();
            var dbContext = verifyScope.ServiceProvider.GetRequiredService<FixFlowDbContext>();
            var exists = await dbContext.RefreshTokens.AnyAsync(x => x.TokenHash == tokenHash);
            exists.Should().BeFalse();
        }
        finally
        {
            await DeleteTestUserIfExistsAsync(user.Id);
        }
    }
}
