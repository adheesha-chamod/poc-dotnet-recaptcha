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
- [13. Where verification lives](#13-where-verification-lives)
- [14. Page security: CSP and payment pages](#14-page-security-csp-and-payment-pages)
- [15. Testing and environments](#15-testing-and-environments)
- [16. Rolling it out](#16-rolling-it-out)
- [17. Checklist](#17-checklist)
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

    autonumber
    P->>G: load reCAPTCHA script with the site key
    Note over P,G: the script observes the interaction in the background
    C->>P: clicks "Continue to payment"
    P->>G: execute, action "create_booking"
    alt token received
        G-->>P: token (valid 2 minutes, usable once)
        P->>S: create booking request + token
        S->>G: verify token (secret or API key)
        alt Google answers
            G-->>S: valid, action, hostname, score
            alt token invalid, made for another action, or from another site
                S-->>P: request refused, no reason given
            else score below the action's threshold
                S->>S: apply the low-score response for "create_booking"
                S-->>P: booking created on a softer path, or refused
            else score at or above the threshold
                S-->>P: booking created
            end
        else Google slow, failing or over quota
            S->>S: apply the action's fail-open or fail-closed rule
            S-->>P: booking created, or "please try again"
        end
    else script blocked, failed to load or timed out
        P->>S: create booking request without a token
        S->>S: treat the missing token as the lowest score
        S-->>P: booking created on a softer path, or refused
    end
```

Steps 1–7 and 11 are the normal path. The other branches show what happens when a check fails:

- **The token is not genuine (step 8).** The server refuses the request, whatever the score, and doesn't say why.
- **The score is low (steps 9–10).** The server applies the action's low-score response: allow, a softer path, or refuse.
- **Google is unreachable (steps 12–13).** The action's rule decides whether the request goes through.
- **The page has no token (steps 14–16).** The request still reaches the server, which treats it as the lowest score instead of failing it.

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

### What to send with the token

For CreateAssessment, Google recommends sending more than the token and site key: "To improve detection, we recommend that you pass the following additional values": `userAgent`, `userIpAddress`, `ja4` and `ja3`.

- **The customer's IP, not the server's.** The airline's server calls Google, so its own address means nothing. Google says that behind a proxy "the IP address is available in the `X-Forwarded-For` request header".
- **Trust forwarded headers only from your own proxies.** Anyone can send an `X-Forwarded-For` header. Web frameworks such as ASP.NET Core read it only from listed proxy addresses or networks; Microsoft warns that otherwise "IP spoofing attacks are possible".
- **CDN headers.** A CDN can pass the viewer's address and TLS fingerprints to the server. Amazon CloudFront, for example, can add `CloudFront-Viewer-Address` (IP and port), `CloudFront-Viewer-JA3-Fingerprint` and `CloudFront-Viewer-JA4-Fingerprint`, but only when an origin request policy asks for them, and the fingerprints only for HTTPS.
- **User agent:** the browser's `User-Agent` header, passed through unchanged.

Google's docs do not say how much accuracy is lost when these values are missing.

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

A booking takes many steps and can take a long time. A wrong block at "Pay" loses the sale. Six rules keep customers moving:

1. **Bands, not yes or no.** For each action: score at or above the threshold, allow; below, apply that action's softer response from section 7. Reject outright only when a hard rule fails (a token Google calls invalid, wrong action, wrong hostname) or for the few high-risk actions where a step-up exists.
2. **Soft responses first.** A shorter seat hold, a lower rate limit, a one-time code or a flag for review all slow bots down without stopping a real traveller.
3. **A fresh token per click, and per retry.** A retry that reuses a token fails as a duplicate. The page should always fetch a new token before sending a request again.
4. **Generic messages.** The customer never sees "bot detected" or the score. Failures look like a normal "please try again".
5. **Decide what happens when Google is unreachable**, per action (section 10).
6. **Do not let a blocked script freeze the page.** Ad blockers, company firewalls or blocked Google domains can stop the script from loading, and the button then waits forever. Give the token call a short time limit in the page; if no token comes, send the request without one. The server treats a missing token like the lowest score and applies that action's low-score response. That keeps real customers moving, and a bot gains nothing by leaving the token out. Google's docs do not cover script failures; this rule is common practice, not Google guidance.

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
| Script blocked or slow in the browser | No token reaches the server | Treat as the lowest score; apply the action's low-score response (section 8, rule 6). |
| `www.google.com` not reachable for some customers | The script never loads | Google allows `www.recaptcha.net` instead, for example `https://www.recaptcha.net/recaptcha/enterprise.js?render=<SITE_KEY>`; change every other `www.google.com/recaptcha/` address the same way. |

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

## 13. Where verification lives

In a platform with an API gateway and several services, decide once where tokens are checked. Two common designs:

| Design | How it works | Watch out for |
|---|---|---|
| At the edge (gateway or backend-for-frontend) | Checks the token once and passes the result to the service in an internal header. | The edge must remove any copy of that header arriving from outside, or a bot can send its own "score". The edge must also know each route's action name. |
| In each protected service, through one shared library | Each service checks tokens for its own actions with the same code and settings. | Only one service may verify a given token: a second check fails as a duplicate. |

Either way:

- **One token, one check.** A token verified in one place cannot be verified again elsewhere.
- **One copy of the rules.** Thresholds and responses per action live in one place, not in each team's code.
- **Only check protected actions.** Each verification counts against the quota.

This is a design choice, not Google guidance.

## 14. Page security: CSP and payment pages

### Content Security Policy

Sites with a strict Content Security Policy (CSP) must allow reCAPTCHA, or the browser blocks it. Google recommends the nonce-based CSP3 approach: put the page's nonce on the `enterprise.js` script tag, "and we'll handle the rest"; it also works with `'strict-dynamic'`. Where a nonce is not possible, Google lists these sources:

| Directive | Sources |
|---|---|
| `script-src` | `https://www.google.com/recaptcha/`, `https://www.gstatic.com/recaptcha/` |
| `frame-src` | `https://www.google.com/recaptcha/`, `https://recaptcha.google.com/recaptcha/` |
| `connect-src` | `https://www.google.com/recaptcha/` |

A site that uses `www.recaptcha.net` (section 10) needs that domain in the same directives. Google's FAQ only says to change every `www.google.com/recaptcha/` address, so this is an inference.

### Payment pages and PCI DSS

Airlines usually let the payment provider collect card details, in an iframe or on the provider's page, to keep the simplest PCI DSS questionnaire (SAQ A). What the PCI Security Standards Council says:

- **Inside the card iframe:** everything in the same iframe as the card fields is part of the payment page and must come only from the PCI DSS validated provider (FAQ 1438). The airline's reCAPTCHA script does not belong there.
- **On the airline's page around the iframe:** elements unrelated to capturing card data are not part of the payment page (FAQ 1438). But SAQ A now asks the merchant to confirm that its site "is not susceptible to attacks from scripts" that could affect its e-commerce systems, for example with techniques such as PCI DSS requirements 6.4.3 and 11.6.1, or a confirmation from the provider (FAQ 1588).
- **Third-party scripts** are not service providers for SAQ A only if they are "not related to payment processing" and "cannot impact the security of cardholder data" (FAQ 1588).

The PCI Council's FAQs do not mention CAPTCHA scripts. A practical approach is to run the reCAPTCHA check on the step before the card fields load, keep reCAPTCHA out of the card iframe, and list the reCAPTCHA script in the payment page's script inventory. Confirm the approach with the airline's PCI assessor.

Google's docs say reCAPTCHA can be installed on a payment page to help against automated attacks, but they say nothing about PCI DSS.

## 15. Testing and environments

Score keys have no shared test key that always passes. Google's guidance and tools:

- **Separate keys per environment.** "Create a separate key for testing environments", and "use separate keys for development and production, and … only allow localhost on your development site key".
- **Testing keys with a fixed score.** A key created with a testing score returns that score for every assessment: "all assessments for this key will return this score". With the command-line tool this is `gcloud recaptcha keys create … --integration-type=score --testing-score=0.9`. Testing keys cannot later be turned into normal keys or changed; they can only be deleted.
- **Two testing keys** (for example 0.9 and 0.1) let automated tests and QA cover both the normal and the low-score paths without depending on real traffic.
- **Server tests without Google:** replace Google's endpoint with a fake HTTP server in automated tests to cover timeouts, errors and quota responses, which testing keys cannot produce.
- **New real keys** may return 0.9 with reason `LOW_CONFIDENCE` at first; Google suggests waiting at least 48 hours before acting on their scores.
- **No bypass switch.** A header or setting that skips the check is a back door if it ever reaches production. Testing keys make one unnecessary.

## 16. Rolling it out

1. **Pick the actions** to protect (section 7) and give each a fixed action name.
2. **Add the token** to each protected click in the web pages.
3. **Verify on the server** with the hard rules and the score.
4. **Run in monitor mode** for a few weeks: record score, action, channel and outcome; block nothing.
5. **Set thresholds** per action and channel from the recorded data.
6. **Switch on enforcement** action by action, soft responses first.
7. **Keep watching** score distributions and complaints; re-tune after app releases and during sales.

## 17. Checklist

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
- [ ] Customer IP and user agent sent with each assessment; forwarded headers trusted only from known proxies.
- [ ] A time limit on the token call in the page; a missing token treated as the lowest score.
- [ ] CSP allows reCAPTCHA (nonce, or Google's source list).
- [ ] reCAPTCHA kept out of the card iframe; script listed in the payment page inventory; approach confirmed with the PCI assessor.
- [ ] Each token verified in one place only; one copy of the rules per action.
- [ ] Separate keys per environment; testing keys with fixed scores for QA; no bypass switch.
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
| [FAQ (Google Cloud)](https://docs.cloud.google.com/recaptcha/docs/faq) | CSP guidance, `www.recaptcha.net`, payment pages, testing keys cannot be changed. |
| [gcloud recaptcha keys create](https://docs.cloud.google.com/sdk/gcloud/reference/recaptcha/keys/create) | `--testing-score`. |

Other official sources:

| Page | Used for |
|---|---|
| [ASP.NET Core: proxies and load balancers](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer) | Reading `X-Forwarded-For` only from known proxies; spoofing warning. |
| [Amazon CloudFront: headers added by CloudFront](https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/adding-cloudfront-headers.html) | Viewer address and JA3/JA4 headers. |
| [PCI SSC FAQ 1438](https://www.pcisecuritystandards.org/faqs/1438) | What counts as the payment page with an iframe. |
| [PCI SSC FAQ 1588](https://www.pcisecuritystandards.org/faqs/1588) | SAQ A script criterion; third-party scripts. |

Not stated in Google's docs, so treat as unverified: WebView support, the full list of signals reCAPTCHA collects, how to handle a script that fails to load, and anything about PCI DSS. The airline threats in section 1, the defence layers in section 12 and the designs in section 13 are general industry practice, not taken from Google's docs.
