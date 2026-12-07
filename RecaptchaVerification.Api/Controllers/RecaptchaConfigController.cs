using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace RecaptchaVerification.Api.Controllers;

/// <summary>
/// Gives the test page the site key, so the key isn't committed in the page.
/// The site key is public: every page that uses reCAPTCHA includes it.
/// </summary>
[ApiController]
[Route("v1/recaptcha-config")]
public class RecaptchaConfigController(IOptions<RecaptchaOptions> options) : ControllerBase
{
    [HttpGet]
    public ActionResult<RecaptchaClientConfig> Get() => new RecaptchaClientConfig(options.Value.SiteKey);
}

public sealed record RecaptchaClientConfig(string SiteKey);
