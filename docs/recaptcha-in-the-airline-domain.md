# reCAPTCHA in the Airline Domain

What reCAPTCHA is, how it works, and how to use it on an airline website without blocking real customers.

## Contents

- [Words used](#words-used)
- [1. The problem: bots on airline websites](#1-the-problem-bots-on-airline-websites)
- [2. What reCAPTCHA is](#2-what-recaptcha-is)
- [3. Key types](#3-key-types)
- [4. How a score-based check works](#4-how-a-score-based-check-works)
- [5. Verifying a token on the server](#5-verifying-a-token-on-the-server)
- [6. Reading the score](#6-reading-the-score)
- [7. Which airline actions to protect](#7-which-airline-actions-to-protect)
- [8. Never blocking real customers](#8-never-blocking-real-customers)
- [9. Guests, long journeys and mobile apps](#9-guests-long-journeys-and-mobile-apps)
- [10. Failure modes](#10-failure-modes)
- [11. Pros and cons](#11-pros-and-cons)
- [12. What reCAPTCHA does not replace](#12-what-recaptcha-does-not-replace)
- [13. Rolling it out](#13-rolling-it-out)
- [14. Checklist](#14-checklist)
- [Sources](#sources)

## Words used

| Term | Meaning |
|---|---|
| Bot | A program that uses a website automatically, pretending to be a person. |
| CAPTCHA | "Completely Automated Public Turing test to tell Computers and Humans Apart": a check that people pass easily and programs do not. |
| reCAPTCHA | Google's CAPTCHA service. Today it is part of Google Cloud. |
| Site key | The public key the web page uses to load reCAPTCHA. Safe to expose. |
| Secret key / API key | The private credential the server uses to ask Google about a token. Never sent to the browser. |
| Token | A short-lived string the browser gets from Google and sends to the airline's server with a request. |
| Score | A number from 0.0 (very likely a bot) to 1.0 (very likely a person). |
| Action | A name the page gives each protected click, such as `login` or `create_booking`. |
| Assessment | Google's answer about one token: valid or not, action, hostname, score. |
| PNR | Passenger Name Record: a booking, found by a short booking reference. |
| Seat hold | Seats taken out of sale while a booking waits for payment. |
| Step-up | An extra check asked only of suspicious users, such as a one-time code. |
| WAF | Web Application Firewall: filters traffic before it reaches the application. |

## 1. The problem: bots on airline websites

An airline website is public, and most of its pages can be called by a program as easily as by a person. A bot can send thousands of requests a minute, and each request looks valid to the server.

| Airline action | What bots do | Harm |
|---|---|---|
| Login | Try leaked e-mail and password pairs from other sites (credential stuffing). | Accounts taken over, loyalty points stolen. |
| Sign-up | Create fake accounts in bulk. | Abuse of welcome offers, junk data. |
| Flight search | Scrape fares nonstop. | Load on the reservation system, which may charge per call; pricing copied. |
| Create booking | Start bookings that are never paid. | Seats held, real customers see "sold out" (denial of inventory). |
| Retrieve booking (reference + last name) | Guess booking references. | Passenger names, contacts and passport details exposed. |
| Send one-time code | Trigger SMS to premium-rate numbers (SMS pumping). | SMS bills paid by the airline. |
| Payment | Test stolen card numbers with small payments (card testing). | Chargebacks and fraud fees. |
| Loyalty redemption | Spend points from hijacked accounts. | Lost points, angry members. |

The server cannot tell a person from a script by looking at the request alone. It needs an outside signal. reCAPTCHA is one.

## 2. What reCAPTCHA is

reCAPTCHA is a Google service that judges whether an interaction on a web page comes from a person or a bot. It runs a script in the browser, collects signals about the interaction, and gives the page a token. The airline's server then asks Google what the token means.

Two ideas matter:

- **It judges the browser session, not the person.** It needs no account and no login, so it works for guest bookings.
- **The decision belongs to the airline's server.** A check that runs only in the browser can be skipped by a bot. The server must verify the token before it does the protected work.

## 3. Key types

Google offers several key types. Each key has exactly one type.

| Key type | Older name | What the user sees | Result |
|---|---|---|---|
| Score | v3 | Nothing | A score from 0.0 to 1.0 |
| Checkbox | v2 Checkbox | "I'm not a robot" box, sometimes an image puzzle | Pass or fail |
| Invisible | v2 Invisible | Usually nothing; a puzzle for suspicious users | Pass or fail |
| Policy-based challenge | (none) | Nothing, unless the score falls below a threshold set in Google Cloud; then a puzzle | Score plus challenge result |
| Mobile (Android, iOS) | (none) | Nothing; runs in a native app through Google's SDK | A score |

For an airline, **score keys suit most journeys**. Puzzles in the middle of a long booking lose sales, and image puzzles are hard for some users. A checkbox or policy-based challenge is useful only as a rare step-up. Because each key has one type, a checkbox fallback needs its own key.

All keys now live in Google Cloud projects. New "classic" keys can no longer be created; existing ones were migrated.

## 4. How a score-based check works

```mermaid
sequenceDiagram
    actor C as Customer
    participant P as Airline web page
    participant G as Google reCAPTCHA
    participant S as Airline server

    P->>G: load reCAPTCHA script with the site key
    Note over P,G: the script observes the interaction in the background
    C->>P: clicks "Continue to payment"
    P->>G: execute, action "create_booking"
    G-->>P: token (valid 2 minutes, usable once)
    P->>S: create booking request + token
    S->>G: verify token (secret or API key)
    G-->>S: valid, action, hostname, score
    S->>S: apply the policy for "create_booking"
    S-->>P: booking created (or a softer path)
```

Rules from Google's docs:

- **Get the token when the user acts**, not when the page loads. Tokens expire after **2 minutes**.
- **Each token can be verified only once.** A second check returns an error, which stops replay.
- **Check the action.** The action in Google's answer must match the action the server expects. A mismatch means someone reused a token from another action.
- **Action names** may use only letters, digits, slashes and underscores, and must not contain user-specific data.

## 5. Verifying a token on the server

There are two ways to ask Google about a token.

| | `siteverify` (legacy) | CreateAssessment |
|---|---|---|
| Call | `POST https://www.google.com/recaptcha/api/siteverify` with `secret` and `response` (form data) | `POST https://recaptchaenterprise.googleapis.com/v1/projects/{project}/assessments` with a JSON `event` (token, site key, expected action, optional IP and user agent) |
| Credential | Secret key | API key or a Google Cloud service identity |
| Answer | `success`, `score`, `action`, `hostname`, `challenge_ts`, `error-codes` | `tokenProperties` (valid, invalid reason, action, hostname, time), `riskAnalysis` (score, reasons, challenge result) |
| Script in the web page | `api.js`, `grecaptcha.execute(...)` | `enterprise.js`, `grecaptcha.enterprise.execute(...)` |
| Over the free quota, no billing | **Fails open**: HTTP 200, `success: true`, fixed score 0.9, "Over free quota" | **Fails closed**: HTTP 429 (Resource Exhausted), no assessment |
| Google's guidance | Only for legacy integrations or plugins that cannot use CreateAssessment | For all new and custom integrations |
| Support status | Supported; no deprecation or shutdown announced | Supported |

The fail-open behaviour of `siteverify` matters to an airline. During a fare sale, traffic peaks, the quota runs out, and every bot then scores 0.9. With CreateAssessment the server sees the 429 and can decide what to do.

### Moving from one method to the other

- **Keys:** the same key works with both methods, so no new key is needed.
- **Server:** only the verification call changes.
- **Web pages:** CreateAssessment uses `enterprise.js` and the `grecaptcha.enterprise` functions. Google's docs do not say whether CreateAssessment accepts tokens made by the legacy `api.js`, so plan to change every page that requests a token, released together with the server change.

Because the page change touches every protected journey, choosing CreateAssessment from the start is cheaper than migrating later.

`siteverify` error codes: `missing-input-secret`, `invalid-input-secret`, `missing-input-response`, `invalid-input-response`, `bad-request`, `timeout-or-duplicate` (the token is too old or was already used).

Whatever the method, the server should check, in this order:

1. The token is valid.
2. The action is the one this endpoint expects.
3. The hostname is one of the airline's own sites.
4. The score meets the threshold for this action.

The first three are hard rules: failing them means the request did not come from the airline's page in the normal way. Only the score is a judgement call.

### Pricing and tiers

| Tier | Price | Billing | After 10,000 a month |
|---|---|---|---|
| Essentials | Free up to 10,000 assessments a month per organisation, across all keys and sites | Not needed | Requests are refused (see the table above for how each method shows it) |
| Premium | Free up to 10,000; $8 flat fee for 10,001–100,000; $0.001 per assessment above 100,000 | Needed | Requests continue without interruption and are billed |
| Enterprise | $1 per 1,000 assessments, fixed monthly commitment, 12 months minimum | Sales contract | Not stated in the docs |

- Both methods share the same free allowance. Google publishes no separate price for `siteverify`, so it is not a cheaper option.
- Without billing, scores come in only four levels: **0.1, 0.3, 0.7 and 0.9**. Billing unlocks 11 levels and **reason codes** (`AUTOMATION`, `UNEXPECTED_ENVIRONMENT`, `TOO_MUCH_TRAFFIC`, `UNEXPECTED_USAGE_PATTERNS`, `LOW_CONFIDENCE_SCORE`).
- Policy-based challenge keys need billing.
- The quota resets on the first day of each calendar month.

High-volume actions such as flight search can use up 10,000 assessments quickly, so plan the tier from the expected volume per protected action.

## 6. Reading the score

- **1.0** is very likely a good interaction, **0.0** very likely a bot.
- Google's suggested starting threshold is **0.5**.
- Google advises acting **behind the scenes** rather than blocking: use the score as one input to a decision.
- Scores in test environments can differ from production, because the model learns from real traffic.
- Each action can have its own threshold. A search can tolerate more risk than a booking lookup that exposes passport details.

Real customers can score low: travellers on hotel or airport Wi-Fi, VPN users, privacy browsers, new phones, or browsers that block Google cookies. Travellers often use these networks and devices, so a strict threshold can cost sales.

## 7. Which airline actions to protect

Protect the actions bots target. Leave the rest alone, to save cost and friction.

| Action | Bot threat | Typical low-score response |
|---|---|---|
| `flight_search` | Fare scraping, load on the reservation system | Allow; rate-limit harder or serve cached fares |
| `login` | Credential stuffing | Allow with a one-time code |
| `signup` | Fake accounts | Checkbox step-up, or e-mail verification before use |
| `password_reset` | Account takeover, e-mail flooding | Checkbox step-up |
| `send_otp` | SMS pumping | Checkbox step-up before sending; strict is acceptable here |
| `create_booking` | Seat holding (denial of inventory) | Allow, but shorten the hold or cap holds per session |
| `retrieve_booking` | Guessing booking references | Block or step-up; same "not found" answer for every failure |
| `payment` | Card testing | Allow; pass the score to the payment provider's fraud screening and 3-D Secure |
| `loyalty_redeem` | Spending stolen points | One-time code |

Pages that only show content (fare calendars, destination pages) are better protected by caching and the WAF.

## 8. Never blocking real customers

A booking takes many steps and can take a long time. A wrong block at "Pay" loses the sale. Five rules keep customers moving:

1. **Bands, not yes or no.** For each action: score at or above the threshold, allow; below, apply that action's softer response from section 7. Reject outright only when a hard rule fails (invalid token, wrong action, wrong hostname) or for the few high-risk actions where a step-up exists.
2. **Soft responses first.** A shorter seat hold, a lower rate limit, a one-time code or a flag for review all slow bots down without stopping a real traveller.
3. **A fresh token per click, and per retry.** A retry that reuses a token fails as a duplicate. The page should always fetch a new token before sending a request again.
4. **Generic messages.** The customer never sees "bot detected" or the score. Failures look like a normal "please try again".
5. **Decide what happens when Google is unreachable**, per action (section 10).

## 9. Guests, long journeys and mobile apps

### Guest bookings

reCAPTCHA needs no account, so a guest gets the same token at each click as a member. What changes is the step-up: a guest has no profile phone or e-mail before entering contact details, so the soft responses are limits (holds per session, rate limits) and checkbox challenges rather than one-time codes.

### Long journeys

Each protected click gets its own token, so a customer who spends 15 minutes on passenger details still sends a fresh token at "Continue". Session length and token life are separate: the booking session can last as long as the airline allows, while each token lives 2 minutes.

### Mobile apps

- **Native screens** (for example flight search built in the app) cannot run the web script. Google offers native **Android and iOS SDKs** for score keys, available on all tiers. Without them, the API behind native screens needs another proof that requests come from the real app, plus rate limits.
- **Do not exempt "app" traffic.** If the server skips the check for requests that claim to come from the app, bots claim to be the app.
- **Web pages inside the app (WebViews).** Many airline apps open booking, manage booking and check-in as web pages inside the app. Google's reCAPTCHA docs do not state whether WebViews are supported. Record the channel (web, Android WebView, iOS WebView) with each score, and set thresholds per channel from real data.

## 10. Failure modes

| Failure | What happens | Sensible default |
|---|---|---|
| Google unreachable or slow | No answer within the timeout | Sales actions (search, booking, payment): allow and log, rely on rate limits. Costly abuse (`send_otp`): refuse. |
| Free quota used up (`siteverify`, no billing) | Fails open with score 0.9 | Avoid by using CreateAssessment or a paid tier; alert on volume. |
| Free quota used up (CreateAssessment, no billing) | HTTP 429 | Treat as "Google unreachable". |
| Free quota used up (Premium) | Requests continue and are billed | Alert on volume and cost. |
| Token reused | `timeout-or-duplicate` / invalid | Reject; the page must fetch a new token. |
| Token older than 2 minutes | Same as reused | Fetch tokens at the click, never at page load. |
| Retrying the verify call | The token was already used by the first call | Do not retry verification; time out and apply the failure rule. |
| Wrong action or hostname | A token from another page or site | Always reject. |

## 11. Pros and cons

**Pros**

- No friction for customers with score keys.
- Works without accounts, so guest bookings are covered.
- Google sees traffic across many sites and spots bot patterns one airline cannot.
- The airline keeps control: a score per action, not a yes or no from Google.
- Small to add: one script in the page and one call on the server.
- A free tier for low volumes.

**Cons**

- **False positives:** real travellers on VPNs, shared Wi-Fi or new devices score low.
- **Not bulletproof:** attackers can use real browsers, human solving services or tools that imitate people. reCAPTCHA raises the cost of an attack; it does not end it.
- **Dependency on Google:** an outage or a quota limit forces a choice between failing open and failing closed.
- **Privacy:** reCAPTCHA sets a `_GRECAPTCHA` cookie and sends interaction data to Google. Privacy notices and consent banners should cover it. If the badge is hidden, Google requires the text "This site is protected by reCAPTCHA" in the user flow.
- **Tuning takes data:** thresholds must come from real traffic, per action and per channel.
- **Cost at airline volumes:** protecting high-volume actions such as search needs a paid tier.
- **Latency:** one more network call on each protected request.

## 12. What reCAPTCHA does not replace

reCAPTCHA is one layer. Airline bot defence works in layers:

| Layer | Example | Why reCAPTCHA alone is not enough |
|---|---|---|
| Edge | WAF with bot rules and rate limits | Stops floods and known bad IPs before they reach the application. |
| Business rules | Create the booking only after payment is reserved; limit unpaid holds per session, flight and IP | Removes the reward for seat holding, whatever the score. |
| Identity | One-time codes, lock-out after failed logins | Protects accounts even when a bot passes. |
| Data exposure | Same "not found" for every failed booking lookup; masked summaries | Stops enumeration from leaking data. |
| Payments | Provider fraud screening, 3-D Secure | Purpose-built for card fraud. |
| Monitoring | Alerts on unpaid holds per flight, bookings per IP, one-time code volume | Shows when an attack gets through. |

The strongest fix for seat holding is a business rule, not a CAPTCHA: if a booking holds no seats until money is reserved, holding seats is no longer free.

## 13. Rolling it out

1. **Pick the actions** to protect (section 7) and give each a fixed action name.
2. **Add the token** to each protected click in the web pages.
3. **Verify on the server** with the hard rules and the score.
4. **Run in monitor mode** for a few weeks: record score, action, channel and outcome; block nothing.
5. **Set thresholds** per action and channel from the recorded data.
6. **Switch on enforcement** action by action, soft responses first.
7. **Keep watching** score distributions and complaints; re-tune after app releases and during sales.

## 14. Checklist

- [ ] Token checked on the server for every protected action; no browser-only checks.
- [ ] Action and hostname checked, not only the score.
- [ ] A threshold and a low-score response per action.
- [ ] Token fetched at each click and each retry; never at page load.
- [ ] Verification call not retried; a short timeout.
- [ ] A decided rule per action for Google being unreachable or over quota.
- [ ] Secret or API key kept on the server, never in code or logs.
- [ ] Tokens and keys never logged; score, action, channel and outcome logged.
- [ ] Monitor mode before enforcement.
- [ ] Channel recorded (web, app WebView, native app).
- [ ] Native app traffic not exempted.
- [ ] Privacy notice and consent cover reCAPTCHA; badge text if the badge is hidden.
- [ ] Tier sized for the expected volume; billing enabled if the free allowance is not enough.
- [ ] CreateAssessment and `enterprise.js` for new work, not legacy `siteverify`.
- [ ] Other layers in place: WAF, rate limits, hold limits, one-time codes, monitoring.

## Sources

Google's official documentation, read in December 2026.

| Page | Used for |
|---|---|
| [reCAPTCHA v3](https://developers.google.com/recaptcha/docs/v3) | Score range, 0.5 default threshold, acting behind the scenes, action names, token expiry, test versus production scores. |
| [Verifying the user's response](https://developers.google.com/recaptcha/docs/verify) | `siteverify` request, response fields, error codes, two-minute single-use tokens. |
| [FAQ](https://developers.google.com/recaptcha/docs/faq) | Test keys for v2 only, separate test keys for v3, `_GRECAPTCHA` cookie, badge text rule. |
| [Create an assessment](https://docs.cloud.google.com/recaptcha/docs/create-assessment-website) | CreateAssessment request and response, action check. |
| [Interpret an assessment](https://docs.cloud.google.com/recaptcha/docs/interpret-assessment-website) | Reason codes, score levels with and without billing. |
| [Verify (Google Cloud)](https://docs.cloud.google.com/recaptcha/docs/verify) | `siteverify` as legacy; fail-open over quota. |
| [Migrate keys](https://docs.cloud.google.com/recaptcha/docs/migrate-recaptcha) | Classic keys moved to Google Cloud; no new classic keys; same key and `siteverify` keep working; shared free allowance. |
| [Billing](https://docs.cloud.google.com/recaptcha/docs/billing-information) | Tier prices; 429 on Essentials; Premium continues and bills after 10,000. |
| [Quotas](https://docs.cloud.google.com/recaptcha/quotas) | Behaviour of each method when the quota runs out; monthly reset. |
| [Compare tiers](https://docs.cloud.google.com/recaptcha/docs/compare-tiers) | Tier names and commitments; Android and iOS SDKs on all tiers. |
| [Using features](https://docs.cloud.google.com/recaptcha/docs/using-features) | `enterprise.js` and `grecaptcha.enterprise` for CreateAssessment. |
| [Release notes](https://docs.cloud.google.com/recaptcha/docs/release-notes) | No deprecation of `siteverify` announced (checked up to the 30 October 2026 entry). |
| [Key types](https://docs.cloud.google.com/recaptcha/docs/keys) | One integration type per key; score and checkbox keys. |
| [Policy-based challenge](https://docs.cloud.google.com/recaptcha/docs/instrument-web-pages-policy) | Challenges only below a threshold; needs billing. |

Not stated in Google's docs, so treat as unverified: WebView support, and the full list of signals reCAPTCHA collects. The airline threats in section 1 and the defence layers in section 12 are general industry practice, not taken from Google's docs.
