# reCAPTCHA Verification PoC

A proof of concept for checking reCAPTCHA tokens on the server in an ASP.NET Core Web API, using airline-style endpoints: flight search, draft booking and booking lookup.

More reading:
- [reCAPTCHA in the airline domain](docs/recaptcha-in-the-airline-domain.md): the background and theory.
- [Google Cloud setup](docs/google-cloud-setup.md): how to get the keys you need to run it.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download).
- To run the app against Google: a Google Cloud project with a reCAPTCHA key and an API key. [Google Cloud setup](docs/google-cloud-setup.md) walks through it. The free tier is enough.

You don't need a Google account to build the project or run the tests.

## Get the code and build

```powershell
git clone https://github.com/adheesha-chamod/poc-dotnet-recaptcha.git
```

```powershell
cd poc-dotnet-recaptcha
```

```powershell
dotnet build RecaptchaVerification.Poc.slnx
```

## Run the tests

```powershell
dotnet test RecaptchaVerification.Poc.slnx
```

The tests use a stand-in for Google, so they need no keys and no internet access to Google.

## Run the app locally

### 1. Store your settings

Settings are kept in .NET user-secrets, outside the repository. Never put them in `appsettings*.json`. Run these from the repository root with your own values from [Google Cloud setup](docs/google-cloud-setup.md):

```powershell
dotnet user-secrets set "Recaptcha:ApiKey" "<API key>" --project RecaptchaVerification.Api
```

```powershell
dotnet user-secrets set "Recaptcha:ProjectId" "<project ID>" --project RecaptchaVerification.Api
```

```powershell
dotnet user-secrets set "Recaptcha:SiteKey" "<key ID>" --project RecaptchaVerification.Api
```

To check what is stored, without showing the values:

```powershell
(dotnet user-secrets list --project RecaptchaVerification.Api) -replace '=.*', '= ***'
```

The app won't start if any of the three is missing.

### 2. Start the API

```powershell
dotnet run --project RecaptchaVerification.Api
```

The API runs on `http://localhost:5000`. Stop it with `Ctrl+C`.

### 3. Try it in the browser

Only Google's script, running in a browser, can create a real reCAPTCHA token. That's why the API serves a small test page when it runs locally. You don't need a separate frontend. Calling the API directly, with curl or Postman for example, only tests requests without a token, unless you copy a token from the browser. [curl requests](docs/curl-requests.txt) lists ready-made requests and explains how to get a token from the browser console.

Open `http://localhost:5000/`. The test page has a button for each action:

- **Search flights**
- **Create draft booking**
- **Look up booking**

Each button gets a reCAPTCHA token from Google, calls the API, and shows the response. The API's console shows the score and decision for each request.

Tick **Send without a token** to see what happens when the reCAPTCHA script is blocked or fails.

### What to expect

The result depends on which key `Recaptcha:SiteKey` points to. To switch keys, set it again and restart the API.

| Key | Search flights | Create draft booking | Look up booking |
|---|---|---|---|
| Testing key with score 0.9 | Succeeds | Succeeds, with a 20-minute seat hold | Succeeds |
| Testing key with score 0.1 | Succeeds | Succeeds, with a 5-minute seat hold | Refused (403) |
| No token | Succeeds | Succeeds, with a 5-minute seat hold | Refused (403) |

A real key returns real scores. A new key may return 0.9 for everything for its first days.

## Troubleshooting

- **The app stops at startup with an options validation error.** A setting is missing. Check the stored settings with the `user-secrets list` command above.
- **The page says reCAPTCHA is not available.** A browser extension or network filter may be blocking `www.google.com`. Requests then go without a token.
- **Look up booking is refused with 403 even with the 0.9 testing key.** Check that the reCAPTCHA key lists the `localhost` domain.
- **The API log says "reCAPTCHA rejected the assessment request" with HTTP 400 or 403 for every request.** Google refused the API's call. Check that the API key is right and allowed to call the reCAPTCHA Enterprise API, and that `Recaptcha:ProjectId` is the project that owns the key. Until that's fixed, every request is treated as if it had no token: search and booking still succeed, and lookups are refused.
