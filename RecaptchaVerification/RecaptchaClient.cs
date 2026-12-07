using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace RecaptchaVerification;

/// <summary>Calls the reCAPTCHA CreateAssessment API.</summary>
/// <remarks>
/// There are no retries: a token can be assessed only once, so a retry would fail as a duplicate.
/// </remarks>
public sealed class RecaptchaClient(HttpClient httpClient, IOptions<RecaptchaOptions> options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <exception cref="RecaptchaUnavailableException">Google could not be reached or did not return a usable answer.</exception>
    /// <exception cref="RecaptchaRequestRejectedException">Google refused the request itself, for example a malformed token.</exception>
    public async Task<RecaptchaAssessment> CreateAssessmentAsync(RecaptchaRequest request, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var body = new CreateAssessmentBody(new AssessmentEvent(
            request.Token,
            settings.SiteKey,
            request.ExpectedAction,
            request.UserIpAddress,
            request.UserAgent,
            request.Ja4));

        using var message = new HttpRequestMessage(
            HttpMethod.Post,
            $"v1/projects/{Uri.EscapeDataString(settings.ProjectId)}/assessments");
        message.Content = JsonContent.Create(body, options: JsonOptions);

        // The header keeps the key out of URLs, which proxies and HTTP client logs record.
        message.Headers.Add("x-goog-api-key", settings.ApiKey);

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(message, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new RecaptchaUnavailableException("The request to reCAPTCHA failed.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new RecaptchaUnavailableException("The request to reCAPTCHA timed out.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;

                // Only these mean Google is down or overloaded. Any other 4xx is about our request:
                // a token the client crafted, or a configuration error.
                if (status is >= 500 or 408 or 429)
                {
                    throw new RecaptchaUnavailableException($"reCAPTCHA returned HTTP {status}.");
                }

                throw new RecaptchaRequestRejectedException(status);
            }

            AssessmentResponse? assessment;
            try
            {
                assessment = await response.Content.ReadFromJsonAsync<AssessmentResponse>(JsonOptions, cancellationToken);
            }
            catch (JsonException ex)
            {
                throw new RecaptchaUnavailableException("reCAPTCHA returned a response that is not valid JSON.", ex);
            }

            if (assessment?.TokenProperties is not { } token)
            {
                throw new RecaptchaUnavailableException("reCAPTCHA returned a response without token properties.");
            }

            return new RecaptchaAssessment(
                token.Valid,
                token.InvalidReason,
                token.Action,
                token.Hostname,
                assessment.RiskAnalysis?.Score,
                assessment.RiskAnalysis?.Reasons ?? []);
        }
    }

    private sealed record CreateAssessmentBody(AssessmentEvent Event);

    private sealed record AssessmentEvent(
        string Token,
        string SiteKey,
        string ExpectedAction,
        string? UserIpAddress,
        string? UserAgent,
        string? Ja4);

    private sealed record AssessmentResponse(TokenProperties? TokenProperties, RiskAnalysis? RiskAnalysis);

    private sealed record TokenProperties(bool Valid, string? InvalidReason, string? Hostname, string? Action);

    private sealed record RiskAnalysis(double? Score, List<string>? Reasons);
}

public sealed record RecaptchaRequest(
    string Token,
    string ExpectedAction,
    string? UserIpAddress,
    string? UserAgent,
    string? Ja4);

public sealed record RecaptchaAssessment(
    bool Valid,
    string? InvalidReason,
    string? Action,
    string? Hostname,
    double? Score,
    IReadOnlyList<string> Reasons);

public sealed class RecaptchaUnavailableException : Exception
{
    public RecaptchaUnavailableException(string message)
        : base(message)
    {
    }

    public RecaptchaUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Google answered with a client error (HTTP 4xx other than 408 and 429). The client can cause this
/// with a crafted token, so it must not be treated as an outage.
/// </summary>
public sealed class RecaptchaRequestRejectedException(int statusCode)
    : Exception($"reCAPTCHA rejected the request with HTTP {statusCode}.")
{
    public int StatusCode { get; } = statusCode;
}
