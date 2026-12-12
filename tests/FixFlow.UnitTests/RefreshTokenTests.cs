using FixFlow.Api.Modules.Identity.Domain;
using FluentAssertions;
using Xunit;

namespace FixFlow.UnitTests;

public class RefreshTokenTests
{
    private static readonly Guid TestUserId = Guid.NewGuid();
    private const string SampleTokenHash = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    [Fact]
    public void Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        // Arrange
        var expiresAtUtc = DateTime.UtcNow.AddDays(7);
        const string clientIp = "192.168.1.100";

        // Act
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, expiresAtUtc, clientIp);

        // Assert
        token.Id.Should().NotBeEmpty();
        token.UserId.Should().Be(TestUserId);
        token.TokenHash.Should().Be(SampleTokenHash);
        token.ExpiresAtUtc.Should().BeCloseTo(expiresAtUtc, TimeSpan.FromSeconds(1));
        token.CreatedByIp.Should().Be(clientIp);
        token.CreatedAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        token.RevokedAtUtc.Should().BeNull();
        token.ReplacedByTokenHash.Should().BeNull();
        token.ReasonRevoked.Should().BeNull();
        token.IsActive.Should().BeTrue();
        token.IsExpired.Should().BeFalse();
        token.IsRevoked.Should().BeFalse();
    }

    [Fact]
    public void Create_WithEmptyUserId_ShouldThrowArgumentException()
    {
        // Act
        var act = () => RefreshToken.Create(Guid.Empty, SampleTokenHash, DateTime.UtcNow.AddDays(1));

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithParameterName("userId");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithInvalidTokenHash_ShouldThrowArgumentException(string? invalidHash)
    {
        // Act
        var act = () => RefreshToken.Create(TestUserId, invalidHash!, DateTime.UtcNow.AddDays(1));

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithParameterName("tokenHash");
    }

    [Fact]
    public void Create_WithNonUtcExpiration_ShouldConvertUtcProperly()
    {
        // Arrange
        var localDateTime = DateTime.Now.AddDays(2);

        // Act
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, localDateTime);

        // Assert
        token.ExpiresAtUtc.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void IsActive_WhenNotRevokedAndNotExpired_ShouldReturnTrue()
    {
        // Arrange
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, DateTime.UtcNow.AddHours(2));

        // Assert
        token.IsActive.Should().BeTrue();
        token.IsExpired.Should().BeFalse();
        token.IsRevoked.Should().BeFalse();
    }

    [Fact]
    public void IsExpired_WhenExpirationDateIsInThePast_ShouldReturnTrueAndNotActive()
    {
        // Arrange (token expired 1 hour ago)
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, DateTime.UtcNow.AddHours(-1));

        // Assert
        token.IsExpired.Should().BeTrue();
        token.IsActive.Should().BeFalse();
        token.IsRevoked.Should().BeFalse();
    }

    [Fact]
    public void Revoke_WhenActiveToken_ShouldMarkAsRevokedAndInactive()
    {
        // Arrange
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, DateTime.UtcNow.AddDays(7));
        const string reason = "UserLoggedOut";
        const string replacedBy = "next_token_hash_value";

        // Act
        token.Revoke(reason, replacedBy);

        // Assert
        token.IsRevoked.Should().BeTrue();
        token.IsActive.Should().BeFalse();
        token.ReasonRevoked.Should().Be(reason);
        token.ReplacedByTokenHash.Should().Be(replacedBy);
        token.RevokedAtUtc.Should().NotBeNull();
        token.RevokedAtUtc.Value.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        token.UpdatedAtUtc.Should().NotBeNull();
    }

    [Fact]
    public void Revoke_WhenAlreadyRevoked_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, DateTime.UtcNow.AddDays(7));
        token.Revoke("FirstRevocation");

        // Act
        var act = () => token.Revoke("SecondRevocation");

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Token has already been revoked.");
    }

    [Fact]
    public void Rotate_WhenActiveToken_ShouldRevokeAndSetReplacementHash()
    {
        // Arrange
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, DateTime.UtcNow.AddDays(7));
        const string replacementHash = "new_rotated_hash_67890";

        // Act
        token.Rotate(replacementHash, "RotatedDuringRefresh");

        // Assert
        token.IsRevoked.Should().BeTrue();
        token.IsActive.Should().BeFalse();
        token.ReplacedByTokenHash.Should().Be(replacementHash);
        token.ReasonRevoked.Should().Be("RotatedDuringRefresh");
        token.RevokedAtUtc.Should().NotBeNull();
    }

    [Fact]
    public void Rotate_WhenAlreadyRevoked_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, DateTime.UtcNow.AddDays(7));
        token.Revoke("ManualRevocation");

        // Act
        var act = () => token.Rotate("another_hash");

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Cannot rotate an already revoked token.");
    }

    [Fact]
    public void Rotate_WhenExpired_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, DateTime.UtcNow.AddMinutes(-10));

        // Act
        var act = () => token.Rotate("new_hash");

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Cannot rotate an expired token.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Rotate_WithInvalidReplacementHash_ShouldThrowArgumentException(string? invalidHash)
    {
        // Arrange
        var token = RefreshToken.Create(TestUserId, SampleTokenHash, DateTime.UtcNow.AddDays(7));

        // Act
        var act = () => token.Rotate(invalidHash!);

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithParameterName("replacementTokenHash");
    }
}
