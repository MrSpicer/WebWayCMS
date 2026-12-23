# Area 26: Cookie Consent

**Namespaces:**
- `WebWayCMS.Cookies` (Kernel) — `CookieCategory`, `CookieDeclaration`, `ICookieRegistry` / `CookieRegistry`
- `WebWayCMS.Consent` — `ConsentModule`, `ConsentSettings`, `ConsentBannerViewComponent`, `CookieListViewComponent`,
  `ConsentBannerConfiguration`, `CookieListConfiguration`
- `WebWayCMS.Consent.ViewComponents` / `WebWayCMS.Consent.Configuration` (the widget folders above)

**Depends on:** Kernel (cookie registry, widget framework, per-site settings, assets)
**Consumed by:** every module that sets a first-party cookie (declares it with `cms.AddCookie(...)`)

---

## 1. Cookie Registry

Every module and host declares each first-party cookie it sets through `IWebWayCmsBuilder.AddCookie(new CookieDeclaration(...))`:
a **name** (a trailing `*` matches framework-generated names such as `.AspNetCore.Antiforgery.*`), an English **purpose**
(keyed in the Consent resources for the built-in cookies), a **lifetime** (`null` is a browser-session cookie) and a
**category**:

| `CookieCategory` | Meaning |
|---|---|
| `Necessary` | Strictly needed to run the site or remember the consent choice; never blocked or withdrawn |
| `Preferences` | Remembers a visitor's choices (e.g. `wwc_admin_culture`, a host's segment preview) |
| `Statistics` | Measures usage |
| `Marketing` | Advertising, tracking or third-party embeds |

`ICookieRegistry` (singleton, `CookieRegistry`) lists the declarations ordered by category and name; a later declaration of
the same name (typically the host's) replaces the earlier one. Built-in declarations:

- **Accounts:** the Identity sign-in cookie (`.AspNetCore.Identity.Application`), `.AspNetCore.Identity.TwoFactorUserId`
  and `.AspNetCore.Identity.TwoFactorRememberMe`, `.AspNetCore.Antiforgery.*` and `.AspNetCore.Correlation.*` — all
  `Necessary`.
- **Admin:** `wwc_admin_culture` — `Preferences`, 365 days.
- **Consent:** `wwc_consent` — `Necessary`, 365 days.
- A host declares its own in its builder callback (the TestHost declares `ww_segment` and its test statistics cookie).

## 2. Consent Module and Widgets

`WebWayCMS.Consent` is an ordinary module (every host kind) with two **ordinary widgets**, so a theme can restyle them by
overriding their views or CSS:

- **Consent Banner** (`ConsentBannerViewComponent`, widgets `ConsentBanner`): the bar with category checkboxes (nothing
  optional is preselected; `Necessary` is checked and locked), **Accept** and **Reject** equally prominent, and no inline
  script. It is shown only until a valid choice exists; its markup is server-rendered the same for every visitor, so anonymous
  pages stay output-cached and shared.
- **Cookie List** (`CookieListViewComponent`, widget `CookieList`): lists every `ICookieRegistry` cookie with its translated
  purpose, lifetime and category, and has a **Change cookie choices** button that reopens the banner.

The banner's markup carries the policy version and the declared cookie names/categories in a `data-cms-consent-config`
attribute. The choice lives in the first-party **`wwc_consent`** cookie (per host name), holding the policy version and the
allowed optional categories as URL-encoded JSON; it has `Path=/`, `SameSite=Lax`, `Secure` on HTTPS and lives a year. The
**`Consent:PolicyVersion`** per-site setting (default `1`; `SiteSettingKeys` key registered by the module) is compared with
the cookie: raising it asks the visitor again and no optional category activates until they choose.

## 3. Browser Gate

`wwwroot/js/consent.js` (loaded by both widgets; no inline script, CSP-safe) reads the cookie and:

- activates a blocked script marked `<script type="text/plain" data-consent-category="statistics"
  data-consent-src="https://..."></script>` (or with `src`; its attributes are copied to a new script element, in order) when
  its category is allowed;
- activates an embed/iframe marked `<iframe data-consent-category="marketing"
  data-consent-src="https://..."></iframe>` by setting its `src`;
- dispatches **`cms:consent`** on `document` (`detail: { version, categories }`, `categories` includes `necessary`) when the
  page loads with a valid choice and after each change; hosts can listen with
  `document.addEventListener('cms:consent', ...)`;
- exposes `window.WebWayConsent` (`get()`, `open()`, `close()`, `version()`).

Tagged markup does nothing before consent. When a category is withdrawn (or rejected), the script deletes the first-party
cookies declared in that category (matching exact names and `*` prefixes in the registry) and reloads the page so scripts
already loaded cannot keep running. A first visit's Reject loads nothing and needs no reload.

**The gate does not change the CSP.** A host that introduces a third-party script or frame must still allow its origin in
`Csp:Directives`; the Consent module ships no `'unsafe-inline'` and no third-party origins.

**Rich-text embeds:** the sanitizer's allow-list is deliberately unchanged — rich text never stores `<iframe>`, `<video>`,
`<audio>`, `<object>` or `<embed>`; editors use widgets or host views, and any embed a host writes by hand is tagged as above.
See [Security §1](13-security.md#1-rich-text-sanitization).

## 4. Files and Tests

- `WebWayCMS.Consent` has `ConsentResources.{fr,es,zh-Hans}.resx` with every public string, cookie purpose and category
  (the cookie-list widget translates a declaration's English purpose key through the Consent resource).
- `wwwroot/css/consent.css` is the minimal default style; a theme overrides it. A theme's layout renders the banner slot
  (`ConsentBanner` layout zone) and the TestHost's worked theme does so.
- `tests/WebWayCMS.Consent.Tests` covers the settings/JSON/widgets; `WebWayCMS.Consent.Tests` is in the solution and the
  TestHost's `e2e/tests/consent.spec.ts` asserts nothing gated loads before consent or after Reject, including a cached page.
