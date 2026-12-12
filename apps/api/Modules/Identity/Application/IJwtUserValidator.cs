namespace FixFlow.Api.Modules.Identity.Application;

/// <summary>
/// Represents the outcome of validating a JWT principal against persisted user account state.
/// </summary>
public sealed record JwtUserValidationResult(bool IsValid, string? FailureReason = null)
{
    public static JwtUserValidationResult Valid() => new(true);

    public static JwtUserValidationResult Invalid(string failureReason) =>
        new(false, failureReason);
}

/// <summary>
/// Validates that an authenticated JWT corresponds to an existing, active user with a matching security stamp.
/// </summary>
public interface IJwtUserValidator
{
    Task<JwtUserValidationResult> ValidateAsync(
        Guid userId,
        string? tokenSecurityStamp,
        CancellationToken cancellationToken = default);
}
