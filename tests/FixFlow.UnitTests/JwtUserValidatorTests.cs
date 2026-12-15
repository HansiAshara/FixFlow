using System.IdentityModel.Tokens.Jwt;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Security.Cryptography;
using FixFlow.Api.Common.Security;
using FixFlow.Api.Infrastructure.Persistence;
using FixFlow.Api.Modules.Identity.Application;
using FixFlow.Api.Modules.Identity.Domain;
using FixFlow.Api.Modules.Identity.Infrastructure.Security;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FixFlow.UnitTests;

public class JwtUserValidatorTests
{
    private static JwtOptions CreateJwtOptions() => new()
    {
        SecretKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        Issuer = "FixFlow.Api",
        Audience = "FixFlow.Web",
        ExpiryMinutes = 60,
        RefreshTokenExpiryDays = 7
    };

    private static FixFlowDbContext CreateDbContextWithUsers(params ApplicationUser[] users)
    {
        var queryable = users.AsQueryable();
        var queryProvider = new TestAsyncQueryProvider<ApplicationUser>(queryable.Provider);

        var dbSet = Substitute.For<DbSet<ApplicationUser>, IQueryable<ApplicationUser>, IAsyncEnumerable<ApplicationUser>>();
        ((IQueryable<ApplicationUser>)dbSet).Provider.Returns(queryProvider);
        ((IQueryable<ApplicationUser>)dbSet).Expression.Returns(queryable.Expression);
        ((IQueryable<ApplicationUser>)dbSet).ElementType.Returns(queryable.ElementType);
        ((IQueryable<ApplicationUser>)dbSet).GetEnumerator().Returns(_ => queryable.GetEnumerator());
        ((IAsyncEnumerable<ApplicationUser>)dbSet).GetAsyncEnumerator(Arg.Any<CancellationToken>())
            .Returns(ci => new TestAsyncEnumerator<ApplicationUser>(queryable.GetEnumerator()));

        var dbContext = Substitute.For<FixFlowDbContext>(new DbContextOptions<FixFlowDbContext>());
        dbContext.Users.Returns(dbSet);
        return dbContext;
    }

    [Fact]
    public void GenerateAccessToken_ShouldIncludeSecurityStampClaim()
    {
        var options = CreateJwtOptions();
        var tokenService = new JwtTokenService(Options.Create(options));
        var expectedStamp = "TESTSTAMPVALUE123456";
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "active@fixflow.test",
            UserName = "active@fixflow.test",
            FullName = "Active User",
            SecurityStamp = expectedStamp
        };

        var tokenResult = tokenService.GenerateAccessToken(user, [AppRoles.User]);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(tokenResult.AccessToken);

        jwt.Claims.Should().Contain(c => c.Type == AppClaimTypes.SecurityStamp && c.Value == expectedStamp);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GenerateAccessToken_WhenSecurityStampIsMissing_ShouldThrowInvalidOperationException(string? missingStamp)
    {
        var options = CreateJwtOptions();
        var tokenService = new JwtTokenService(Options.Create(options));
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = "nostamp@fixflow.test",
            UserName = "nostamp@fixflow.test",
            FullName = "No Stamp",
            SecurityStamp = missingStamp
        };

        var act = () => tokenService.GenerateAccessToken(user, [AppRoles.User]);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*security stamp*");
    }

    [Fact]
    public async Task ValidateAsync_WithActiveUserAndMatchingStamp_ShouldReturnValid()
    {
        var userId = Guid.NewGuid();
        const string stamp = "STAMP_MATCH_123";
        var dbContext = CreateDbContextWithUsers(new ApplicationUser
        {
            Id = userId,
            IsActive = true,
            SecurityStamp = stamp
        });
        var validator = new JwtUserValidator(dbContext);

        var result = await validator.ValidateAsync(userId, stamp);

        result.IsValid.Should().BeTrue();
        result.FailureReason.Should().BeNull();
    }

    [Fact]
    public async Task ValidateAsync_WithDeactivatedUser_ShouldReturnInvalid()
    {
        var userId = Guid.NewGuid();
        const string stamp = "STAMP_ACTIVE_123";
        var dbContext = CreateDbContextWithUsers(new ApplicationUser
        {
            Id = userId,
            IsActive = false,
            SecurityStamp = stamp
        });
        var validator = new JwtUserValidator(dbContext);

        var result = await validator.ValidateAsync(userId, stamp);

        result.IsValid.Should().BeFalse();
        result.FailureReason.Should().Contain("inactive");
    }

    [Fact]
    public async Task ValidateAsync_WithNonexistentUser_ShouldReturnInvalid()
    {
        var dbContext = CreateDbContextWithUsers();
        var validator = new JwtUserValidator(dbContext);

        var result = await validator.ValidateAsync(Guid.NewGuid(), "ANY_STAMP");

        result.IsValid.Should().BeFalse();
        result.FailureReason.Should().Contain("does not exist");
    }

    [Fact]
    public async Task ValidateAsync_WithMismatchedStamp_ShouldReturnInvalid()
    {
        var userId = Guid.NewGuid();
        var dbContext = CreateDbContextWithUsers(new ApplicationUser
        {
            Id = userId,
            IsActive = true,
            SecurityStamp = "NEW_ROTATED_STAMP"
        });
        var validator = new JwtUserValidator(dbContext);

        var result = await validator.ValidateAsync(userId, "OLD_STALE_STAMP");

        result.IsValid.Should().BeFalse();
        result.FailureReason.Should().Contain("mismatch");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ValidateAsync_WithMissingOrEmptyTokenStamp_ShouldReturnInvalid(string? tokenStamp)
    {
        var userId = Guid.NewGuid();
        var dbContext = CreateDbContextWithUsers(new ApplicationUser
        {
            Id = userId,
            IsActive = true,
            SecurityStamp = "VALID_DB_STAMP"
        });
        var validator = new JwtUserValidator(dbContext);

        var result = await validator.ValidateAsync(userId, tokenStamp);

        result.IsValid.Should().BeFalse();
        result.FailureReason.Should().Contain("Missing");
    }

    [Fact]
    public async Task ValidateAsync_WithEmptyUserId_ShouldReturnInvalid()
    {
        var dbContext = CreateDbContextWithUsers();
        var validator = new JwtUserValidator(dbContext);

        var result = await validator.ValidateAsync(Guid.Empty, "STAMP");

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task ValidateAsync_WhenStoredSecurityStampIsNull_ShouldReturnInvalid()
    {
        var userId = Guid.NewGuid();
        var dbContext = CreateDbContextWithUsers(new ApplicationUser
        {
            Id = userId,
            IsActive = true,
            SecurityStamp = null
        });
        var validator = new JwtUserValidator(dbContext);

        var result = await validator.ValidateAsync(userId, "ANY_STAMP");

        result.IsValid.Should().BeFalse();
    }

    private sealed class StripAsNoTrackingVisitor : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions) &&
                node.Method.Name == nameof(EntityFrameworkQueryableExtensions.AsNoTracking))
            {
                return Visit(node.Arguments[0]);
            }

            return base.VisitMethodCall(node);
        }
    }

    private sealed class TestAsyncQueryProvider<TEntity>(IQueryProvider inner) : IAsyncQueryProvider
    {
        private static readonly StripAsNoTrackingVisitor Visitor = new();

        public IQueryable CreateQuery(Expression expression) =>
            new TestAsyncEnumerable<TEntity>(Visitor.Visit(expression));

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) =>
            new TestAsyncEnumerable<TElement>(Visitor.Visit(expression));

        public object? Execute(Expression expression) =>
            inner.Execute(Visitor.Visit(expression));

        public TResult Execute<TResult>(Expression expression) =>
            inner.Execute<TResult>(Visitor.Visit(expression));

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            var expectedResultType = typeof(TResult).GetGenericArguments()[0];
            var executionResult = typeof(IQueryProvider)
                .GetMethod(
                    name: nameof(IQueryProvider.Execute),
                    genericParameterCount: 1,
                    types: [typeof(Expression)])!
                .MakeGenericMethod(expectedResultType)
                .Invoke(this, [Visitor.Visit(expression)]);

            return (TResult)typeof(Task)
                .GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(expectedResultType)
                .Invoke(null, [executionResult])!;
        }
    }

    private sealed class TestAsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
    {
        public TestAsyncEnumerable(IEnumerable<T> enumerable) : base(enumerable) { }
        public TestAsyncEnumerable(Expression expression) : base(expression) { }

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());

        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);
    }

    private sealed class TestAsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;

        public ValueTask DisposeAsync()
        {
            inner.Dispose();
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
    }
}
