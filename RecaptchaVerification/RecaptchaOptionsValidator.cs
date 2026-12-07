using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace RecaptchaVerification;

public sealed partial class RecaptchaOptionsValidator : IValidateOptions<RecaptchaOptions>
{
    private static readonly TimeSpan MaxTimeout = TimeSpan.FromSeconds(30);

    public ValidateOptionsResult Validate(string? name, RecaptchaOptions options)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            errors.Add("Recaptcha:ApiKey is required.");
        }

        if (string.IsNullOrWhiteSpace(options.ProjectId))
        {
            errors.Add("Recaptcha:ProjectId is required.");
        }

        if (string.IsNullOrWhiteSpace(options.SiteKey))
        {
            errors.Add("Recaptcha:SiteKey is required.");
        }

        if (!options.BaseAddress.IsAbsoluteUri)
        {
            errors.Add("Recaptcha:BaseAddress must be an absolute URI.");
        }

        if (options.Timeout <= TimeSpan.Zero || options.Timeout > MaxTimeout)
        {
            errors.Add($"Recaptcha:Timeout must be greater than zero and at most {MaxTimeout}.");
        }

        if (options.AllowedHostnames.Count == 0 || options.AllowedHostnames.Any(string.IsNullOrWhiteSpace))
        {
            errors.Add("Recaptcha:AllowedHostnames needs at least one hostname and no empty entries.");
        }

        if (options.Actions.Count == 0)
        {
            errors.Add("Recaptcha:Actions needs at least one action.");
        }

        foreach (var (action, policy) in options.Actions)
        {
            if (!ActionNamePattern().IsMatch(action))
            {
                errors.Add($"Recaptcha:Actions:{action} is not a valid action name. Use only letters, digits, '/' and '_'.");
            }

            if (policy.Threshold is < 0.0 or > 1.0)
            {
                errors.Add($"Recaptcha:Actions:{action}:Threshold must be between 0.0 and 1.0.");
            }
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    // Google allows only alphanumeric characters, slashes and underscores in action names.
    [GeneratedRegex("^[A-Za-z0-9/_]+$")]
    private static partial Regex ActionNamePattern();
}
