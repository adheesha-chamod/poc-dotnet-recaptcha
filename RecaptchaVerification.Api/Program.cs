using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace RecaptchaVerification.Api;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        builder.Services.AddControllers();
        builder.Services.AddOpenApi();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddRecaptcha(builder.Configuration);
        builder.Services.Configure<ForwardedHeadersOptions>(
            options => ConfigureForwardedHeaders(options, builder.Configuration));

        var app = builder.Build();

        // Runs first so reCAPTCHA receives the real client IP.
        app.UseForwardedHeaders();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();

            // The test page in wwwroot is for local proof only.
            app.UseDefaultFiles();
            app.UseStaticFiles();
        }

        app.MapControllers();

        app.Run();
    }

    // Forwarded headers are trusted only from listed proxies, so a client can't fake its IP.
    // Loopback is trusted by default.
    private static void ConfigureForwardedHeaders(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

        foreach (var proxy in configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
        {
            options.KnownProxies.Add(IPAddress.Parse(proxy));
        }

        foreach (var network in configuration.GetSection("ForwardedHeaders:KnownIPNetworks").Get<string[]>() ?? [])
        {
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        }
    }
}
