using FixFlow.Api.Infrastructure.Persistence;
using FixFlow.Api.Modules.Identity.Application;
using Microsoft.EntityFrameworkCore;

namespace FixFlow.Api.Modules.Identity.Infrastructure.Security;

/// <summary>
/// Validates runtime user existence, activation state, and ASP.NET Identity security stamp against PostgreSQL.
/// </summary>
public sealed class JwtUserValidator(FixFlowDbContext dbContext) : IJwtUserValidator
{
    public async Task<JwtUserValidationResult> ValidateAsync(
        Guid userId,
        string? tokenSecurityStamp,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return JwtUserValidationResult.Invalid("Invalid user identifier.");
        }

        if (string.IsNullOrWhiteSpace(tokenSecurityStamp))
        {
            return JwtUserValidationResult.Invalid("Missing security stamp claim.");
        }

        var userState = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.SecurityStamp })
            .FirstOrDefaultAsync(cancellationToken);

        if (userState is null)
        {
            return JwtUserValidationResult.Invalid("User account does not exist.");
        }

        if (!userState.IsActive)
        {
            return JwtUserValidationResult.Invalid("User account is inactive.");
        }

        if (string.IsNullOrWhiteSpace(userState.SecurityStamp) ||
            !string.Equals(userState.SecurityStamp, tokenSecurityStamp, StringComparison.Ordinal))
        {
            return JwtUserValidationResult.Invalid("Security stamp mismatch.");
        }

        return JwtUserValidationResult.Valid();
    }
}
