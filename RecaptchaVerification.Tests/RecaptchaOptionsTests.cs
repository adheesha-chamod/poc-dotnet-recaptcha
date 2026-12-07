using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace RecaptchaVerification.Tests;

public class RecaptchaOptionsTests
{
    private static Dictionary<string, string?> ValidSettings() => new()
    {
        ["Recaptcha:ApiKey"] = "key",
        ["Recaptcha:ProjectId"] = "project",
        ["Recaptcha:SiteKey"] = "site",
        ["Recaptcha:AllowedHostnames:0"] = "localhost",
        ["Recaptcha:Actions:create_booking:Threshold"] = "0.7",
        ["Recaptcha:Actions:create_booking:LowScore"] = "Block",
        ["Recaptcha:Actions:create_booking:FailOpen"] = "false",
    };

    private static RecaptchaOptions Resolve(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddRecaptcha(configuration);
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<RecaptchaOptions>>().Value;
    }

    [Fact]
    public void Binds_settings_and_looks_up_actions_regardless_of_case()
    {
        var options = Resolve(ValidSettings());

        var policy = RecaptchaPolicy.GetPolicy("CREATE_BOOKING", options);
        Assert.Equal(0.7, policy.Threshold);
        Assert.Equal(LowScoreResponse.Block, policy.LowScore);
        Assert.False(policy.FailOpen);
        Assert.Equal(RecaptchaMode.Monitor, options.Mode);
    }

    [Theory]
    [InlineData("Recaptcha:ApiKey", "")]
    [InlineData("Recaptcha:ProjectId", "")]
    [InlineData("Recaptcha:SiteKey", "")]
    [InlineData("Recaptcha:AllowedHostnames:0", "")]
    [InlineData("Recaptcha:Timeout", "00:00:00")]
    [InlineData("Recaptcha:Actions:create_booking:Threshold", "1.5")]
    public void Rejects_invalid_settings(string key, string value)
    {
        var settings = ValidSettings();
        settings[key] = value;

        var error = Assert.Throws<OptionsValidationException>(() => Resolve(settings));

        Assert.Contains(key.Split(':')[1], error.Message);
    }

    [Fact]
    public void Rejects_action_names_google_does_not_allow()
    {
        var settings = ValidSettings();
        settings["Recaptcha:Actions:create-booking:Threshold"] = "0.5";

        var error = Assert.Throws<OptionsValidationException>(() => Resolve(settings));

        Assert.Contains("create-booking", error.Message);
    }
}
