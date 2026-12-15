using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FixFlow.Api.Common.Security;
using FixFlow.Api.Modules.Identity.Application;
using FixFlow.Api.Modules.Identity.Domain;
using FluentAssertions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FixFlow.UnitTests;

public class JwtOptionsValidatorTests
{
    private static string CreateValidTestSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static JwtOptions CreateValidOptions(string? secretKey = null) => new()
    {
        SecretKey = secretKey ?? CreateValidTestSecret(),
        Issuer = "FixFlow.Api",
        Audience = "FixFlow.Web",
        ExpiryMinutes = 60,
        RefreshTokenExpiryDays = 7
    };

    private static JwtOptionsValidator CreateValidator(string environmentName) =>
        new(new StubHostEnvironment(environmentName));

    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void Validate_WithValidConfiguration_ShouldSucceed(string environmentName)
    {
        var validator = CreateValidator(environmentName);
        var options = CreateValidOptions();

        var result = validator.Validate(Options.DefaultName, options);

        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WithMissingSecretKey_ShouldFail(string? secretKey)
    {
        var validator = CreateValidator(Environments.Production);
        var options = new JwtOptions
        {
            SecretKey = secretKey!,
            Issuer = "FixFlow.Api",
            Audience = "FixFlow.Web",
            ExpiryMinutes = 60,
            RefreshTokenExpiryDays = 7
        };

        var result = validator.Validate(Options.DefaultName, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Jwt:SecretKey is required.");
    }

    [Fact]
    public void Validate_WithSecretKeyShorterThan32Utf8Bytes_ShouldFail()
    {
        var validator = CreateValidator(Environments.Production);
        var shortKey = new string('x', 31);
        var options = CreateValidOptions(shortKey);

        var result = validator.Validate(Options.DefaultName, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Jwt:SecretKey must be at least 32 UTF-8 bytes.");
        result.FailureMessage.Should().NotContain(shortKey);
    }

    [Fact]
    public void Validate_WithExact32Utf8ByteSecretKey_ShouldSucceed()
    {
        var validator = CreateValidator(Environments.Production);
        var exact32ByteKey = new string('k', 32);
        var options = CreateValidOptions(exact32ByteKey);

        var result = validator.Validate(Options.DefaultName, options);

        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WithMissingIssuer_ShouldFail(string? issuer)
    {
        var validator = CreateValidator(Environments.Production);
        var options = new JwtOptions
        {
            SecretKey = CreateValidTestSecret(),
            Issuer = issuer!,
            Audience = "FixFlow.Web",
            ExpiryMinutes = 60,
            RefreshTokenExpiryDays = 7
        };

        var result = validator.Validate(Options.DefaultName, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Jwt:Issuer is required.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WithMissingAudience_ShouldFail(string? audience)
    {
        var validator = CreateValidator(Environments.Production);
        var options = new JwtOptions
        {
            SecretKey = CreateValidTestSecret(),
            Issuer = "FixFlow.Api",
            Audience = audience!,
            ExpiryMinutes = 60,
            RefreshTokenExpiryDays = 7
        };

        var result = validator.Validate(Options.DefaultName, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Jwt:Audience is required.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-60)]
    public void Validate_WithInvalidExpiryMinutes_ShouldFail(int expiryMinutes)
    {
        var validator = CreateValidator(Environments.Production);
        var options = new JwtOptions
        {
            SecretKey = CreateValidTestSecret(),
            Issuer = "FixFlow.Api",
            Audience = "FixFlow.Web",
            ExpiryMinutes = expiryMinutes,
            RefreshTokenExpiryDays = 7
        };

        var result = validator.Validate(Options.DefaultName, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Jwt:ExpiryMinutes must be greater than zero.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-7)]
    public void Validate_WithInvalidRefreshTokenExpiryDays_ShouldFail(int refreshTokenExpiryDays)
    {
        var validator = CreateValidator(Environments.Production);
        var options = new JwtOptions
        {
            SecretKey = CreateValidTestSecret(),
            Issuer = "FixFlow.Api",
            Audience = "FixFlow.Web",
            ExpiryMinutes = 60,
            RefreshTokenExpiryDays = refreshTokenExpiryDays
        };

        var result = validator.Validate(Options.DefaultName, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Jwt:RefreshTokenExpiryDays must be greater than zero.");
    }

    [Theory]
    [InlineData("Production", "FixFlow_Super_Secure_Local_Development_Key_At_Least_32_Bytes_Long_2026!")]
    [InlineData("Staging", "FixFlow_Super_Secure_Local_Development_Key_At_Least_32_Bytes_Long_2026!")]
    [InlineData("Production", "REPLACE_WITH_LOCAL_DEV_JWT_SECRET_AT_LEAST_32_BYTES_LONG")]
    [InlineData("Staging", "CHANGE_ME_TO_A_PROPER_32_BYTE_RANDOM_SIGNING_SECRET")]
    public void Validate_WithPlaceholderSecretOutsideDevelopment_ShouldFailWithoutLeakingSecret(
        string environmentName,
        string placeholderSecret)
    {
        var validator = CreateValidator(environmentName);
        var options = CreateValidOptions(placeholderSecret);

        var result = validator.Validate(Options.DefaultName, options);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("cannot use a development or placeholder secret outside the Development environment");
        result.FailureMessage.Should().NotContain(placeholderSecret);
    }

    [Fact]
    public void JwtTokenService_WithValidatedOptions_ShouldMintExpectedHs256Token()
    {
        var options = CreateValidOptions();
        var tokenService = new JwtTokenService(Options.Create(options));
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "customer@fixflow.test",
            UserName = "customer@fixflow.test",
            FullName = "Test Customer",
            SecurityStamp = Guid.NewGuid().ToString("N")
        };

        var tokenResult = tokenService.GenerateAccessToken(user, ["USER"]);

        var handler = new JwtSecurityTokenHandler();
        var principal = handler.ValidateToken(
            tokenResult.AccessToken,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = options.Issuer,
                ValidateAudience = true,
                ValidAudience = options.Audience,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SecretKey)),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
            },
            out var validatedToken);

        var jwt = Assert.IsType<JwtSecurityToken>(validatedToken);
        jwt.Header.Alg.Should().Be(SecurityAlgorithms.HmacSha256);
        tokenResult.ExpiresAtUtc.Should().Be(jwt.ValidTo);
        principal.FindFirstValue(ClaimTypes.NameIdentifier).Should().Be(user.Id.ToString());
        principal.FindFirstValue(ClaimTypes.Email).Should().Be(user.Email);
        principal.FindFirstValue("fullName").Should().Be(user.FullName);
        principal.IsInRole("USER").Should().BeTrue();
    }

    [Theory]
    [InlineData(15)]
    [InlineData(45)]
    [InlineData(120)]
    public void JwtTokenService_WithCustomExpiryMinutes_ShouldMatchJwtValidToAndPreserveClaims(int expiryMinutes)
    {
        var options = new JwtOptions
        {
            SecretKey = CreateValidTestSecret(),
            Issuer = "FixFlow.Api",
            Audience = "FixFlow.Web",
            ExpiryMinutes = expiryMinutes,
            RefreshTokenExpiryDays = 7
        };
        var tokenService = new JwtTokenService(Options.Create(options));
        var expectedStamp = Guid.NewGuid().ToString("N");
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "expiry@fixflow.test",
            UserName = "expiry@fixflow.test",
            FullName = "Expiry Test User",
            SecurityStamp = expectedStamp
        };

        var beforeUtc = DateTime.UtcNow;
        var tokenResult = tokenService.GenerateAccessToken(user, [AppRoles.User, AppRoles.Technician]);
        var afterUtc = DateTime.UtcNow;

        var handler = new JwtSecurityTokenHandler();
        var principal = handler.ValidateToken(
            tokenResult.AccessToken,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = options.Issuer,
                ValidateAudience = true,
                ValidAudience = options.Audience,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SecretKey)),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
            },
            out var validatedToken);

        var jwt = Assert.IsType<JwtSecurityToken>(validatedToken);
        jwt.Header.Alg.Should().Be(SecurityAlgorithms.HmacSha256);
        tokenResult.ExpiresAtUtc.Kind.Should().Be(DateTimeKind.Utc);
        tokenResult.ExpiresAtUtc.Should().Be(jwt.ValidTo);
        tokenResult.ExpiresAtUtc.Should().BeOnOrAfter(beforeUtc.AddMinutes(expiryMinutes).AddSeconds(-1));
        tokenResult.ExpiresAtUtc.Should().BeOnOrBefore(afterUtc.AddMinutes(expiryMinutes).AddSeconds(1));
        principal.FindFirstValue(AppClaimTypes.SecurityStamp).Should().Be(expectedStamp);
        principal.IsInRole(AppRoles.User).Should().BeTrue();
        principal.IsInRole(AppRoles.Technician).Should().BeTrue();
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "FixFlow.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
