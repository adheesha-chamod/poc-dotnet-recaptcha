using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace RecaptchaVerification;

public static class RecaptchaServiceCollectionExtensions
{
    /// <summary>
    /// Registers reCAPTCHA verification from the <c>Recaptcha</c> configuration section.
    /// Invalid settings stop the app at startup.
    /// </summary>
    public static IServiceCollection AddRecaptcha(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RecaptchaOptions>()
            .Bind(configuration.GetSection(RecaptchaOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RecaptchaOptions>, RecaptchaOptionsValidator>();

        services.AddHttpClient<RecaptchaClient>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<RecaptchaOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = options.Timeout;
        });

        return services;
    }

    /// <summary>The result of the reCAPTCHA check, or <c>null</c> if the endpoint has no <see cref="RequireRecaptchaAttribute"/>.</summary>
    public static RecaptchaResult? GetRecaptchaResult(this HttpContext httpContext) =>
        httpContext.Features.Get<RecaptchaResult>();
}
