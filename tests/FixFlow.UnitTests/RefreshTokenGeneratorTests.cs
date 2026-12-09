using System.Buffers.Text;
using System.Text.RegularExpressions;
using FixFlow.Api.Modules.Identity.Infrastructure.Security;
using FluentAssertions;

namespace FixFlow.UnitTests;

public partial class RefreshTokenGeneratorTests
{
    private readonly RefreshTokenGenerator _sut = new();

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex Base64UrlPattern();

    [Fact]
    public void GenerateToken_ShouldReturnNonNullOrEmptyString()
    {
        var token = _sut.GenerateToken();

        token.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void GenerateToken_ShouldUseUrlSafeBase64UrlEncodingWithoutPadding()
    {
        var token = _sut.GenerateToken();

        token.Should().NotContain("+");
        token.Should().NotContain("/");
        token.Should().NotContain("=");
        Base64UrlPattern().IsMatch(token).Should().BeTrue();
        token.Length.Should().Be(86); // 64 bytes encoded as unpadded Base64URL = ceil(64 * 4 / 3) = 86 chars
    }

    [Fact]
    public void GenerateToken_ShouldDecodeToExactly64Bytes()
    {
        var token = _sut.GenerateToken();

        var decodedBytes = Base64Url.DecodeFromChars(token);

        decodedBytes.Length.Should().Be(RefreshTokenGenerator.TokenByteLength);
        decodedBytes.Length.Should().Be(64);
    }

    [Fact]
    public void GenerateToken_WhenCalledRepeatedly_ShouldProduceDistinctTokens()
    {
        const int sampleCount = 100;
        var tokens = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < sampleCount; i++)
        {
            tokens.Add(_sut.GenerateToken());
        }

        tokens.Should().HaveCount(sampleCount);
    }

    [Fact]
    public void GenerateToken_RepeatedCallsAcrossInstances_ShouldRemainStatelessAndValid()
    {
        var generatorA = new RefreshTokenGenerator();
        var generatorB = new RefreshTokenGenerator();

        var firstToken = generatorA.GenerateToken();
        var secondToken = generatorA.GenerateToken();
        var thirdToken = generatorB.GenerateToken();

        firstToken.Should().NotBe(secondToken);
        firstToken.Should().NotBe(thirdToken);
        secondToken.Should().NotBe(thirdToken);

        Base64Url.DecodeFromChars(firstToken).Length.Should().Be(64);
        Base64Url.DecodeFromChars(secondToken).Length.Should().Be(64);
        Base64Url.DecodeFromChars(thirdToken).Length.Should().Be(64);
    }
}
