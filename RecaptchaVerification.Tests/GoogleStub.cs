using WireMock.Matchers;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace RecaptchaVerification.Tests;

/// <summary>Stands in for the CreateAssessment API. Each stub answers only for its own token.</summary>
public sealed class GoogleStub : IDisposable
{
    public const string ApiKey = "test-api-key";
    public const string ProjectId = "test-project";
    public const string SiteKey = "test-site-key";
    public const string AssessmentsPath = "/v1/projects/" + ProjectId + "/assessments";

    public WireMockServer Server { get; } = WireMockServer.Start();

    public string Url => Server.Url!;

    public void Assessment(
        string token,
        double? score,
        string action,
        string hostname = "localhost",
        bool valid = true,
        string? invalidReason = null,
        TimeSpan? delay = null)
    {
        var body = new
        {
            name = "projects/123/assessments/b6ac310000000000",
            tokenProperties = new { valid, invalidReason, hostname, action, createTime = "2026-12-07T10:00:00Z" },
            riskAnalysis = new { score, reasons = score < 0.5 ? new[] { "AUTOMATION" } : [] },

            // Google repeats the request's event, including the token.
            @event = new { token },
        };

        var response = Response.Create().WithStatusCode(200).WithBodyAsJson(body);
        if (delay is not null)
        {
            response = response.WithDelay(delay.Value);
        }

        Server.Given(RequestFor(token)).RespondWith(response);
    }

    public void Error(string token, int statusCode) =>
        Server.Given(RequestFor(token)).RespondWith(
            Response.Create().WithStatusCode(statusCode).WithBody("{\"error\":{\"code\":" + statusCode + "}}"));

    public void RawBody(string token, string body) =>
        Server.Given(RequestFor(token)).RespondWith(Response.Create().WithStatusCode(200).WithBody(body));

    public void Dispose() => Server.Stop();

    // Matching on the API key header proves the client sends it there.
    private static IRequestBuilder RequestFor(string token) =>
        Request.Create()
            .WithPath(AssessmentsPath)
            .UsingPost()
            .WithHeader("x-goog-api-key", ApiKey)
            .WithBody(new JsonPartialMatcher(new { @event = new { token } }));
}
