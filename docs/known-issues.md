# Known Issues

Open defects and accepted limitations in WebWayCMS, by severity.

## Medium

None.

## Low

| # | Issue | Location |
|---|-------|----------|
| L9 | CSP `style-src 'unsafe-inline'`. Accepted: CKEditor sets style attributes at runtime, which nonces cannot cover, and every stored rich-text value is sanitized server-side | `CspPolicyBuilder.cs:24` |
| L14 | A page whose Page Layout names `_LayoutAdmin` (the seeded **Admin** layout) answers 500 on a rendering-only host: the admin navbar injects admin-only services (`IAdminHandlerRegistry`). Accepted: give public pages a public layout | `_AdminNavbar.cshtml:7`, `CmsAdminRegistration.cs` |
