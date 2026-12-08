# Proof of concept report: reCAPTCHA verification for the airline website

| | |
|---|---|
| **Date** | 8 December 2026 |
| **Status** | Complete. All success criteria met on a developer machine. Open items are in section 10. |
| **Verdict** | Feasible |
| **Recommendation** | Adopt, with a monitor-only rollout first |
| **Code** | [poc-dotnet-recaptcha](https://github.com/adheesha-chamod/poc-dotnet-recaptcha) |

## Executive summary

**Question.** Can our API use Google reCAPTCHA to spot likely bots on the airline website and deal with them, without blocking or interrupting real customers?

**Answer.** Yes. The PoC was tested against Google's live service with three keys, and 64 automated tests cover the rules and failure cases.

Key findings:
- The API can check each protected request with Google and get a score from 0.0 (likely a bot) to 1.0 (likely a person).
- Each action can have its own response to a low score. In the PoC, search and booking let suspicious requests through on a softer path. Booking lookup, which exposes personal data, refuses them.
- Customers keep moving when the check itself fails: when Google's script is blocked in the browser, or Google is slow or unreachable. Booking lookup is the exception.
- reCAPTCHA gives a signal, not protection on its own. Against seat holding, it needs softer responses such as caps on unpaid holds.

Conditions for production:
- Billing must be enabled. The free tier stops after 10,000 checks a month.
- The booking pages inside the mobile app must be tested on real devices.
- Thresholds must come from real traffic, so the first weeks run in monitor-only mode.

**Recommendation.** Adopt it. Start in monitor-only mode, then turn on enforcement one action at a time once real data shows where the thresholds should be (section 12).

## Terms

| Term | Meaning |
|---|---|
| Token | A short-lived string the web page gets from Google and sends to our API with a request. |
| Score | Google's judgement of a request, from 0.0 (likely a bot) to 1.0 (likely a person). |
| Threshold | The score below which we treat a request as suspicious. We choose it for each action. |
| Action | A name for a protected step, such as "search flights" or "create booking". |
| Site key | The public ID of the reCAPTCHA key, used by the web page. |
| API key | The secret the API uses to ask Google about a token. |
| Assessment | Google's answer about one token. Each assessment counts against the quota. |
| Flag | Let a suspicious request through, but on a softer path. |
| Fail open / fail closed | When Google can't be reached: let the request through, or refuse it. |
| Monitor / Enforce | Monitor only logs decisions. Enforce applies them. |

## 1. Objective

Prove that the API can check the reCAPTCHA token sent by the web page with Google, read the score, and decide what to do with the request. The PoC had to answer:

1. Can the API confirm tokens with Google and read the score?
2. Can each action handle suspicious requests differently?
3. Are fake or reused tokens refused?
4. Do customers keep moving when the browser or Google fails?
5. Can it be built simply, kept secure, and proved on a developer's machine?

## 2. Background

Bots are a common problem for airlines:

- **Seat holding.** Bots create bookings that hold seats without paying, so real customers can't buy them.
- **Fare scraping.** Bots run huge numbers of searches, which loads the systems and can cost money per search.
- **Booking lookups.** Bots guess booking references to find bookings and read passengers' personal data.

Why reCAPTCHA:
- It is invisible, so customers never solve a puzzle.
- It needs no account, so it works for guest bookings.
- It gives each request a score, so the response can be gradual instead of yes or no.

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
- Rate limiting and caps on unpaid holds.
- Checks inside the native mobile app.
- Other bot-protection products.
- Production deployment.

**Constraints**

| Constraint | How the PoC meets it |
|---|---|
| Customers must never be blocked or disrupted mid-booking | Search and booking never refuse a request. A low score or a missing token only flags it, and an unreachable Google lets it through. Booking lookup is outside the booking journey and can refuse. |
| Guests book without an account | The check uses no login and no customer data. |
| The mobile app opens the booking pages inside the app | The same pages and checks apply. Support inside the app's browser is still to be tested (section 10). |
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

The results against these criteria are in section 8.

## 5. Approach

**What was built**
- A reusable verification component for the API.
- Three sample endpoints (search, draft booking, booking lookup) that return stub data.
- A browser test page with a button for each action and an option to send requests without a token.

**Google setup**
- A dedicated Google Cloud project on the free tier, without billing.
- Three website keys, each allowed only on `localhost`:
    - a real key that returns real scores
    - a testing key that always returns 0.9
    - a testing key that always returns 0.1
- An API key that may call only the reCAPTCHA API.

**How it was tested**
- **Live:** the API ran on a developer machine in Enforce mode. The test page sent real tokens with each key, and also requests without a token. Results were read from the API's responses and logs.
- **Automated:** 64 tests. A stand-in for Google produces the failures that can't be triggered on demand: errors, timeouts, quota refusals and broken answers.
- **Security review:** the code was reviewed for ways a bot could get better treatment than a real customer. One gap was found: a made-up token that Google refused was treated like a Google outage, so it went through unflagged. It was fixed so that such a token is treated like a missing one, and tests were added.

**Not tested:** a real Google outage, the mobile app, and production traffic with real scores.

## 6. Solution

### How a protected request works

1. Every page of the website loads Google's reCAPTCHA script. It watches the session in the background and shows nothing to the customer. Google recommends loading it on every page, not only on protected ones, because it learns from how people and bots move between pages.
2. When the customer clicks a protected button, the web page asks Google for a token for that action, for example "search flights". The token is valid for 2 minutes and can be checked only once, so the page gets a new one for every click and every retry.
3. The page sends the token to our API with the request. Only protected requests carry a token.
4. The API asks Google about the token. Google answers four things:
    - whether the token is genuine
    - which action it was made for
    - which website it came from
    - the score
5. The API applies the action's policy, then either does the work or refuses the request.

If the page can't get a token within 5 seconds, for example because a browser extension blocks Google's script, it sends the request without one. The customer is not left waiting.

### What each side needs

- **Web page:** the site key, Google's script, and an action name for each protected button. The website's domain must be on the key's list of allowed domains.
- **API:** the Google Cloud project ID, an API key that is allowed to call reCAPTCHA, the site key, and a policy for each action.
- **Both:** the same action names. The page puts the action name into the token, and the API refuses a token made for a different action. The web and API teams must agree one list of names.

The site key is the ID of the reCAPTCHA key. Google generates it when the key is created in Google Cloud, so we can't choose it. It is public, because the browser needs it. One key covers the whole website, and each environment (development, staging, production) gets its own key. Native mobile screens need separate app keys.

### The policy for each action

- **A threshold.** Scores below it count as low. The PoC starts at 0.5.
- **What to do with a low score:**
    - **allow:** only log it
    - **flag:** let it through with a softer response, such as a shorter seat hold
    - **block:** refuse the request
- **What to do when Google is slow or unreachable:** let the request through (fail open) or refuse it (fail closed).

| Action | Low score | Google unreachable |
|---|---|---|
| Search flights | Flag: the request goes through | Let through, not flagged, and logged as a warning |
| Create draft booking | Flag: the booking is made, with a 5-minute seat hold instead of 20 | Let through, not flagged, and logged as a warning |
| Look up a booking | Block | Refuse, and ask the customer to try again |

### Rules for every action

- A fake token, a token made for a different action, or a token from another website is always refused, whatever the score.
- A request with no token is treated as a low score, below any threshold, instead of being rejected outright. It gets the action's low-score response: search and booking go through flagged, and booking lookup is refused. A browser extension that blocks Google's script therefore can't stop a booking.
- A token that Google refuses to assess, or one that is far too long, is also treated as a low score. Only a real outage, meaning Google is too slow, failing or over quota, uses the "Google unreachable" rule. A bot therefore gains nothing by sending a made-up token instead of none.
- A refused request is never told why, so bots can't learn which check they failed. The customer sees "The request could not be verified", or "please try again" when Google is unreachable. A retry gets a new token. A customer who is still refused has to contact support; in production, a one-time code could replace the refusal.
- There are two modes:
    - **Monitor** checks and logs everything, but blocks and flags nothing.
    - **Enforce** applies the policies.

    Production starts in Monitor.

### What "flag" means

The check runs before the endpoint's own code. When the decision is "flag", the check lets the request through and marks it as suspicious. The endpoint then decides what its softer response is.

The PoC builds one softer response: a flagged draft booking holds seats for 5 minutes instead of 20. Other softer responses for production, chosen per action:
- a lower rate limit
- fewer unpaid holds allowed per session
- a one-time code before a sensitive step
- a flag on the booking for later review

### What it protects against, and what it doesn't

reCAPTCHA gives a signal; the softer responses do the protecting. On search and booking, Enforce mode never refuses a request, so a bot that leaves out the token still gets through, flagged. The only softer response the PoC builds is the shorter seat hold, which a bot can repeat. Caps on unpaid holds and rate limits for flagged requests must be in place before booking is protected in practice. Booking lookup is protected directly, because it refuses.

### Logs and settings

- **Logs:** for each protected request the API logs the action, the outcome and the decision. To make the PoC easy to inspect, it also logs every request to Google and Google's response in full, including the start of the token and the customer's IP address and browser details. Only the API key is hidden. This logging is for the PoC only and must be removed before production. The channel (website or web page inside the app) is not recorded yet.
- **Settings:** the mode, thresholds and responses are settings, not code. The API reads them at startup and won't start with a bad one, so switching an action back to Monitor is a settings change and a restart.
- **Customer IP:** the API sends Google the customer's IP address. Behind a load balancer or gateway, the API must be told which proxies to trust for the forwarded address. Otherwise it sends the proxy's address, or one a bot made up.

## 7. Key decisions and alternatives

### Decisions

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

### Alternatives considered

| Alternative | Why not chosen |
|---|---|
| Firewall rules and rate limits only | They stop floods and known bad addresses. A slow attack spread over many addresses, such as guessing booking references, looks like normal traffic to them. They stay as a second layer. |
| Checkbox or puzzle keys ("I'm not a robot") | They interrupt every customer. Kept as a possible extra check for a few high-risk actions later. |
| Policy-based challenge keys | They show a puzzle only below a threshold set in Google Cloud, but they need billing and still interrupt the customer when shown ([Policy-based challenge](https://docs.cloud.google.com/recaptcha/docs/instrument-web-pages-policy)). A candidate for booking lookup later. |
| Legacy "siteverify" check | Fails open without telling us when the quota runs out, and Google recommends it only for legacy integrations (Appendix A). |
| Checking tokens at the API gateway | Possible, but the gateway must then pass the result to the services safely and know every action name. Checking in the API with one shared component is simpler for now. |
| Other bot-protection products | Not evaluated. This PoC tested reCAPTCHA only. |

## 8. Results

### Live test against Google

The API ran on a developer machine in Enforce mode. The test page ran in a browser and sent real tokens, which the API checked with Google's live service. The Google Cloud project used the free tier, without billing. The real key was created the same day, so its scores don't yet reflect real traffic. Tests ran on 7 December 2026; the search request without a token was run on 8 December 2026.

| Key used | Search flights | Create draft booking | Look up booking |
|---|---|---|---|
| Testing key, always scores 0.9 | Allowed | Booked, 20-minute hold | Allowed |
| Testing key, always scores 0.1 | Allowed, flagged | Booked, **5-minute hold** | **Refused (403)** |
| Real key | Allowed (score 0.9) | Booked, 20-minute hold | Allowed |
| No token sent | Allowed, flagged | Booked, 5-minute hold | **Refused (403)** |

A made-up token was also sent live. Google reported it as invalid, and the API refused it.

### Automated tests

All 64 tests pass. They cover:
- every policy outcome
- fake tokens, tokens made for another action or website, missing tokens, and made-up tokens that Google refuses or that are too long
- Google being slow, returning errors, refusing over quota, or sending a broken answer
- monitor mode
- the settings checks at startup
- each endpoint end to end against a stand-in for Google

### Against the success criteria

| # | Criterion | Result | Evidence |
|---|---|---|---|
| 1 | Token confirmed with Google, score read | Met | Live test: scores 0.9 and 0.1 read from Google |
| 2 | Per-action handling of suspicious requests | Met | Live test with the 0.1 key: search flagged, booking given the short hold, lookup refused |
| 3 | Fake, wrong-action and wrong-site tokens refused | Met | Live test for a made-up token. Automated tests for the rest. |
| 4 | No blocking when the script or Google fails, except on lookup | Met | Live test without a token. Automated tests for Google errors, timeouts and quota refusals; a real outage was not tested. |
| 5 | No secrets in code, repository, responses or logs | Met | Secrets stored outside the repository. The API key is sent in a header. Responses show no token or key, and logs hide the key. |
| 6 | Works locally against Google's live service | Met | Live test above |
| 7 | Automated tests for rules and failures | Met | 64 of 64 tests pass |

## 9. Pros and cons

**Pros**

- **No friction.** Customers see nothing and solve no puzzles.
- **Works for guests.** No account or login is needed.
- **We stay in control.** Each action has its own threshold and response, so search and booking can stay open while booking lookup is strict.
- **Wider view.** Google sees traffic across many websites and spots bot patterns one airline can't.
- **Small to add.** One script in the web pages and one call from the API. The component is reusable across endpoints.
- **Safe when it fails.** A blocked script or an unreachable Google doesn't stop a booking.
- **Low cost to start.** Free up to 10,000 checks a month.

**Cons**

- **False positives.** Real travellers on VPNs, hotel or airport Wi-Fi, privacy browsers or new devices can score low.
- **Not bulletproof.** Attackers can use real browsers, people paid to act as customers, or tools that imitate people. reCAPTCHA makes attacks more expensive; it doesn't end them.
- **Dependency on Google.** An outage or a quota limit forces a choice between letting requests through and refusing them.
- **Privacy.** Google's script sets a cookie and sends session data to Google, so privacy notices and consent must cover it.
- **Needs time and data.** Thresholds must come from real traffic, so enforcement starts weeks after go-live.
- **Cost at volume.** High-volume actions such as search need billing.
- **Extra work for real protection.** Flagged requests need softer responses, such as hold caps and rate limits, which the PoC doesn't build.
- **Unknown in the app.** Google doesn't say whether it works in the web pages opened inside the mobile app.

## 10. Limitations and risks

| Item | Impact | Mitigation |
|---|---|---|
| Google's docs don't say whether reCAPTCHA works inside a mobile app's built-in browser | Customers who book in the app might always score low, and would then be refused on booking lookup | Must pass on real Android and iOS devices before any action is enforced. Record the channel with each score. |
| Google outages were tested only with a stand-in | Untested in a real outage | The time limit and fail-open rules are covered by tests. Alert when fail-open warnings appear in the logs. |
| When Google is slow, protected requests wait up to 3 seconds before going on | Slower search and booking during a Google slowdown | Watch the response time of calls to Google; shorten the limit if needed. |
| On search and booking, flagging is the only response, and the PoC builds only the shorter hold | Bots can still hold seats, 5 minutes at a time | Build caps on unpaid holds and rate limits before enforcing booking (section 6). |
| Google's script sets a cookie and sends session data to Google, even in Monitor mode | Privacy and consent obligations | Privacy and consent review before go-live (section 13). |
| The 0.5 threshold is a placeholder | Too strict blocks customers; too loose lets bots in | Run in monitor mode first and set thresholds from real data (section 12). |
| Scores from a new key can differ for the first week | Early scores are misleading | Leave the first week out of the threshold data (section 12). |
| The free tier allows 10,000 checks a month | Over the limit, Google refuses checks until the 1st of the next month. Search and booking still go through unchecked; booking lookups are refused. | Enable billing for production (section 11). |
| Google lists a limit of 60,000 requests a minute per project ([Quotas](https://docs.cloud.google.com/recaptcha/quotas)) | A very large sale could reach it, and checks over the limit are refused | Estimate peak volume. Google says to contact its sales team to go beyond its quotas. |
| Some real customers score low, and some bots score high | Lost sales, or bots that get through | Soft responses instead of blocks, and other defence layers (section 12). |

## 11. Cost

Prices from Google's [billing page](https://docs.cloud.google.com/recaptcha/docs/billing-information).

| Plan | Price | After 10,000 checks a month |
|---|---|---|
| Free (no billing) | Free up to 10,000 checks a month | Google refuses checks |
| Billing enabled | Free up to 10,000. $8 flat for 10,001–100,000. $0.001 each above that | Checks continue and are billed |

Every protected request is one check. Flight search is high-volume, so production will almost certainly need billing.

Billing also gives finer scores and reasons, such as "automation". Without billing, scores come in only four levels: 0.1, 0.3, 0.7 and 0.9.

## 12. How to adopt it

Google gives a score. The threshold, and what happens below it, are ours to decide for each action. Google's guidance is to start at 0.5 ([reCAPTCHA v3](https://developers.google.com/recaptcha/docs/v3)) and to "first run reCAPTCHA without taking action and then decide on thresholds by looking at the traffic" ([Interpret an assessment](https://docs.cloud.google.com/recaptcha/docs/interpret-assessment-website)).

### The two modes

| Mode | What it does | When |
|---|---|---|
| Monitor | Checks every protected request with Google and logs the score and the decision it would have made. Blocks and flags nothing. | From go-live until thresholds are set |
| Enforce | Applies each action's policy: allow, flag or block. | One action at a time, once its threshold is set |

### Setting thresholds

1. **Create keys.** One key per environment, with only that environment's domains allowed. Development keys allow only `localhost`. Testing keys with a fixed score (0.9 and 0.1) cover QA.
2. **Go live in Monitor mode** with the starting threshold of 0.5.
3. **Ignore the first week of scores.** Google says scores "within 7 days of implementation might differ from the long-term production scores" ([Interpret an assessment](https://docs.cloud.google.com/recaptcha/docs/interpret-assessment-website)).
4. **Collect at least two more weeks,** including a busy period such as a fare sale. Record the score, the action and the channel (website, or web page inside the mobile app) for each request.
5. **Set each action's threshold** from the score distribution: where do completed, paid bookings score, and where does known abuse score? Without billing, scores come in only four levels (0.1, 0.3, 0.7 and 0.9), so a threshold of 0.5 and one of 0.6 behave the same.
6. **Turn on Enforce one action at a time,** starting with booking lookup. Watch refusals, complaints and sales conversion.
7. **Send feedback to Google.** After a booking is paid, mark its assessment as legitimate. After confirmed abuse, mark it as fraudulent. Google says this feedback is used to "tune your site-specific model" ([Annotate assessments](https://docs.cloud.google.com/recaptcha/docs/annotate-assessment)). The PoC doesn't do this yet.
8. **Re-check thresholds** after major releases and during sales.

Google's older documentation says its admin console shows data for the top ten actions ([reCAPTCHA v3](https://developers.google.com/recaptcha/docs/v3)). The current Google Cloud documentation doesn't describe the console's score charts, so the API's own logs are the data to rely on.

### When scores are wrong

- **A real customer scores low.** This happens with VPNs, hotel and airport Wi-Fi, privacy browsers and new devices. Retrying doesn't help, because the score tends to stay the same. That is why search and booking flag instead of block, and why only booking lookup, which exposes personal data, is refused. For other sensitive actions, ask for a one-time code instead of refusing.
- **A bot scores high.** reCAPTCHA makes attacks more expensive, but it doesn't stop every bot. Other layers catch what gets through: firewall rules, rate limits, a cap on unpaid seat holds per session, flight and IP, and alerts. The strongest fix for seat holding is a business rule: hold no seats until payment is reserved.

## 13. Recommendation and next steps

Adopt the approach. Next steps:

1. Test the booking pages inside the mobile app on real Android and iOS devices. This must pass before any action is enforced.
2. Review privacy and consent: the privacy notice, the cookie banner, and what happens when a customer declines.
3. Estimate the monthly and peak check volume per action, and set up billing to match.
4. Agree the list of protected actions and their names between the web and API teams.
5. Create keys, separate for each environment, and keep the API key in the platform's secret store.
6. Integrate the verification component into the real API without the PoC's logging of Google's requests and responses, record the channel with each score, and add the script to every page of the web app. Set up alerts for fail-open warnings. Go live in monitor mode.
7. Leave out the first week of scores, collect at least two more weeks including a busy period, then set the thresholds (section 12).
8. Build the softer responses for each flagged action, such as rate limits and caps on unpaid holds.
9. Agree for each action the refusal rate and sales conversion that would trigger a switch back to Monitor.
10. Turn on enforcement one action at a time, starting with booking lookup, while watching refusals and sales conversion.
11. Send feedback to Google on paid bookings and confirmed abuse.

## Appendix A: Questions and answers

**Do all requests need a token?**
No. Only protected actions need one: in the PoC, flight search, draft booking and booking lookup. Each check counts against the quota, so protect only the actions bots target.

**What happens if the web page can't get a token?**
The request is sent without one after 5 seconds and treated as a low score. Search and booking go through, flagged. Booking lookup is refused.

**Can the 2-minute token life break a long booking?**
No. The page gets a new token at each click, and the token only has to last until the API checks it, which takes moments. A customer can spend as long as they like on a page. A token that is cached or reused on a retry fails, so the page must never do that.

**Will customers ever see a puzzle or an "I'm not a robot" box?**
No. Score keys never show one. A puzzle for suspicious users would need a second, checkbox-type key, and is out of scope.

**What happens when Google's monthly quota runs out?**
Google refuses checks with an error. Search and booking go through unchecked. Booking lookup returns "please try again", and retrying doesn't help until the quota resets on the 1st of the month. With billing enabled, checks continue and are billed instead, which is why production needs billing.

**Why not use the older "siteverify" check, which never refuses?**
When its quota runs out, it answers "genuine, score 0.9" for every request, bots included ([Quotas](https://docs.cloud.google.com/recaptcha/quotas)). Protection switches off and nobody notices. CreateAssessment returns an error, so we choose per action what to do and can alert on it. Google says to use CreateAssessment for "all new and custom integrations" ([Verify](https://docs.cloud.google.com/recaptcha/docs/verify)). With billing, neither runs out.

**How can Google tell a person from a bot without a puzzle?**
Google's script runs on every page and observes the session in the background. Google combines that with what it sees across many websites. When the API asks about a token, Google returns a score. Google doesn't publish the full list of signals.

**Who chooses the action names?**
We do. Google needs no registration. Names may use only letters, digits, slashes and underscores, and must not contain customer data ([reCAPTCHA v3](https://developers.google.com/recaptcha/docs/v3)). The web page and the API must use the same names.

**Does it work in the mobile app?**
The web pages opened inside the app use the same check, but Google doesn't say whether it supports that setting, so it must be tested (section 10). Native app screens need Google's Android and iOS SDKs and their own keys.

**Does it slow down protected requests?**
Each protected request makes one extra call to Google. The API waits at most 3 seconds, then applies the "Google unreachable" rule, so a slow Google never stalls a booking.

**What does it mean for privacy?**
Google's script sets a cookie and sends data about the session to Google, and the API sends Google the customer's IP address and browser details with each check. The privacy notice and cookie consent must cover this. If the reCAPTCHA badge is hidden, Google requires the text "This site is protected by reCAPTCHA" in the page ([FAQ](https://developers.google.com/recaptcha/docs/faq)).

**What if a customer declines cookies?**
If the script is not loaded, the page sends no token, and the request is treated as a low score: search and booking go through flagged, and booking lookup is refused. Whether the script may load without consent is a question for the privacy review (section 13).

**Can we skip the check for traffic from our own app or for testing?**
No. A bot can claim to be the app, and a bypass switch is a back door if it reaches production. Testing keys with a fixed score cover QA.

## Appendix B: Sources

Google's official documentation, read in December 2026:

| Page | Used for |
|---|---|
| [reCAPTCHA v3](https://developers.google.com/recaptcha/docs/v3) | Score range, 0.5 starting threshold, action names, admin console data |
| [Interpret an assessment](https://docs.cloud.google.com/recaptcha/docs/interpret-assessment-website) | Run without acting first, scores in the first 7 days, score levels with and without billing |
| [Install score-based keys on web pages](https://docs.cloud.google.com/recaptcha/docs/instrument-web-pages) | Script on every page, token at the click, 2-minute token life |
| [Create keys for websites](https://docs.cloud.google.com/recaptcha/docs/create-key-website) | Allowed domains per key |
| [Policy-based challenge](https://docs.cloud.google.com/recaptcha/docs/instrument-web-pages-policy) | Puzzle only below a threshold; needs billing |
| [Verify](https://docs.cloud.google.com/recaptcha/docs/verify) | CreateAssessment for new integrations, siteverify for legacy ones only |
| [Quotas](https://docs.cloud.google.com/recaptcha/quotas) | Monthly allowance, 60,000 requests a minute, how each method behaves over quota |
| [Billing](https://docs.cloud.google.com/recaptcha/docs/billing-information) | Prices |
| [Annotate assessments](https://docs.cloud.google.com/recaptcha/docs/annotate-assessment) | Feedback to Google |
| [Compare tiers](https://docs.cloud.google.com/recaptcha/docs/compare-tiers) | Android and iOS SDKs on all tiers |
| [FAQ](https://developers.google.com/recaptcha/docs/faq) | Cookie, and the text required when the badge is hidden |

## Appendix C: Further documents

These are in the [repository](https://github.com/adheesha-chamod/poc-dotnet-recaptcha):

- `README.md`: how to build, test and run the PoC.
- `docs/google-cloud-setup.md`: how to create the Google Cloud project and keys.
- `docs/recaptcha-in-the-airline-domain.md`: background on reCAPTCHA for airlines.
- `docs/curl-requests.txt`: ready-made requests for Postman-like tools.
