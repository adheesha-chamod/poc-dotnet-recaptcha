namespace RecaptchaVerification.Tests;

public class RecaptchaPolicyTests
{
    private static RecaptchaOptions Options(RecaptchaMode mode = RecaptchaMode.Enforce) => new()
    {
        Mode = mode,
        AllowedHostnames = ["localhost"],
        Actions = new(StringComparer.OrdinalIgnoreCase)
        {
            ["search"] = new() { Threshold = 0.5, LowScore = LowScoreResponse.Flag, FailOpen = true },
            ["lookup"] = new() { Threshold = 0.5, LowScore = LowScoreResponse.Block, FailOpen = false },
            ["browse"] = new() { Threshold = 0.5, LowScore = LowScoreResponse.Allow, FailOpen = true },
        },
    };

    private static RecaptchaAssessment Assessment(
        double? score, string action, string hostname = "localhost", bool valid = true) =>
        new(valid, valid ? null : "MALFORMED", action, hostname, score, []);

    [Theory]
    [InlineData(0.9)]
    [InlineData(0.5)]
    public void Score_at_or_above_threshold_passes(double score)
    {
        var result = RecaptchaPolicy.Evaluate("lookup", Options(), Assessment(score, "lookup"));

        Assert.Equal(RecaptchaOutcome.Passed, result.Outcome);
        Assert.Equal(RecaptchaDecision.Allow, result.Decision);
        Assert.False(result.IsBlocked);
        Assert.False(result.IsFlagged);
    }

    [Theory]
    [InlineData("browse", RecaptchaDecision.Allow, false, false)]
    [InlineData("search", RecaptchaDecision.Flag, true, false)]
    [InlineData("lookup", RecaptchaDecision.Reject, false, true)]
    public void Low_score_follows_the_action_policy(
        string action, RecaptchaDecision decision, bool flagged, bool blocked)
    {
        var result = RecaptchaPolicy.Evaluate(action, Options(), Assessment(0.1, action));

        Assert.Equal(RecaptchaOutcome.LowScore, result.Outcome);
        Assert.Equal(decision, result.Decision);
        Assert.Equal(flagged, result.IsFlagged);
        Assert.Equal(blocked, result.IsBlocked);
    }

    [Theory]
    [InlineData("search", RecaptchaDecision.Flag)]
    [InlineData("lookup", RecaptchaDecision.Reject)]
    public void Missing_token_counts_as_the_lowest_score(string action, RecaptchaDecision decision)
    {
        var result = RecaptchaPolicy.Evaluate(action, Options(), assessment: null);

        Assert.Equal(RecaptchaOutcome.MissingToken, result.Outcome);
        Assert.Equal(decision, result.Decision);
    }

    [Fact]
    public void Invalid_token_is_rejected_even_when_the_policy_only_flags()
    {
        var result = RecaptchaPolicy.Evaluate("search", Options(), Assessment(0.9, "search", valid: false));

        Assert.Equal(RecaptchaOutcome.InvalidToken, result.Outcome);
        Assert.True(result.IsBlocked);
    }

    [Fact]
    public void Token_for_another_action_is_rejected()
    {
        var result = RecaptchaPolicy.Evaluate("search", Options(), Assessment(0.9, "login"));

        Assert.Equal(RecaptchaOutcome.ActionMismatch, result.Outcome);
        Assert.True(result.IsBlocked);
    }

    [Fact]
    public void Action_names_match_regardless_of_case()
    {
        var result = RecaptchaPolicy.Evaluate("search", Options(), Assessment(0.9, "SEARCH"));

        Assert.Equal(RecaptchaOutcome.Passed, result.Outcome);
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData(null)]
    public void Token_from_an_unknown_host_is_rejected(string? hostname)
    {
        var assessment = new RecaptchaAssessment(true, null, "search", hostname, 0.9, []);

        var result = RecaptchaPolicy.Evaluate("search", Options(), assessment);

        Assert.Equal(RecaptchaOutcome.HostnameMismatch, result.Outcome);
        Assert.True(result.IsBlocked);
    }

    [Fact]
    public void Missing_score_counts_as_the_lowest_score()
    {
        var result = RecaptchaPolicy.Evaluate("lookup", Options(), Assessment(null, "lookup"));

        Assert.Equal(RecaptchaOutcome.LowScore, result.Outcome);
        Assert.True(result.IsBlocked);
    }

    [Theory]
    [InlineData("search", RecaptchaDecision.Flag)]
    [InlineData("lookup", RecaptchaDecision.Reject)]
    public void Token_that_could_not_be_assessed_counts_as_the_lowest_score(string action, RecaptchaDecision decision)
    {
        var result = RecaptchaPolicy.NotAssessed(action, Options());

        Assert.Equal(RecaptchaOutcome.NotAssessed, result.Outcome);
        Assert.Equal(decision, result.Decision);
    }

    [Theory]
    [InlineData("search", RecaptchaDecision.Allow, false)]
    [InlineData("lookup", RecaptchaDecision.FailClosed, true)]
    public void Unavailable_follows_fail_open_setting(string action, RecaptchaDecision decision, bool blocked)
    {
        var result = RecaptchaPolicy.Unavailable(action, Options());

        Assert.Equal(RecaptchaOutcome.Unavailable, result.Outcome);
        Assert.Equal(decision, result.Decision);
        Assert.Equal(blocked, result.IsBlocked);
    }

    [Fact]
    public void Monitor_mode_never_blocks_or_flags()
    {
        var options = Options(RecaptchaMode.Monitor);

        var rejected = RecaptchaPolicy.Evaluate("lookup", options, Assessment(0.9, "lookup", valid: false));
        var flagged = RecaptchaPolicy.Evaluate("search", options, Assessment(0.1, "search"));
        var failedClosed = RecaptchaPolicy.Unavailable("lookup", options);

        Assert.Equal(RecaptchaDecision.Reject, rejected.Decision);
        Assert.False(rejected.IsBlocked);
        Assert.Equal(RecaptchaDecision.Flag, flagged.Decision);
        Assert.False(flagged.IsFlagged);
        Assert.False(failedClosed.IsBlocked);
    }

    [Fact]
    public void Unknown_action_throws()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => RecaptchaPolicy.Evaluate("checkout", Options(), assessment: null));

        Assert.Contains("checkout", error.Message);
    }
}
