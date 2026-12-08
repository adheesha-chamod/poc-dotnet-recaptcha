# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Overview

Proof of concept for server-side reCAPTCHA verification in an ASP.NET Core Web API on .NET 10, in the airline domain. The backend checks each protected request's token with Google's CreateAssessment API (reCAPTCHA Enterprise, now Google Cloud Fraud Defense) and applies a per-action policy. It is built so that customers are never blocked mid-booking by a slow or missing check.

Background docs:
- `docs/recaptcha-in-the-airline-domain.md`: the theory.
- `docs/google-cloud-setup.md`: how to create the Google Cloud project, keys and API key.

## Commands

Run from the repository root:

```powershell
dotnet build RecaptchaVerification.Poc.slnx
dotnet test RecaptchaVerification.Poc.slnx
dotnet run --project RecaptchaVerification.Api
```

- The `http` launch profile serves on `http://localhost:5000` with `ASPNETCORE_ENVIRONMENT=Development`.
- In Development only, `/` serves the test page in `wwwroot` and `/openapi/v1.json` serves the OpenAPI document.
- The tests need no Google account. WireMock stands in for Google, and `WebApplicationFactory` runs the API in the `Testing` environment, so user-secrets aren't loaded.

## Configuration

Everything is in the `Recaptcha` section, bound to `RecaptchaOptions` and validated at startup, so a bad setting stops the app.

- `ApiKey`, `ProjectId` and `SiteKey` are empty in `appsettings.json`. Locally they come from user-secrets (`UserSecretsId` is in the API csproj). Never commit their values, not even the public IDs, because the repo is public.
- `Mode` is `Monitor` (log only) by default and `Enforce` in `appsettings.Development.json`.
- `Actions` maps each action name to `Threshold`, `LowScore` (`Allow`, `Flag` or `Block`) and `FailOpen`. Every `[RequireRecaptcha("...")]` action needs an entry.
- `AllowedHostnames` must not be empty. It is `localhost` in Development.
- `ForwardedHeaders:KnownProxies` and `ForwardedHeaders:KnownIPNetworks` list the proxies whose `X-Forwarded-For` header is trusted for the client IP.

## Structure

- `RecaptchaVerification/` is the reusable library:
    - `AddRecaptcha()` registers everything.
    - `RecaptchaClient` is a typed HttpClient. It sends the API key in the `x-goog-api-key` header and never retries, because tokens are single-use.
    - `RecaptchaPolicy` holds the decision rules.
    - `[RequireRecaptcha("action")]` is an MVC action filter. It reads the `X-Recaptcha-Token` header and returns ProblemDetails with 403 or 503. It stores a `RecaptchaResult`, which endpoints read with `HttpContext.GetRecaptchaResult()`.
- `RecaptchaVerification.Api/` holds stubbed airline endpoints, the test page and `Program.cs`. The endpoints:
    - `GET /v1/offers` uses the `flight_search` action.
    - `POST /v1/draft-bookings` uses the `create_booking` action. A flagged request gets a shorter seat hold.
    - `POST /v1/booking-lookups` uses the `retrieve_booking` action and fails closed.
- `RecaptchaVerification.Tests/` contains the tests. The policy, client and options tests are unit tests. `EndpointTests` runs the API in memory.

## Rules the code relies on

- An invalid token, a token made for a different action, or a token from a hostname that isn't allowed is always rejected in `Enforce` mode, whatever the action's policy.
- A missing token counts as the lowest score. So does a token the client controls that can't be assessed: one over 8,192 characters, or one Google answers with HTTP 4xx other than 408 or 429. Only timeouts, 5xx, 408 and 429 count as "Google unavailable" and take the action's `FailOpen` path. That way a crafted token never gets better treatment than no token.
- In `Monitor` mode nothing is blocked or flagged.
- Responses never include the token, the API key, or the reason a request was rejected. Logs never include the API key.
- PoC-only exception: `RecaptchaClient` logs every request to Google and its response, including the customer's IP address and user agent. It cuts the token to its first 10 characters and masks the API key. Those log calls are marked for removal before production.
- Keep the client name out of code, comments and docs. Use the airline domain in generic terms.

## Conventions

- The solution uses the XML `.slnx` format, which needs a .NET SDK of 9.0.200 or later. Edit `.slnx` by hand, because `dotnet sln` reformats it.
- `Program.cs` uses an explicit `Program` class with `Main`, not top-level statements.
- The API uses MVC controllers, not minimal APIs.
- `.editorconfig` sets 4-space indentation in every file type, UTF-8 without BOM, and a final newline. The `dotnet` CLI ignores it, so check the diff after commands such as `dotnet user-secrets init`.
- `Nullable` and `ImplicitUsings` are enabled.
- The tests use xUnit v3 on Microsoft.Testing.Platform. `global.json` makes `dotnet test` use that runner, which the .NET 10 SDK needs for xUnit v3 4.x.
