using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using FixFlow.Api.Common.Security;
using FixFlow.Api.Modules.Identity.Application;
using FixFlow.Api.Modules.Identity.Domain;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FixFlow.IntegrationTests.Identity;

public class JwtRuntimeValidationTests(FixFlowWebApplicationFactory factory)
    : IClassFixture<FixFlowWebApplicationFactory>
{
    private async Task<(ApplicationUser User, string Token)> CreateUserAndTokenAsync()
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();

        var email = $"jwt-test-{Guid.NewGuid():N}@fixflow.test";
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = "Integration Test User",
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var createResult = await userManager.CreateAsync(user, "FixFlowTest123!");
        createResult.Succeeded.Should().BeTrue();

        var roleResult = await userManager.AddToRoleAsync(user, AppRoles.User);
        roleResult.Succeeded.Should().BeTrue();

        var roles = await userManager.GetRolesAsync(user);
        var tokenResult = tokenService.GenerateAccessToken(user, roles);
        return (user, tokenResult.AccessToken);
    }

    private HttpClient CreateAuthorizedClient(string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task GetMe_WithValidActiveUserToken_ReturnsOk()
    {
        var (user, token) = await CreateUserAndTokenAsync();
        using var client = CreateAuthorizedClient(token);

        var response = await client.GetAsync("/api/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<MeResponse>();
        Assert.NotNull(payload);
        payload.UserId.Should().Be(user.Id);
        payload.Email.Should().Be(user.Email);
        payload.Roles.Should().Contain(AppRoles.User);
    }

    [Fact]
    public async Task GetMe_WithDeactivatedUserToken_ReturnsUnauthorized()
    {
        var (user, token) = await CreateUserAndTokenAsync();

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var persistedUser = await userManager.FindByIdAsync(user.Id.ToString());
            Assert.NotNull(persistedUser);
            persistedUser.IsActive = false;
            var updateResult = await userManager.UpdateAsync(persistedUser);
            updateResult.Succeeded.Should().BeTrue();
        }

        using var client = CreateAuthorizedClient(token);
        var response = await client.GetAsync("/api/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetMe_WithDeletedUserToken_ReturnsUnauthorized()
    {
        var (user, token) = await CreateUserAndTokenAsync();

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var persistedUser = await userManager.FindByIdAsync(user.Id.ToString());
            Assert.NotNull(persistedUser);
            var deleteResult = await userManager.DeleteAsync(persistedUser);
            deleteResult.Succeeded.Should().BeTrue();
        }

        using var client = CreateAuthorizedClient(token);
        var response = await client.GetAsync("/api/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetMe_WithOutdatedSecurityStamp_ReturnsUnauthorized()
    {
        var (user, token) = await CreateUserAndTokenAsync();

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var persistedUser = await userManager.FindByIdAsync(user.Id.ToString());
            Assert.NotNull(persistedUser);
            var stampResult = await userManager.UpdateSecurityStampAsync(persistedUser);
            stampResult.Succeeded.Should().BeTrue();
        }

        using var client = CreateAuthorizedClient(token);
        var response = await client.GetAsync("/api/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetMe_WithValidlySignedTokenMissingSecurityStamp_ReturnsUnauthorized()
    {
        var (user, _) = await CreateUserAndTokenAsync();

        string tokenWithoutStamp;
        using (var scope = factory.Services.CreateScope())
        {
            var jwtOptions = scope.ServiceProvider.GetRequiredService<IOptions<JwtOptions>>().Value;
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var descriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(
                [
                    new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                    new Claim(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
                    new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                    new Claim(ClaimTypes.Role, AppRoles.User)
                ]),
                Expires = DateTime.UtcNow.AddMinutes(jwtOptions.ExpiryMinutes),
                Issuer = jwtOptions.Issuer,
                Audience = jwtOptions.Audience,
                SigningCredentials = credentials
            };

            var handler = new JwtSecurityTokenHandler();
            tokenWithoutStamp = handler.WriteToken(handler.CreateToken(descriptor));
        }

        using var client = CreateAuthorizedClient(tokenWithoutStamp);
        var response = await client.GetAsync("/api/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetMe_WithHs512SignedToken_ReturnsUnauthorized()
    {
        var (user, _) = await CreateUserAndTokenAsync();

        string hs512Token;
        using (var scope = factory.Services.CreateScope())
        {
            var jwtOptions = scope.ServiceProvider.GetRequiredService<IOptions<JwtOptions>>().Value;
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha512);

            var descriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(
                [
                    new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                    new Claim(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
                    new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                    new Claim(AppClaimTypes.SecurityStamp, user.SecurityStamp!),
                    new Claim(ClaimTypes.Role, AppRoles.User)
                ]),
                Expires = DateTime.UtcNow.AddMinutes(jwtOptions.ExpiryMinutes),
                Issuer = jwtOptions.Issuer,
                Audience = jwtOptions.Audience,
                SigningCredentials = credentials
            };

            var handler = new JwtSecurityTokenHandler();
            hs512Token = handler.WriteToken(handler.CreateToken(descriptor));
        }

        using var client = CreateAuthorizedClient(hs512Token);
        var response = await client.GetAsync("/api/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RegisterAndLogin_WithConfigured15MinuteExpiry_ReturnExpiresAtUtcMatchingJwtValidTo()
    {
        using var customFactory = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Jwt:ExpiryMinutes", "15"));
        using var client = customFactory.CreateClient();

        var email = $"expiry-test-{Guid.NewGuid():N}@fixflow.test";
        const string password = "FixFlowPassword123!";
        const string fullName = "Expiry Consistency User";

        var beforeRegisterUtc = DateTime.UtcNow;
        var registerResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email, password, fullName));
        var afterRegisterUtc = DateTime.UtcNow;

        registerResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var registerAuth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(registerAuth);

        var tokenHandler = new JwtSecurityTokenHandler();
        var registerJwt = tokenHandler.ReadJwtToken(registerAuth.AccessToken);
        registerAuth.ExpiresAtUtc.Should().Be(registerJwt.ValidTo);
        registerAuth.ExpiresAtUtc.Should().BeOnOrAfter(beforeRegisterUtc.AddMinutes(15).AddSeconds(-1));
        registerAuth.ExpiresAtUtc.Should().BeOnOrBefore(afterRegisterUtc.AddMinutes(15).AddSeconds(1));

        var beforeLoginUtc = DateTime.UtcNow;
        var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, password));
        var afterLoginUtc = DateTime.UtcNow;

        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var loginAuth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(loginAuth);

        var loginJwt = tokenHandler.ReadJwtToken(loginAuth.AccessToken);
        loginAuth.ExpiresAtUtc.Should().Be(loginJwt.ValidTo);
        loginAuth.ExpiresAtUtc.Should().BeOnOrAfter(beforeLoginUtc.AddMinutes(15).AddSeconds(-1));
        loginAuth.ExpiresAtUtc.Should().BeOnOrBefore(afterLoginUtc.AddMinutes(15).AddSeconds(1));
    }

    private sealed record MeResponse(Guid UserId, string? Email, IReadOnlyList<string> Roles);
}
