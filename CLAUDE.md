# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Overview

Proof of concept for server-side reCAPTCHA token verification, built as an ASP.NET Core Web API on .NET 10. The project currently holds only the cleaned-up template scaffold: there are no controllers, services or tests yet.

## Commands

Run from the repository root:

```powershell
dotnet build RecaptchaVerification.Poc.slnx
dotnet run --project RecaptchaVerification.Api
```

- The `http` launch profile serves on `http://localhost:5000` with `ASPNETCORE_ENVIRONMENT=Development`.
- The OpenAPI document is mapped only in Development, at `/openapi/v1.json`.
- `RecaptchaVerification.Api/RecaptchaVerification.Api.http` defines the host address variable for manual requests from Rider or VS.
- There is no test project yet, so `dotnet test` has nothing to run.

## Structure and conventions

- The solution uses the XML `.slnx` format, which needs a .NET SDK of 9.0.200 or later.
- `Program.cs` uses an explicit `Program` class with `Main`, not top-level statements. Keep that style when you add services or middleware.
- The API uses MVC controllers (`AddControllers` / `MapControllers`), not minimal APIs. New endpoints go in `RecaptchaVerification.Api/Controllers/`.
- No authentication or authorization middleware is configured.
- `Nullable` and `ImplicitUsings` are enabled.
