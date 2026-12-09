using System.Text.RegularExpressions;
using FixFlow.Api.Modules.Identity.Application;
using FixFlow.Api.Modules.Identity.Domain;
using FixFlow.Api.Modules.Identity.Infrastructure.Security;
using FluentAssertions;

namespace FixFlow.UnitTests;

public partial class RefreshTokenHasherTests
{
    private readonly RefreshTokenHasher _sut = new();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex LowercaseSha256HexPattern();

    [Fact]
    public void HashToken_WithValidToken_ShouldReturn64CharacterLowercaseHexHash()
    {
        const string input = "fixflow-deterministic-sample-token-01";

        var hash = _sut.HashToken(input);

        hash.Should().HaveLength(64);
        LowercaseSha256HexPattern().IsMatch(hash).Should().BeTrue();
    }

    [Fact]
    public void HashToken_WithKnownSha256Vector_ShouldMatchExpectedDigest()
    {
        const string input = "abc";
        const string expectedHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

        var hash = _sut.HashToken(input);

        hash.Should().Be(expectedHash);
    }

    [Fact]
    public void HashToken_WhenCalledRepeatedlyWithSameInput_ShouldReturnIdenticalHashes()
    {
        const string input = "fixflow-deterministic-sample-token-01";
        var secondHasher = new RefreshTokenHasher();

        var firstHash = _sut.HashToken(input);
        var secondHash = _sut.HashToken(input);
        var thirdHash = secondHasher.HashToken(input);

        firstHash.Should().Be(secondHash);
        firstHash.Should().Be(thirdHash);
    }

    [Fact]
    public void HashToken_WithDifferentInputs_ShouldReturnDifferentHashes()
    {
        const string firstInput = "fixflow-deterministic-sample-token-01";
        const string secondInput = "fixflow-deterministic-sample-token-02";

        var firstHash = _sut.HashToken(firstInput);
        var secondHash = _sut.HashToken(secondInput);

        firstHash.Should().NotBe(secondHash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void HashToken_WithNullEmptyOrWhitespace_ShouldThrowArgumentException(string? invalidToken)
    {
        var act = () => _sut.HashToken(invalidToken!);

        act.Should().Throw<ArgumentException>()
            .WithParameterName("token");
    }

    [Fact]
    public void HashToken_WithGeneratedRefreshToken_ShouldSatisfyRefreshTokenDomainConstraints()
    {
        IRefreshTokenGenerator generator = new RefreshTokenGenerator();
        var rawToken = generator.GenerateToken();

        var tokenHash = _sut.HashToken(rawToken);
        var entity = RefreshToken.Create(Guid.NewGuid(), tokenHash, DateTime.UtcNow.AddDays(7));

        LowercaseSha256HexPattern().IsMatch(tokenHash).Should().BeTrue();
        tokenHash.Length.Should().BeLessThanOrEqualTo(128);
        entity.TokenHash.Should().Be(tokenHash);
        entity.IsActive.Should().BeTrue();
    }
}
