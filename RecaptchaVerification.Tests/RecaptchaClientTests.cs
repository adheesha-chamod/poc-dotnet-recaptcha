using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace RecaptchaVerification.Tests;

public sealed class RecaptchaClientTests : IDisposable
{
    private readonly GoogleStub google = new();

    public void Dispose() => google.Dispose();

    private RecaptchaClient CreateClient(TimeSpan? timeout = null)
    {
        var options = new RecaptchaOptions
        {
            ApiKey = GoogleStub.ApiKey,
            ProjectId = GoogleStub.ProjectId,
            SiteKey = GoogleStub.SiteKey,
            BaseAddress = new Uri(google.Url),
        };
        var httpClient = new HttpClient
        {
            BaseAddress = options.BaseAddress,
            Timeout = timeout ?? TimeSpan.FromSeconds(5),
        };
        return new RecaptchaClient(httpClient, Options.Create(options), NullLogger<RecaptchaClient>.Instance);
    }

    private static RecaptchaRequest Request(string token, string? ja4 = null) =>
        new(token, "create_booking", "203.0.113.7", "test-agent", ja4);

    [Fact]
    public async Task Reads_the_assessment()
    {
        google.Assessment("good", 0.9, "create_booking");

        var assessment = await CreateClient().CreateAssessmentAsync(Request("good"), TestContext.Current.CancellationToken);

        Assert.True(assessment.Valid);
        Assert.Equal("create_booking", assessment.Action);
        Assert.Equal("localhost", assessment.Hostname);
        Assert.Equal(0.9, assessment.Score);
        Assert.Empty(assessment.Reasons);
    }

    [Fact]
    public async Task Reads_an_invalid_token_and_its_reason()
    {
        google.Assessment("expired", null, "", valid: false, invalidReason: "EXPIRED");

        var assessment = await CreateClient().CreateAssessmentAsync(Request("expired"), TestContext.Current.CancellationToken);

        Assert.False(assessment.Valid);
        Assert.Equal("EXPIRED", assessment.InvalidReason);
        Assert.Null(assessment.Score);
    }

    [Fact]
    public async Task Sends_the_event_fields_and_keeps_the_key_out_of_the_url()
    {
        google.Assessment("good", 0.9, "create_booking");

        await CreateClient().CreateAssessmentAsync(Request("good", ja4: "t13d1516h2_abc"), TestContext.Current.CancellationToken);

        var sent = Assert.Single(google.Server.LogEntries).RequestMessage;
        Assert.NotNull(sent);
        Assert.DoesNotContain(GoogleStub.ApiKey, sent.Url);
        using var body = JsonDocument.Parse(sent.Body!);
        var sentEvent = body.RootElement.GetProperty("event");
        Assert.Equal("good", sentEvent.GetProperty("token").GetString());
        Assert.Equal(GoogleStub.SiteKey, sentEvent.GetProperty("siteKey").GetString());
        Assert.Equal("create_booking", sentEvent.GetProperty("expectedAction").GetString());
        Assert.Equal("203.0.113.7", sentEvent.GetProperty("userIpAddress").GetString());
        Assert.Equal("test-agent", sentEvent.GetProperty("userAgent").GetString());
        Assert.Equal("t13d1516h2_abc", sentEvent.GetProperty("ja4").GetString());
    }

    [Fact]
    public async Task Leaves_out_fields_it_does_not_have()
    {
        google.Assessment("good", 0.9, "create_booking");

        await CreateClient().CreateAssessmentAsync(
            new RecaptchaRequest("good", "create_booking", null, null, null), TestContext.Current.CancellationToken);

        var sent = Assert.Single(google.Server.LogEntries).RequestMessage;
        Assert.NotNull(sent);
        using var body = JsonDocument.Parse(sent.Body!);
        var sentEvent = body.RootElement.GetProperty("event");
        Assert.False(sentEvent.TryGetProperty("userIpAddress", out _));
        Assert.False(sentEvent.TryGetProperty("userAgent", out _));
        Assert.False(sentEvent.TryGetProperty("ja4", out _));
    }

    [Theory]
    [InlineData(408)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    public async Task Server_error_timeout_or_quota_status_means_unavailable(int statusCode)
    {
        google.Error("token", statusCode);

        var error = await Assert.ThrowsAsync<RecaptchaUnavailableException>(
            () => CreateClient().CreateAssessmentAsync(Request("token"), TestContext.Current.CancellationToken));

        Assert.Contains(statusCode.ToString(), error.Message);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(403)]
    [InlineData(404)]
    public async Task Other_client_error_status_means_the_request_was_rejected(int statusCode)
    {
        google.Error("token", statusCode);

        var error = await Assert.ThrowsAsync<RecaptchaRequestRejectedException>(
            () => CreateClient().CreateAssessmentAsync(Request("token"), TestContext.Current.CancellationToken));

        Assert.Equal(statusCode, error.StatusCode);
    }

    [Fact]
    public async Task Timeout_means_unavailable()
    {
        google.Assessment("slow", 0.9, "create_booking", delay: TimeSpan.FromSeconds(3));

        await Assert.ThrowsAsync<RecaptchaUnavailableException>(
            () => CreateClient(TimeSpan.FromMilliseconds(200))
                .CreateAssessmentAsync(Request("slow"), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    public async Task Unusable_response_means_unavailable(string body)
    {
        google.RawBody("token", body);

        await Assert.ThrowsAsync<RecaptchaUnavailableException>(
            () => CreateClient().CreateAssessmentAsync(Request("token"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Unreachable_server_means_unavailable()
    {
        var url = google.Url;
        google.Dispose();
        var options = new RecaptchaOptions
        {
            ApiKey = GoogleStub.ApiKey,
            ProjectId = GoogleStub.ProjectId,
            SiteKey = GoogleStub.SiteKey,
        };
        var client = new RecaptchaClient(new HttpClient { BaseAddress = new Uri(url) }, Options.Create(options), NullLogger<RecaptchaClient>.Instance);

        await Assert.ThrowsAsync<RecaptchaUnavailableException>(
            () => client.CreateAssessmentAsync(Request("token"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Caller_cancellation_is_not_reported_as_unavailable()
    {
        google.Assessment("slow", 0.9, "create_booking", delay: TimeSpan.FromSeconds(3));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateClient().CreateAssessmentAsync(Request("slow"), cancellation.Token));
    }
}
