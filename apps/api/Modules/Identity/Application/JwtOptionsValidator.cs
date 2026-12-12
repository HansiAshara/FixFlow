using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FixFlow.Api.Modules.Identity.Application;

/// <summary>
/// Validates <see cref="JwtOptions"/> at application startup to enforce strong signing keys and valid lifetimes.
/// </summary>
public sealed class JwtOptionsValidator(IHostEnvironment environment) : IValidateOptions<JwtOptions>
{
    public const int MinimumSecretKeyByteLength = 32;

    private static readonly string[] KnownPlaceholderSecrets =
    [
        "FixFlow_Super_Secure_Local_Development_Key_At_Least_32_Bytes_Long_2026!",
        "REPLACE_WITH_LOCAL_DEV_JWT_SECRET_AT_LEAST_32_BYTES_LONG"
    ];

    private static readonly string[] DisallowedPlaceholderMarkers =
    [
        "REPLACE_WITH",
        "CHANGE_ME",
        "PLACEHOLDER",
        "YOUR_JWT_SECRET",
        "YOUR_SECRET_KEY"
    ];

    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.SecretKey))
        {
            failures.Add("Jwt:SecretKey is required.");
        }
        else
        {
            if (Encoding.UTF8.GetByteCount(options.SecretKey) < MinimumSecretKeyByteLength)
            {
                failures.Add($"Jwt:SecretKey must be at least {MinimumSecretKeyByteLength} UTF-8 bytes.");
            }

            if (!environment.IsDevelopment() && IsKnownPlaceholderSecret(options.SecretKey))
            {
                failures.Add("Jwt:SecretKey cannot use a development or placeholder secret outside the Development environment.");
            }
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add("Jwt:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add("Jwt:Audience is required.");
        }

        if (options.ExpiryMinutes <= 0)
        {
            failures.Add("Jwt:ExpiryMinutes must be greater than zero.");
        }

        if (options.RefreshTokenExpiryDays <= 0)
        {
            failures.Add("Jwt:RefreshTokenExpiryDays must be greater than zero.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }

    private static bool IsKnownPlaceholderSecret(string secretKey)
    {
        foreach (var known in KnownPlaceholderSecrets)
        {
            if (string.Equals(secretKey, known, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        foreach (var marker in DisallowedPlaceholderMarkers)
        {
            if (secretKey.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
