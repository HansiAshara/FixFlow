using System.Security.Claims;
using FixFlow.Api.Common.Security;
using FluentAssertions;
using Microsoft.AspNetCore.Http;

namespace FixFlow.UnitTests;

public class CurrentUserProviderTests
{
    private static CurrentUserProvider CreateProvider(ClaimsPrincipal? principal)
    {
        var accessor = new HttpContextAccessor
        {
            HttpContext = principal is null
                ? null
                : new DefaultHttpContext { User = principal }
        };

        return new CurrentUserProvider(accessor);
    }

    private static ClaimsPrincipal CreateAuthenticatedPrincipal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType: "Bearer"));

    [Fact]
    public void Email_WhenClaimTypesEmailIsPresent_ShouldReturnEmail()
    {
        var principal = CreateAuthenticatedPrincipal(new Claim(ClaimTypes.Email, "user@fixflow.test"));
        var sut = CreateProvider(principal);

        sut.Email.Should().Be("user@fixflow.test");
    }

    [Fact]
    public void Email_WhenStandardJwtEmailClaimIsPresent_ShouldReturnEmail()
    {
        var principal = CreateAuthenticatedPrincipal(new Claim("email", "jwt-user@fixflow.test"));
        var sut = CreateProvider(principal);

        sut.Email.Should().Be("jwt-user@fixflow.test");
    }

    [Fact]
    public void Email_WhenBothEmailClaimsExist_ShouldPreferClaimTypesEmail()
    {
        var principal = CreateAuthenticatedPrincipal(
            new Claim(ClaimTypes.Email, "mapped@fixflow.test"),
            new Claim("email", "raw@fixflow.test"));
        var sut = CreateProvider(principal);

        sut.Email.Should().Be("mapped@fixflow.test");
    }

    [Fact]
    public void UserId_WhenNameIdentifierClaimIsPresent_ShouldReturnParsedGuid()
    {
        var expectedId = Guid.NewGuid();
        var principal = CreateAuthenticatedPrincipal(new Claim(ClaimTypes.NameIdentifier, expectedId.ToString()));
        var sut = CreateProvider(principal);

        sut.UserId.Should().Be(expectedId);
    }

    [Fact]
    public void UserId_WhenSubClaimIsPresent_ShouldReturnParsedGuid()
    {
        var expectedId = Guid.NewGuid();
        var principal = CreateAuthenticatedPrincipal(new Claim("sub", expectedId.ToString()));
        var sut = CreateProvider(principal);

        sut.UserId.Should().Be(expectedId);
    }

    [Fact]
    public void UserId_WhenSubjectIsNotAGuid_ShouldReturnNull()
    {
        var principal = CreateAuthenticatedPrincipal(new Claim("sub", "not-a-guid"));
        var sut = CreateProvider(principal);

        sut.UserId.Should().BeNull();
    }

    [Fact]
    public void Roles_AndIsInRole_ShouldResolveAssignedRolesWithSecurityStampPresent()
    {
        var principal = CreateAuthenticatedPrincipal(
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(AppClaimTypes.SecurityStamp, "STAMP_123"),
            new Claim(ClaimTypes.Role, AppRoles.User),
            new Claim(ClaimTypes.Role, AppRoles.Technician));
        var sut = CreateProvider(principal);

        sut.IsAuthenticated.Should().BeTrue();
        sut.Roles.Should().BeEquivalentTo([AppRoles.User, AppRoles.Technician]);
        sut.IsInRole(AppRoles.User).Should().BeTrue();
        sut.IsInRole(AppRoles.Technician).Should().BeTrue();
        sut.IsInRole(AppRoles.Admin).Should().BeFalse();
    }

    [Fact]
    public void Properties_WhenHttpContextIsNull_ShouldReturnUnauthenticatedDefaults()
    {
        var sut = CreateProvider(null);

        sut.IsAuthenticated.Should().BeFalse();
        sut.UserId.Should().BeNull();
        sut.Email.Should().BeNull();
        sut.Roles.Should().BeEmpty();
        sut.IsInRole(AppRoles.User).Should().BeFalse();
    }

    [Fact]
    public void Properties_WhenPrincipalIsUnauthenticated_ShouldReturnUnauthenticatedAndAllowSafeDefaults()
    {
        var unauthenticatedPrincipal = new ClaimsPrincipal(new ClaimsIdentity());
        var sut = CreateProvider(unauthenticatedPrincipal);

        sut.IsAuthenticated.Should().BeFalse();
        sut.UserId.Should().BeNull();
        sut.Email.Should().BeNull();
        sut.Roles.Should().BeEmpty();
        sut.IsInRole(AppRoles.Admin).Should().BeFalse();
    }
}
