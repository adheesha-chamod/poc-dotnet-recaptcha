using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RecaptchaVerification.Api;
using RecaptchaVerification.Api.Controllers;
using RecaptchaVerification.Api.Models;

namespace RecaptchaVerification.Tests;

/// <summary>Runs the API in memory against the Google stub, using the action policies in appsettings.json.</summary>
public sealed class EndpointTests : IDisposable
{
    private const string SearchUrl = "/v1/offers?origin=LHR&destination=JFK&departureDate=2027-01-15";

    private readonly GoogleStub google = new();
    private readonly LogCollector logs = new();
    private readonly List<IDisposable> disposables = [];

    public void Dispose()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }

        google.Dispose();
    }

    private HttpClient CreateClient(string mode = "Enforce")
    {
        var factory = new ApiFactory(logs, new Dictionary<string, string?>
        {
            ["Recaptcha:ApiKey"] = GoogleStub.ApiKey,
            ["Recaptcha:ProjectId"] = GoogleStub.ProjectId,
            ["Recaptcha:SiteKey"] = GoogleStub.SiteKey,
            ["Recaptcha:BaseAddress"] = google.Url,
            ["Recaptcha:Timeout"] = "00:00:01",
            ["Recaptcha:Mode"] = mode,
            ["Recaptcha:AllowedHostnames:0"] = "localhost",
        });
        disposables.Add(factory);
        var client = factory.CreateClient();
        disposables.Add(client);
        return client;
    }

    private static HttpRequestMessage Search(string? token) => WithToken(new HttpRequestMessage(HttpMethod.Get, SearchUrl), token);

    private static HttpRequestMessage CreateDraft(string? token) => WithToken(
        new HttpRequestMessage(HttpMethod.Post, "/v1/draft-bookings")
        {
            Content = JsonContent.Create(new CreateDraftBookingRequest("OF-1", 2)),
        },
        token);

    private static HttpRequestMessage Lookup(string? token) => WithToken(
        new HttpRequestMessage(HttpMethod.Post, "/v1/booking-lookups")
        {
            Content = JsonContent.Create(new BookingLookupRequest("ABC123", "Doe")),
        },
        token);

    private static HttpRequestMessage WithToken(HttpRequestMessage request, string? token)
    {
        if (token is not null)
        {
            request.Headers.Add(RequireRecaptchaAttribute.TokenHeader, token);
        }

        return request;
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Search_with_a_good_score_returns_offers()
    {
        google.Assessment("good", 0.9, "flight_search");

        var response = await CreateClient().SendAsync(Search("good"), Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var offers = await response.Content.ReadFromJsonAsync<Offer[]>(Cancel);
        Assert.NotEmpty(offers!);
    }

    [Fact]
    public async Task Search_still_works_when_google_is_down()
    {
        google.Error("token", 503);

        var response = await CreateClient().SendAsync(Search("token"), Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Search_still_works_without_a_token()
    {
        var response = await CreateClient().SendAsync(Search(null), Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(google.Server.LogEntries);
    }

    [Fact]
    public async Task Token_made_for_another_action_is_rejected()
    {
        google.Assessment("login-token", 0.9, "login");

        var response = await CreateClient().SendAsync(Search("login-token"), Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Draft_booking_with_a_good_score_gets_the_standard_hold()
    {
        google.Assessment("good", 0.9, "create_booking");

        var response = await CreateClient().SendAsync(CreateDraft("good"), Cancel);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertHold(await response.Content.ReadFromJsonAsync<DraftBooking>(Cancel), DraftBookingsController.StandardHold);
    }

    [Fact]
    public async Task Draft_booking_with_a_low_score_is_created_with_a_shorter_hold()
    {
        google.Assessment("low", 0.1, "create_booking");

        var response = await CreateClient().SendAsync(CreateDraft("low"), Cancel);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertHold(await response.Content.ReadFromJsonAsync<DraftBooking>(Cancel), DraftBookingsController.FlaggedHold);
    }

    [Fact]
    public async Task Draft_booking_with_a_low_score_gets_the_standard_hold_in_monitor_mode()
    {
        google.Assessment("low", 0.1, "create_booking");

        var response = await CreateClient(mode: "Monitor").SendAsync(CreateDraft("low"), Cancel);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertHold(await response.Content.ReadFromJsonAsync<DraftBooking>(Cancel), DraftBookingsController.StandardHold);
    }

    [Fact]
    public async Task Lookup_with_a_good_score_returns_the_booking()
    {
        google.Assessment("good", 0.9, "retrieve_booking");

        var response = await CreateClient().SendAsync(Lookup("good"), Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var booking = await response.Content.ReadFromJsonAsync<BookingSummary>(Cancel);
        Assert.Equal("ABC123", booking!.BookingReference);
    }

    [Fact]
    public async Task Lookup_with_a_low_score_is_rejected_without_saying_why()
    {
        google.Assessment("low", 0.1, "retrieve_booking");

        var response = await CreateClient().SendAsync(Lookup("low"), Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Cancel);
        var problem = System.Text.Json.JsonSerializer.Deserialize<ProblemDetails>(
            body, System.Text.Json.JsonSerializerOptions.Web);
        Assert.Equal(403, problem!.Status);
        Assert.Equal("The request could not be verified.", problem.Title);
        Assert.DoesNotContain("score", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AUTOMATION", body);
    }

    [Fact]
    public async Task Lookup_without_a_token_is_rejected()
    {
        var response = await CreateClient().SendAsync(Lookup(null), Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(google.Server.LogEntries);
    }

    [Fact]
    public async Task Lookup_with_an_invalid_token_is_rejected()
    {
        google.Assessment("bad", null, "", valid: false, invalidReason: "MALFORMED");

        var response = await CreateClient().SendAsync(Lookup("bad"), Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Lookup_with_a_token_from_another_site_is_rejected()
    {
        google.Assessment("elsewhere", 0.9, "retrieve_booking", hostname: "evil.example");

        var response = await CreateClient().SendAsync(Lookup("elsewhere"), Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Lookup_fails_closed_when_google_is_down()
    {
        google.Error("token", 500);

        var response = await CreateClient().SendAsync(Lookup("token"), Cancel);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Lookup_fails_closed_when_google_is_too_slow()
    {
        google.Assessment("slow", 0.9, "retrieve_booking", delay: TimeSpan.FromSeconds(3));

        var response = await CreateClient().SendAsync(Lookup("slow"), Cancel);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Draft_booking_with_a_token_google_rejects_gets_the_shorter_hold_not_a_pass()
    {
        google.Error("crafted", 400);

        var response = await CreateClient().SendAsync(CreateDraft("crafted"), Cancel);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertHold(await response.Content.ReadFromJsonAsync<DraftBooking>(Cancel), DraftBookingsController.FlaggedHold);
    }

    [Fact]
    public async Task Lookup_with_a_token_google_rejects_is_refused_not_failed_closed()
    {
        google.Error("crafted", 400);

        var response = await CreateClient().SendAsync(Lookup("crafted"), Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Oversized_token_is_not_sent_to_google_and_gets_the_shorter_hold()
    {
        var response = await CreateClient().SendAsync(CreateDraft(new string('a', 10_000)), Cancel);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertHold(await response.Content.ReadFromJsonAsync<DraftBooking>(Cancel), DraftBookingsController.FlaggedHold);
        Assert.Empty(google.Server.LogEntries);
    }

    [Fact]
    public async Task Lookup_with_a_low_score_goes_through_in_monitor_mode()
    {
        google.Assessment("low", 0.1, "retrieve_booking");

        var response = await CreateClient(mode: "Monitor").SendAsync(Lookup("low"), Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_body_is_rejected_before_any_assessment()
    {
        var request = WithToken(
            new HttpRequestMessage(HttpMethod.Post, "/v1/booking-lookups")
            {
                Content = JsonContent.Create(new { bookingReference = "TOO-LONG-REF", lastName = "" }),
            },
            "token");

        var response = await CreateClient().SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(google.Server.LogEntries);
    }

    [Fact]
    public async Task Logs_the_google_request_and_response_as_separate_entries()
    {
        google.Assessment("logged-token-value", 0.1, "create_booking");

        await CreateClient().SendAsync(CreateDraft("logged-token-value"), Cancel);

        var request = Assert.Single(logs.Messages, message => message.StartsWith("POST "));
        Assert.StartsWith($"POST {google.Url}{GoogleStub.AssessmentsPath}", request);
        Assert.Matches(@"headers:?
x-goog-api-key: \*\*\*?
?
payload:?
\{", request);
        Assert.DoesNotContain("Content-Type", request);
        Assert.Contains("\"token\": \"logged-tok...\"", request);
        Assert.Contains("\"expectedAction\": \"create_booking\"", request);

        var response = Assert.Single(logs.Messages, message => message.StartsWith("200 "));
        Assert.Contains("\"token\": \"logged-tok...\"", response);
        Assert.Contains("\"score\": 0.1", response);

        Assert.Contains("reCAPTCHA create_booking: LowScore, Flag (enforced)", logs.Messages);
        Assert.DoesNotContain(logs.Messages, message => message.Contains("logged-token-value"));
        Assert.DoesNotContain(logs.Messages, message => message.Contains(GoogleStub.ApiKey));
    }

    [Fact]
    public async Task Logs_the_status_and_body_of_an_error_from_google()
    {
        google.Error("token", 429);

        await CreateClient().SendAsync(Search("token"), Cancel);

        var response = Assert.Single(logs.Messages, message => message.StartsWith("429 "));
        Assert.Contains("\"code\": 429", response);
    }

    private static void AssertHold(DraftBooking? draft, TimeSpan expectedHold)
    {
        Assert.NotNull(draft);
        var remaining = draft.HoldExpiresAt - DateTimeOffset.UtcNow;
        Assert.InRange(remaining, expectedHold - TimeSpan.FromMinutes(1), expectedHold);
    }

    private sealed class ApiFactory(LogCollector logs, Dictionary<string, string?> settings) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Not Development, so the developer's user-secrets aren't loaded.
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
            builder.ConfigureServices(services => services.AddSingleton<ILoggerProvider>(logs));
        }
    }
}
