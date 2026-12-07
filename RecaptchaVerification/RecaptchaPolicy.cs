namespace RecaptchaVerification;

/// <summary>Turns an assessment into a decision using the action's policy.</summary>
public static class RecaptchaPolicy
{
    /// <param name="assessment">The assessment, or <c>null</c> when the request had no token.</param>
    public static RecaptchaResult Evaluate(string action, RecaptchaOptions options, RecaptchaAssessment? assessment)
    {
        var policy = GetPolicy(action, options);
        var enforced = options.Mode == RecaptchaMode.Enforce;

        // A missing token counts as the lowest score, so a blocked script never blocks a customer
        // on an action whose policy allows or flags low scores.
        if (assessment is null)
        {
            return new RecaptchaResult(action, RecaptchaOutcome.MissingToken, LowScoreDecision(policy), enforced, null, []);
        }

        var hardFailure = FindHardFailure(action, options, assessment);
        if (hardFailure is not null)
        {
            return new RecaptchaResult(
                action, hardFailure.Value, RecaptchaDecision.Reject, enforced, assessment.Score, assessment.Reasons);
        }

        // Google omits the score in rare cases; treat that as the lowest score.
        var score = assessment.Score ?? 0.0;
        return score < policy.Threshold
            ? new RecaptchaResult(
                action, RecaptchaOutcome.LowScore, LowScoreDecision(policy), enforced, score, assessment.Reasons)
            : new RecaptchaResult(
                action, RecaptchaOutcome.Passed, RecaptchaDecision.Allow, enforced, score, assessment.Reasons);
    }

    /// <summary>
    /// The token could not be assessed for a reason the client controls: Google rejected the request,
    /// or the token was too long to send. Treated like a missing token, so it never beats sending none.
    /// </summary>
    public static RecaptchaResult NotAssessed(string action, RecaptchaOptions options)
    {
        var policy = GetPolicy(action, options);
        return new RecaptchaResult(
            action, RecaptchaOutcome.NotAssessed, LowScoreDecision(policy), options.Mode == RecaptchaMode.Enforce, null, []);
    }

    public static RecaptchaResult Unavailable(string action, RecaptchaOptions options)
    {
        var policy = GetPolicy(action, options);
        var decision = policy.FailOpen ? RecaptchaDecision.Allow : RecaptchaDecision.FailClosed;
        return new RecaptchaResult(
            action, RecaptchaOutcome.Unavailable, decision, options.Mode == RecaptchaMode.Enforce, null, []);
    }

    public static RecaptchaActionPolicy GetPolicy(string action, RecaptchaOptions options) =>
        options.Actions.TryGetValue(action, out var policy)
            ? policy
            : throw new InvalidOperationException($"No reCAPTCHA policy is configured for action '{action}'.");

    // These mean the token is not genuine for this request, whatever the score.
    private static RecaptchaOutcome? FindHardFailure(
        string action, RecaptchaOptions options, RecaptchaAssessment assessment)
    {
        if (!assessment.Valid)
        {
            return RecaptchaOutcome.InvalidToken;
        }

        // Google treats action names as case-insensitive.
        if (!string.Equals(assessment.Action, action, StringComparison.OrdinalIgnoreCase))
        {
            return RecaptchaOutcome.ActionMismatch;
        }

        if (assessment.Hostname is null
            || !options.AllowedHostnames.Contains(assessment.Hostname, StringComparer.OrdinalIgnoreCase))
        {
            return RecaptchaOutcome.HostnameMismatch;
        }

        return null;
    }

    private static RecaptchaDecision LowScoreDecision(RecaptchaActionPolicy policy) => policy.LowScore switch
    {
        LowScoreResponse.Allow => RecaptchaDecision.Allow,
        LowScoreResponse.Flag => RecaptchaDecision.Flag,
        LowScoreResponse.Block => RecaptchaDecision.Reject,
        _ => throw new ArgumentOutOfRangeException(nameof(policy), policy.LowScore, "Unknown low-score response."),
    };
}

/// <summary>What the verification found.</summary>
public enum RecaptchaOutcome
{
    Passed,
    LowScore,
    MissingToken,
    InvalidToken,
    ActionMismatch,
    HostnameMismatch,
    NotAssessed,
    Unavailable,
}

/// <summary>What the action's policy says to do.</summary>
public enum RecaptchaDecision
{
    Allow,
    Flag,
    Reject,
    FailClosed,
}

/// <param name="Enforced">
/// <c>false</c> in monitor mode, where the decision is only logged and the request always goes through.
/// </param>
public sealed record RecaptchaResult(
    string Action,
    RecaptchaOutcome Outcome,
    RecaptchaDecision Decision,
    bool Enforced,
    double? Score,
    IReadOnlyList<string> Reasons)
{
    /// <summary>The request goes through, but the endpoint should apply its softer response for suspected bots.</summary>
    public bool IsFlagged => Enforced && Decision == RecaptchaDecision.Flag;

    public bool IsBlocked => Enforced && Decision is RecaptchaDecision.Reject or RecaptchaDecision.FailClosed;
}
