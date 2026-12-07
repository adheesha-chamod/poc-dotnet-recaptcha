'use strict';

// How long to wait for the script or a token before sending the request without one.
// The API treats a missing token as the lowest score, so a slow or blocked script never stops a customer outright.
const TOKEN_TIMEOUT_MS = 5000;

const requests = {
    flight_search: (headers) => fetch('/v1/offers?origin=LHR&destination=JFK&departureDate=2027-01-15', {
        headers,
    }),
    create_booking: (headers) => fetch('/v1/draft-bookings', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', ...headers },
        body: JSON.stringify({ offerId: 'OF-1', passengers: 1 }),
    }),
    retrieve_booking: (headers) => fetch('/v1/booking-lookups', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', ...headers },
        body: JSON.stringify({ bookingReference: 'ABC123', lastName: 'Doe' }),
    }),
};

let siteKey;
let scriptReady;

function withTimeout(promise, ms) {
    return Promise.race([
        promise,
        new Promise((_, reject) => setTimeout(() => reject(new Error(`timed out after ${ms} ms`)), ms)),
    ]);
}

function loadScript(key) {
    return new Promise((resolve, reject) => {
        const script = document.createElement('script');
        script.src = `https://www.google.com/recaptcha/enterprise.js?render=${encodeURIComponent(key)}`;
        script.async = true;
        script.onload = () => grecaptcha.enterprise.ready(resolve);
        script.onerror = () => reject(new Error('the reCAPTCHA script failed to load'));
        document.head.append(script);
    });
}

async function getToken(action) {
    try {
        await withTimeout(scriptReady, TOKEN_TIMEOUT_MS);
        return await withTimeout(grecaptcha.enterprise.execute(siteKey, { action }), TOKEN_TIMEOUT_MS);
    } catch (error) {
        return { error: error.message };
    }
}

function addResult(title, status, body, isOk) {
    const item = document.createElement('li');
    const heading = document.createElement('strong');
    heading.textContent = `${title}: `;
    const statusText = document.createElement('span');
    statusText.className = isOk ? 'ok' : 'error';
    statusText.textContent = status;
    const details = document.createElement('pre');
    details.textContent = body;
    item.append(heading, statusText, details);
    document.getElementById('results').prepend(item);
}

async function run(action, button) {
    button.disabled = true;
    try {
        let note = 'sent with a token';
        const headers = {};
        if (document.getElementById('skip-token').checked) {
            note = 'sent without a token (skipped)';
        } else {
            const token = await getToken(action);
            if (typeof token === 'string') {
                headers['X-Recaptcha-Token'] = token;
            } else {
                note = `sent without a token (${token.error})`;
            }
        }

        const response = await requests[action](headers);
        const text = await response.text();
        let body = text;
        try {
            body = JSON.stringify(JSON.parse(text), null, 2);
        } catch {
            // Not JSON; show it as it is.
        }
        addResult(`${action}, ${note}`, `HTTP ${response.status}`, body, response.ok);
    } catch (error) {
        addResult(action, 'request failed', error.message, false);
    } finally {
        button.disabled = false;
    }
}

async function init() {
    const status = document.getElementById('script-status');
    try {
        const response = await fetch('/v1/recaptcha-config');
        siteKey = (await response.json()).siteKey;
        scriptReady = loadScript(siteKey);
        scriptReady.then(
            () => { status.textContent = 'reCAPTCHA is ready.'; },
            (error) => { status.textContent = `reCAPTCHA is not available: ${error.message}. Requests go without a token.`; });
    } catch (error) {
        scriptReady = Promise.reject(error);
        scriptReady.catch(() => {});
        status.textContent = `Could not load the site key: ${error.message}`;
    }

    for (const button of document.querySelectorAll('button[data-action]')) {
        button.addEventListener('click', () => run(button.dataset.action, button));
    }
}

init();
