# SDK Security Rules

These are non-negotiable invariants for every Oura SDK. A change that violates
any of them is a security regression, not a feature.

1. **Secret keys are server-only.** `sk_live_` / `sk_test_` keys must never be
   embedded in a package that runs in a browser (React/Vue/Angular). Browser
   SDKs operate solely on a `paymentId` + opaque `clientSecret` and redirect to
   the hosted checkout.

2. **Credentials travel in the `Authorization` header only** — never in a query
   string, never logged, never put in error messages.

3. **Webhook signatures are compared in constant time.** Use the language's
   constant-time primitive (`crypto.timingSafeEqual`, `hmac.compare_digest`,
   `hash_equals`, `MessageDigest.isEqual`, `subtle.ConstantTimeCompare`,
   `CryptographicOperations.FixedTimeEquals`, `Rack::Utils.secure_compare`).
   A `==` comparison on a MAC is a vulnerability.

4. **Webhook timestamps are checked against a tolerance window** (default 300s)
   to prevent replay. Verification fails closed on any parse error.

5. **Verify the raw request body.** Never re-serialize parsed JSON before
   verifying — key ordering/whitespace changes invalidate the signature.

6. **TLS verification is always on.** No SDK exposes an option to disable
   certificate validation. The default base URL is `https://`.

7. **Idempotency keys are cryptographically random** (UUIDv4) when
   auto-generated, so a retried create can never collide with another request.

8. **Fail closed.** Unknown error shapes, malformed signatures, and network
   errors raise/return failure — never a silent success.

## Reporting a vulnerability

Email security@ourapayment.com. Please do not open a public issue for a security problem.
