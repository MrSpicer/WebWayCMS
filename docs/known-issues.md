# Known Issues

Open defects and accepted limitations in WebWayCMS, by severity.

## Medium

None.

## Low

| # | Issue | Location |
|---|-------|----------|
| L9 | CSP `style-src 'unsafe-inline'`. Accepted: CKEditor sets style attributes at runtime, which nonces cannot cover, and every stored rich-text value is sanitized server-side | `CspPolicyBuilder.cs:24` |
