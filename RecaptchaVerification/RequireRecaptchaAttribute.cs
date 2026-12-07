using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RecaptchaVerification;

/// <summary>
/// Verifies the reCAPTCHA token in the <c>X-Recaptcha-Token</c> header before the action runs,
/// and applies the policy configured for <paramref name="action"/>.
/// </summary>
/// <param name="action">The action name the frontend passed to <c>grecaptcha.enterprise.execute</c>.</param>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public sealed class RequireRecaptchaAttribute(string action) : Attribute, IFilterFactory
{
    public const string TokenHeader = "X-Recaptcha-Token";

    public string Action { get; } = action;

    public bool IsReusable => false;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider) =>
        ActivatorUtilities.CreateInstance<RecaptchaFilter>(serviceProvider, Action);
}

internal sealed class RecaptchaFilter(
    string action,
    RecaptchaClient client,
    IOptions<RecaptchaOptions> options,
    ProblemDetailsFactory problemDetailsFactory,
    ILogger<RecaptchaFilter> logger) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        var result = await VerifyAsync(httpContext);

        httpContext.Features.Set(result);
        Log(result);

        if (result.IsBlocked)
        {
            context.Result = Problem(httpContext, result.Decision);
            return;
        }

        await next();
    }

    private async Task<RecaptchaResult> VerifyAsync(HttpContext httpContext)
    {
        var settings = options.Value;
        var token = httpContext.Request.Headers[RequireRecaptchaAttribute.TokenHeader].ToString().Trim();
        if (token.Length == 0)
        {
            return RecaptchaPolicy.Evaluate(action, settings, assessment: null);
        }

        var request = new RecaptchaRequest(
            token,
            action,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            NullIfEmpty(httpContext.Request.Headers.UserAgent.ToString()),
            string.IsNullOrEmpty(settings.Ja4HeaderName)
                ? null
                : NullIfEmpty(httpContext.Request.Headers[settings.Ja4HeaderName].ToString()));

        try
        {
            var assessment = await client.CreateAssessmentAsync(request, httpContext.RequestAborted);
            return RecaptchaPolicy.Evaluate(action, settings, assessment);
        }
        catch (RecaptchaUnavailableException ex)
        {
            logger.LogWarning(ex, "reCAPTCHA assessment for action {Action} failed", action);
            return RecaptchaPolicy.Unavailable(action, settings);
        }
    }

    // Logs never include the token or the API key.
    private void Log(RecaptchaResult result)
    {
        var level = result.Outcome == RecaptchaOutcome.Passed ? LogLevel.Information : LogLevel.Warning;
        logger.Log(
            level,
            "reCAPTCHA {Action}: outcome {Outcome}, decision {Decision}, enforced {Enforced}, score {Score}, reasons {Reasons}",
            result.Action,
            result.Outcome,
            result.Decision,
            result.Enforced,
            result.Score,
            result.Reasons);
    }

    // The response never says why, so a bot can't learn which check it failed.
    private ObjectResult Problem(HttpContext httpContext, RecaptchaDecision decision)
    {
        var (status, title) = decision == RecaptchaDecision.FailClosed
            ? (StatusCodes.Status503ServiceUnavailable, "Verification is temporarily unavailable. Please try again.")
            : (StatusCodes.Status403Forbidden, "The request could not be verified.");

        var problem = problemDetailsFactory.CreateProblemDetails(httpContext, status, title);
        return new ObjectResult(problem) { StatusCode = status };
    }

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
}
