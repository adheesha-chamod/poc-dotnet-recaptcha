# Proof of concept report: reCAPTCHA verification for the airline website

| | |
|---|---|
| **Date** | 7 December 2026 |
| **Status** | Complete. All success criteria met. |
| **Recommendation** | Adopt, with a monitor-only rollout first |
| **Code** | [poc-dotnet-recaptcha](https://github.com/adheesha-chamod/poc-dotnet-recaptcha) |

## Executive summary

We tested whether Google reCAPTCHA, checked on our own API, can stop bots on the airline website without blocking or interrupting real customers. It can.

The PoC checks every protected request with Google and decides for each action what to do with a suspicious request. Customers keep moving even when the check itself fails.

It was tested against Google's live service with three different keys, and 62 automated tests cover the rules and failure cases. We recommend adopting it. Start in monitor-only mode, then turn on blocking one action at a time once real data shows where the limits should be.

## 1. Objective

Prove that the API can check the reCAPTCHA token sent by the web page with Google, read the risk score, and decide whether to allow the request. The solution must be production-ready but not over-complicated, and it must be provable on a developer's machine.

## 2. Background

Bots are a common problem for airlines:

- **Seat holding.** Bots create bookings that hold seats without paying, so real customers can't buy them.
- **Fare scraping.** Bots run huge numbers of searches, which loads the systems and can cost money per search.
- **Booking lookups.** Bots guess booking references to find bookings and read passengers' personal data.

Why reCAPTCHA:
- It is invisible, so customers never solve a puzzle.
- It needs no account, so it works for guest bookings.
- It gives each request a risk score from 0.0 (likely a bot) to 1.0 (likely a person).

Why check on the server: a bot can skip any check that runs only in the browser, so the API must confirm each token with Google itself.

## 3. Scope

**In scope**

- A reusable verification component for ASP.NET Core APIs.
- Three sample airline actions:
    - flight search
    - creating a draft booking that holds seats
    - booking lookup
- A policy per action for suspicious requests and for Google being unavailable.
- A local test page, automated tests, and setup and run guides.

**Out of scope**

- A real reservation system. The sample endpoints return stub data.
- A puzzle fallback for flagged users.
- Rate limiting.
- Checks inside the native mobile app.
- Production deployment.

**Constraints**

| Constraint | How the PoC meets it |
|---|---|
| Customers must never be blocked or disrupted mid-booking | Search and booking only flag suspicious requests. A missing token or an unreachable Google never stops a booking. |
| Guests book without an account | The check uses no login and no customer data. |
| The mobile app opens the booking pages inside the app | The same pages and checks apply. Support inside the app's browser is still to be tested (section 8). |
| Production-ready, not over-complicated | One small component, settings checked at startup, secrets kept out of code, tests included. |
| Provable locally | Runs on `localhost` with Google's testing keys and a test page. |

## 4. Success criteria

| # | Criterion |
|---|---|
| 1 | The API confirms each token with Google and reads the score. |
| 2 | Suspicious requests are handled per action: flagged on search and booking, refused on booking lookup. |
| 3 | Fake tokens, tokens made for another action, and tokens from another website are refused. |
| 4 | A customer is not blocked when Google's script fails to load or Google is unreachable, except on booking lookup. |
| 5 | Secrets never appear in code, the repository, responses or logs. |
| 6 | It works on a developer machine against Google's live service. |
| 7 | Automated tests cover the rules and the failure cases. |

The results against these criteria are in section 7.

## 5. Solution

### How a protected request works

1. When the customer clicks, the web page asks Google for a one-time token for that action, for example "search flights". The customer doesn't notice anything.
2. The page sends the token to our API with the request.
3. The API asks Google about the token. Google answers four things:
    - whether the token is genuine
    - which action it was made for
    - which website it came from
    - the score
4. The API applies the action's policy, then either does the work or refuses the request.

### The policy for each action

- **A threshold.** Scores below it count as low. The PoC starts at 0.5.
- **What to do with a low score:**
    - **allow:** only log it
    - **flag:** let it through with a softer response, such as a shorter seat hold
    - **block:** refuse the request
- **What to do when Google is slow or unreachable:** let the request through (fail open) or refuse it (fail closed).

| Action | Low score | Google unreachable |
|---|---|---|
| Search flights | Flag: the request goes through | Let through |
| Create draft booking | Flag: the booking is made, with a 5-minute seat hold instead of 20 | Let through |
| Look up a booking | Block | Refuse, and ask the customer to try again |

### Rules for every action

- A fake token, a token made for a different action, or a token from another website is always refused, whatever the score.
- A request with no token counts as the lowest score instead of being rejected outright. A browser extension that blocks Google's script therefore can't stop a booking.
- A token that Google refuses to assess, or one that is far too long, also counts as the lowest score. Only a real outage, meaning Google is too slow, failing or over quota, uses the "Google unreachable" rule. A bot therefore gains nothing by sending a crafted token instead of none.
- A refused request is never told why, so bots can't learn which check they failed.
- There are two modes:
    - **Monitor** checks and logs everything, but blocks and flags nothing.
    - **Enforce** applies the policies.

    Production starts in Monitor.

## 6. Key decisions

| Decision | Reason |
|---|---|
| Use Google's current CreateAssessment API, not the legacy "siteverify" check | It is the supported option. When the free quota runs out, it returns a clear error that we can handle. The legacy check instead quietly returns a "safe" score for every request, bots included. |
| Invisible score-based keys, no puzzles | Puzzles interrupt customers and hurt sales. |
| A policy per action, not one global rule | Blocking search or booking loses sales, but booking lookup exposes personal data. |
| A missing token counts as a low score, not an error | A blocked script must not stop a booking. |
| Never retry a call to Google | Each token can be checked only once, so a retry would always fail. |
| A 3-second time limit on calls to Google | A slow Google must not slow down booking. |
| Send the API key in a request header, not in the URL | Addresses end up in logs. Headers don't. |
| Monitor first, enforce later | Thresholds need real traffic data. Guessing them risks blocking customers. |
| A dedicated Google Cloud project, with secrets kept outside the code | It keeps access and quota separate, and the repository can be public. |

## 7. Results

### Live test against Google (7 December 2026)

The API ran on a developer machine. The test page ran in a browser and sent real tokens, which the API checked with Google's live service.

| Key used | Search flights | Create draft booking | Look up booking |
|---|---|---|---|
| Testing key, always scores 0.9 | Allowed | Booked, 20-minute hold | Allowed |
| Testing key, always scores 0.1 | Allowed, flagged | Booked, **5-minute hold** | **Refused (403)** |
| Real key | Allowed (score 0.9) | Booked, 20-minute hold | Allowed |
| Real key, no token sent | Not tested | Booked, 5-minute hold | **Refused (403)** |

### Automated tests

All 62 tests pass. They cover:
- every policy outcome
- fake tokens, tokens made for another action or website, missing tokens, and crafted tokens that Google refuses or that are too long
- Google being slow, returning errors, refusing over quota, or sending a broken answer
- monitor mode
- the settings checks at startup
- each endpoint end to end against a stand-in for Google

### Against the success criteria

| # | Criterion | Result | Evidence |
|---|---|---|---|
| 1 | Token confirmed with Google, score read | Met | Live test: scores 0.9 and 0.1 read from Google |
| 2 | Per-action handling of suspicious requests | Met | Live test with the 0.1 key: search flagged, booking given the short hold, lookup refused |
| 3 | Fake, wrong-action and wrong-site tokens refused | Met | Automated tests. A made-up token was also refused live. |
| 4 | No blocking when the script or Google fails, except on lookup | Met | Live test without a token. Automated tests for Google errors, timeouts and over-quota refusals. |
| 5 | No secrets in code, repository, responses or logs | Met | Secrets stored outside the repository. The API key is sent in a header. Responses and logs show no token or key. |
| 6 | Works locally against Google's live service | Met | Live test above |
| 7 | Automated tests for rules and failures | Met | 62 of 62 tests pass |

## 8. Limitations and risks

| Item | Impact | Mitigation |
|---|---|---|
| Google's docs don't say whether reCAPTCHA works inside a mobile app's built-in browser | Customers who book in the app might always score low | Test on real Android and iOS devices before relying on it. Record the channel with each score. |
| Google outages were tested only with a stand-in | Untested in a real outage | The time limit and fail-open rules are covered by tests. Monitor fail-open events in production. |
| The 0.5 threshold is a placeholder | Too strict blocks customers; too loose lets bots in | Run in monitor mode first and set thresholds from real data. |
| New keys give low-confidence scores for the first days | Early scores are misleading | Wait at least 48 hours before acting on a new key's scores. |
| The free tier allows 10,000 checks a month | Over the limit, Google refuses checks, and booking lookups would be refused | Enable billing for production (section 9). |

## 9. Cost

| Plan | Price | After 10,000 checks a month |
|---|---|---|
| Free (no billing) | Free up to 10,000 checks a month | Google refuses checks |
| Billing enabled | Free up to 10,000. $8 flat for 10,001–100,000. $0.001 each above that | Checks continue and are billed |

Every protected request is one check. Flight search is high-volume, so production will almost certainly need billing.

Billing also gives finer scores and reasons, such as "automation". Without billing, scores come in only four levels: 0.1, 0.3, 0.7 and 0.9.

## 10. Recommendation and next steps

Adopt the approach. Next steps:

1. Test the booking pages inside the mobile app on real Android and iOS devices.
2. Estimate the monthly check volume per action, and set up billing to match.
3. Create production keys, separate for each environment, and keep them in the platform's secret store.
4. Integrate the verification component into the real API and web app, in monitor mode.
5. Collect at least two weeks of scores, including a busy period, then set the thresholds.
6. Turn on enforcement one action at a time, starting with booking lookup, while watching refusals and sales conversion.

## Appendix: further documents

These are in the [repository](https://github.com/adheesha-chamod/poc-dotnet-recaptcha):

- `README.md`: how to build, test and run the PoC.
- `docs/google-cloud-setup.md`: how to create the Google Cloud project and keys.
- `docs/recaptcha-in-the-airline-domain.md`: background on reCAPTCHA for airlines.
- `docs/curl-requests.txt`: ready-made requests for Postman-like tools.
