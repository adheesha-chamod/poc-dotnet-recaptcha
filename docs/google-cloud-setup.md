# Google Cloud setup for the reCAPTCHA PoC

How to create the Google Cloud project, API, reCAPTCHA keys and API key that this PoC needs. The steps use menu navigation, not direct links, because console URLs change.

reCAPTCHA is now part of **Google Cloud Fraud Defense**. The console shows it under that name. The API behind it is still the **reCAPTCHA Enterprise API**.

## What you end up with

| Item | Used by | Secret? |
|---|---|---|
| Project ID | Backend, in the CreateAssessment URL | No |
| Real score key | Frontend (`enterprise.js`) and backend | No, the key ID is public |
| Testing key, fixed score 0.9 | Local and QA testing | No |
| Testing key, fixed score 0.1 | Local and QA testing | No |
| API key | Backend only | **Yes** |

## Before you start

- A Google account that can create projects in Google Cloud.
- No billing account is needed. The free tier covers 10,000 assessments a month. The console shows **Upgrade** and billing banners. Skip them for the PoC.

## 1. Create a project

Use a dedicated project, not an existing one. That keeps the keys, quota and access separate.

1. In the top bar, open the **project picker** (it shows the current project's name).
2. Click **New project**.
3. Set **Project name** to `recaptcha-poc` and click **Create**.
4. Open the project picker again and select the new project.
5. Note the **project ID**. Google adds a number to the name, for example `recaptcha-poc-123456`. The backend needs the ID, not the name.

Check that the top bar shows the new project before each of the next steps.

## 2. Enable the reCAPTCHA Enterprise API

1. ☰ → **APIs & Services** → **Library**.
2. Search for `reCAPTCHA Enterprise`.
3. Open **reCAPTCHA Enterprise API** (service `recaptchaenterprise.googleapis.com`).
4. Click **Enable**. The page then shows **Status: Enabled**.

The listing shows an old "last product update" date. That date is listing metadata. This is the correct, current API.

## 3. Open Fraud Defense

Either:

- type `reCAPTCHA` in the top search box and pick **Fraud Defense**, or
- ☰ → **Security** → **Detections and Controls** → **Fraud Defense**.

Skip **Set up reCAPTCHA protection**, **Get started**, **Upgrade** and the billing link. Open the **Keys** tab.

## 4. Create the reCAPTCHA keys

Create three score-based web keys:

| Display name | Testing key | Score |
|---|---|---|
| `poc-web-real` | No | real scores |
| `poc-web-test-high` | Yes | 0.9 |
| `poc-web-test-low` | Yes | 0.1 |

For each key:

1. On the **Keys** tab, click **+ Create key**.
2. **Required settings**:
    - **Display name**: from the table.
    - **Application type**: **Web**.
    - **Domain list**: add `localhost`. Leave **Disable domain verification** off.
    - Leave **Allow this key to work with Accelerated Mobile Pages (AMP)** off.
3. For `poc-web-real`, skip **Next step (optional)**.
4. For a testing key, click **Next step (optional)**. Under **Additional settings**:
    - **Will you use challenges?**: off. The key stays score-based.
    - **Are you creating this key for testing purposes only?**: on.
    - **Set score**: move the slider to the score in the table.
    - **Will you deploy this key in a Web Application Firewall (WAF)?**: off.
5. Check the **Summary** on the right. It should show **Type: WEB**, **Domains: localhost**, **Challenge: No**, **WAF: No**, and **Test key** Yes or No as in the table.
6. Click **Create key**.
7. The **Key details** page opens. Copy the **ID** with the copy icon next to it. Copy rather than reading it from the screen, because `O`/`0` and `l`/`I` look alike.

Settings marked with a lock icon in the **Summary** can't be changed after creation. A testing key always returns its fixed score and can't be turned into a production key. To change one, delete it and create a new key.

On the **Key details** page:

- The **Integration** tab is a walkthrough with sample code. You don't need to finish it. The PoC already does what it describes.
- Ignore **Integrating with a third party?** and **Use legacy key**. They give the legacy secret key, which this PoC does not use.

When you're done, the **Keys** tab shows all three keys:

- The testing keys have a **Test** badge and the status **Testing key**.
- `poc-web-real` shows **Incomplete** until it receives its first assessments.

A new real key can return low-confidence scores for its first days. Use the testing keys when you need fixed results.

## 5. Create the API key

The backend uses this key to call CreateAssessment.

1. ☰ → **APIs & Services** → **Credentials**.
2. Click **+ Create credentials** → **API key**.
3. In the **Create API key** panel:
    - **Name**: `poc-recaptcha-backend`.
    - **Select API restrictions**: tick only **reCAPTCHA Enterprise API**, then **OK**. **Selected APIs** then lists it.
    - **Application restrictions**: **None** for local development.
4. Click **Create**.
5. Copy the key value straight into a password manager.

You can ignore:

- the **Service account required** note, which applies only to the Agent Platform and Gemini APIs
- the **OAuth consent screen** banner, because the PoC uses no OAuth client

The **API Keys** list then shows `poc-recaptcha-backend` with the restriction **reCAPTCHA Enterprise API**. Use **Show key** there if you need the value again.

## 6. Store the values locally

The API key must never be in source code, `appsettings*.json`, git, chat or screenshots. For local runs it goes in .NET user-secrets, which are stored outside the repository, under `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json`. `RecaptchaVerification.Api.csproj` already has a `UserSecretsId`.

The project ID and key IDs are not secret. Keep them in user-secrets too, so a public copy of this repository holds no values tied to one Google Cloud project.

Run these from the repository root:

```powershell
dotnet user-secrets set "Recaptcha:ApiKey" "<API key>" --project RecaptchaVerification.Api
```

```powershell
dotnet user-secrets set "Recaptcha:ProjectId" "<project ID>" --project RecaptchaVerification.Api
```

```powershell
dotnet user-secrets set "Recaptcha:SiteKey" "<key ID>" --project RecaptchaVerification.Api
```

For `Recaptcha:SiteKey`, use the ID of the key you want to test with: the real key, or one of the testing keys for a fixed score. Run the command again to switch.

Check what is stored without showing the values:

```powershell
(dotnet user-secrets list --project RecaptchaVerification.Api) -replace '=.*', '= ***'
```

A key typed on the command line also lands in the PowerShell history file. `(Get-PSReadLineOption).HistorySavePath` shows where that file is. Delete the lines that contain the key.

## Before production

These are not needed for the PoC:

- Add the real site domains to the real key, and use separate keys per environment.
- Restrict the API key under **Application restrictions** → **IP addresses** to the backend's outbound IPs, and keep it in the platform's secret store.
- Rotate the API key if it is ever exposed: create a new one, deploy it, then delete the old one.
- Add a billing account if traffic will go above the free 10,000 assessments a month. Without billing, CreateAssessment returns errors once the quota is used up.
