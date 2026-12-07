namespace RecaptchaVerification;

public sealed class RecaptchaOptions
{
    public const string SectionName = "Recaptcha";

    /// <summary>Google Cloud API key restricted to the reCAPTCHA Enterprise API. Keep it in a secret store.</summary>
    public string ApiKey { get; set; } = string.Empty;

    public string ProjectId { get; set; } = string.Empty;

    /// <summary>The reCAPTCHA key ID the frontend uses to create tokens.</summary>
    public string SiteKey { get; set; } = string.Empty;

    public Uri BaseAddress { get; set; } = new("https://recaptchaenterprise.googleapis.com/");

    /// <summary>How long to wait for Google before the action's fail-open or fail-closed rule applies.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(3);

    public RecaptchaMode Mode { get; set; } = RecaptchaMode.Monitor;

    /// <summary>Hostnames a valid token may come from. A token from any other host is rejected.</summary>
    public List<string> AllowedHostnames { get; set; } = [];

    /// <summary>
    /// Request header holding the client's JA4 fingerprint, set by a trusted CDN or proxy.
    /// Leave empty unless the origin is reachable only through that proxy, as clients can set the header themselves.
    /// </summary>
    public string? Ja4HeaderName { get; set; }

    public Dictionary<string, RecaptchaActionPolicy> Actions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public enum RecaptchaMode
{
    /// <summary>Assess and log every request, but never block or flag one.</summary>
    Monitor,

    /// <summary>Apply each action's policy.</summary>
    Enforce,
}

public sealed class RecaptchaActionPolicy
{
    /// <summary>Scores below this value count as low. Scores range from 0.0 (likely a bot) to 1.0 (likely a person).</summary>
    public double Threshold { get; set; } = 0.5;

    public LowScoreResponse LowScore { get; set; } = LowScoreResponse.Flag;

    /// <summary>Whether to let the request through when Google can't be reached in time.</summary>
    public bool FailOpen { get; set; } = true;
}

public enum LowScoreResponse
{
    Allow,
    Flag,
    Block,
}
