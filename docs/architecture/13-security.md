# Area 13: Security

**Namespaces:**
- `WebWayCMS` — `CspOptions`, `CspPolicyBuilder`, `AuthRateLimiting`, the security-header middleware in `CmsMiddlewarePipeline`
- `WebWayCMS.Security` — `RichTextSanitizer`, `ModelValidator`
- `WebWayCMS.Accounts.Tokens` — `ApiTokenAuthenticationHandler`, `ApiTokenFailureThrottle` (covered in [Area 8 §11](08-identity-auth.md#11-personal-access-tokens))

**Depends on:** `Ganss.Xss` (`HtmlSanitizer`), ASP.NET Core rate limiting, ASP.NET Identity
**Consumed by:** every request (the header middleware) and every content save (the sanitizer)

This area collects the cross-cutting defences. Identity's password policy, lockout, and cookie
flags are documented in [Area 8](08-identity-auth.md); MCP's per-user personal access tokens (the `mcp.use`
permission, per-tool permission checks, token limits, failed-attempt throttle) in [Area 12](12-mcp-server.md); who may do what
in [Area 24](24-permissions.md).

---

## 1. Rich-Text Sanitization

CKEditor HTML is sanitized **server-side on save**, so stored content is safe to render with
`@Html.Raw`.

The allow-list is the library defaults plus `class`; embeds (`<iframe>`, `<video>`, `<audio>`, `<object>`, `<embed>`) are not allowed in rich text. A host that needs a third-party embed writes it in a view or widget and gates it with the consent module ([Area 26](26-consent.md)).

`RichTextSanitizer` (`WebWayCMS.Core/Security/RichTextSanitizer.cs`) is a static class wrapping a
single reused `Ganss.Xss.HtmlSanitizer` (library defaults plus the `class` attribute: CKEditor's General HTML
Support keeps classes, and content may use site/Bulma classes; a class carries no script or URL). `Sanitize(object viewModel)` reflects over the model and
rewrites, in place, every property that is:

- a `string`
- readable and writable
- marked `[FormProperty(EditorType = EditorType.RichText)]`

Reflection results are cached per type behind a lock. `SanitizeHtml(string)` is also exposed for
one-off fragments.

**The choke point.** `ContentWriteHandler<T>.SaveUpsertAsync` is non-virtual and does exactly this:

```csharp
public async Task<AdminSaveResult> SaveUpsertAsync(object model, CancellationToken ct = default)
{
    RichTextSanitizer.Sanitize(model);

    var validation = ModelValidator.Validate(model);
    if (validation != null)
        return validation;

    using var _ = _changeSetScope.Begin(ChangeSetKind.Save, null, null);
    return await SaveUpsertCoreAsync(model, ct);
}
```

Subclasses implement the abstract `SaveUpsertCoreAsync` and cannot bypass sanitization. Because
both `AdminContentController` and the MCP toolsets call `SaveUpsertAsync`, **every write path is
covered by construction** — including content types added later.

### Render-time sanitization for raw head-tag fields (exception)

Fields declared `EditorType.TextArea` deliberately bypass the save-time pipeline above (they are
intended for plain text, code, or raw markup a site author controls), so the *"safe to render with
`@Html.Raw`"* guarantee does **not** hold for them at save time. One model in the CMS uses such
fields with raw output: `PageConfiguration.Meta` and `PageConfiguration.Style` (the optional base of every page
configuration, `GenericPageConfiguration` included; Area 3). On public pages the layout's `<cms-page-head>` tag helper
emits them into the page head; `GenericAdminPage/Index.cshtml` injects them via `@Html.Raw`.

To close the stored-XSS gap this creates, both paths sanitize them with `HeadMarkupSanitizer`
(`WebWayCMS.Core/Security/HeadMarkupSanitizer.cs`) **at render time**, so values stored earlier are covered too:
`PageHeadBuilder` (which feeds the tag helper) and the generic admin page controller's
`GenericPageConfiguration.SanitizedForRender()`. Every other head value the tag helper writes (title, description,
canonical, Open Graph) is plain text and attribute-encoded. The stored value is untouched. Each field gets rules for what it
holds — `RichTextSanitizer`'s body-content allow-list would strip every `<meta>` and HTML-encode CSS:

- **`Meta` → `SanitizeMeta`**: a dedicated `HtmlSanitizer` that keeps only `<meta>` and `<link>` with
  descriptive attributes (`name`, `content`, `property`, `charset`, `itemprop`, `rel`, `href`,
  `hreflang`, `type`, `sizes`, `media`, `title`). Scripts, other tags, event handlers, `http-equiv`
  (a `refresh` can redirect) and non-http(s) `href`s are removed.
- **`Style` → `SanitizeCss`**: the CSS is emitted verbatim inside `<style>` (raw text — entities are not
  decoded, so HTML-encoding would corrupt `>` combinators and `&` in strings), except that `</` becomes
  `<\/`, which CSS reads as the same characters but which cannot end the element.

Any new content type that renders a `TextArea` field with `@Html.Raw` must apply the same kind of
render-time neutralization — the save-time choke point will not cover it.

### Widget configuration JSON

Zone items store their widget configuration as JSON (`ComponentPropertiesJson`), outside the upsert
view-model choke point, yet widgets render their `RichText` config fields with `@Html.Raw`. Every
zone-item write therefore passes the payload through `WidgetConfigurationJson.SanitizeAsync`
(`WebWayCMS.Core/Models/ContentZone/`): the zone editor API (`POST /api/contentzones/items`, create and
update) and `ContentZoneItemModel` (the `contentzoneitems` admin form, MCP `create_child`/`update_child`,
the content seeder, version restore). It resolves the component's configuration type and rewrites **only** the
values of its `RichText` string properties (matched case-insensitively, honouring `[JsonPropertyName]`)
in place: keys the type doesn't declare are kept, a payload with nothing to clean is stored verbatim,
and a rewritten one is serialized with relaxed escaping so markup isn't inflated to `\u003C` against
the 4000-char column. An unregistered component (no type) is stored as-is; a payload that is not a
readable JSON object (malformed, an array, duplicate keys) **fails closed** to `"{}"`.

## 2. Required-Field Validation (same choke point)

`ModelValidator` (`WebWayCMS.Core/Security/ModelValidator.cs`) runs in the same save choke point,
**after** sanitization and **before** the change-set scope opens, so content stripped to empty by the
sanitizer fails `[Required]` and a rejected save never creates a change-set row. It enforces exactly
the fields `describe_content_type` advertises as `required`: DataAnnotations via
`Validator.TryValidateObject(validateAllProperties: true)`, plus `FormPropertyAttribute.IsRequired`
(for view models such as `ContentZoneItemUpsertViewModel` that carry no DataAnnotations), and the
`FormProperty` bounds `Min`/`Max`/`MaxLength`/`Pattern` through `FormPropertyConstraints` (`WebWayCMS.Forms`,
shared with the widget and page-controller registries; a pattern has HTML `pattern` semantics — an empty
value passes, the whole value must match, and a match that exceeds a 1 s timeout counts as a mismatch). The result's
`ErrorField` is the PascalCase property name, matching the `ModelState` keys the admin controller binds
with.

The admin UI validates first via MVC binding, so this model-side check is a no-op there (the controller
short-circuits before the save); it is what makes MCP writes — which call `SaveUpsertAsync` directly —
honour the same contract rather than silently storing an empty row.

---

## 3. Form Attribute Encoding

All HTML input attributes (placeholder, pattern, value, data-*, aria-*) are built centrally by
`FormAttributeBuilder` (`WebWayCMS.Forms/Forms/FormAttributeBuilder.cs`), which encodes every value
exactly once via `System.Text.Encodings.Web.HtmlEncoder.Default`. The 16 `Form*` view components
emit the result with `@Html.Raw(...)`, so values are encoded at a single unit-tested choke point
rather than per-view string concatenation — eliminating double-encoding risks and attribute-injection
vectors.

## 4. Content-Security-Policy

The CSP header is emitted by the shared middleware in `CmsMiddlewarePipeline` and
is host-configurable through the `"Csp"` section.

### `CspOptions`

| Key | Type | Default | Description |
|---|---|---|---|
| `Csp:Enabled` | `bool` | `true` | Emit the header at all |
| `Csp:ReportOnly` | `bool` | `false` | Emit `Content-Security-Policy-Report-Only` instead — monitor without enforcing |
| `Csp:Directives` | `Dictionary<string,string>` | `{}` | Per-directive overrides merged over the CMS defaults |
| `Csp:FormActionSources` | `List<string>` | `[]` | Sources appended to the default `form-action 'self'`; the CMS adds each configured external login provider's origin |

### CMS defaults

`CspPolicyBuilder.Defaults`, in emission order:

| Directive | Value |
|---|---|
| `default-src` | `'self'` |
| `script-src` | `'self' https://cdn.ckeditor.com/ckeditor5/46.1.1/` (`CspPolicyBuilder.CkEditorScriptSource`) |
| `style-src` | `'self' 'unsafe-inline' https://cdn.ckeditor.com` |
| `img-src` | `'self' data: https://cdn.ckeditor.com` |
| `font-src` | `'self'` |
| `connect-src` | `'self' https://proxy-event.ckeditor.com` (`CspPolicyBuilder.CkEditorLicenseEndpoint`: CKEditor's license validation) |
| `object-src` | `'none'` |
| `base-uri` | `'self'` |
| `frame-ancestors` | `'none'` |
| `form-action` | `'self'` + `FormActionSources` |

These are chosen so the admin UI works with zero configuration: CKEditor comes from its CDN. Bulma and
Font Awesome are served locally (`~/_content/WebWayCMS.Accounts/css/bulma.min.css` and
`…/lib/font-awesome/css/all.min.css`), so they need no CDN allowance and send no visitor's IP address to a third
party. A host page that loads a stylesheet or font from another CDN (cdnjs, Google Fonts, …) must allow it through
`Csp:Directives`, repeating the default sources it still needs. Scripts from the CKEditor CDN are limited to the pinned release path, so no other
(older, possibly vulnerable) script on that host can run.

**`form-action`.** Forms may only post to the site. A sign-in with an external provider posts to the site,
which redirects the browser to the provider, and browsers check that redirect against `form-action`, so
each sign-in package adds its provider's origin, when the provider is **configured**, to
`Csp:FormActionSources`
(`https://accounts.google.com`, `https://login.microsoftonline.com`, `https://github.com`). A host
`Directives["form-action"]` replaces the whole directive, those sources included.

**Framing exceptions.** Responses under `/_preview` (`PreviewConstants.PathPrefix`, the draft preview, for who
may view the draft) use `CspPolicyBuilder.BuildForPreview`; reference-picker modal forms
(`/wadmin/*?modal=1`) use `CspPolicyBuilder.BuildForModal`. Both are identical to the default policy
except `frame-ancestors` is `'self'`, and both send `X-Frame-Options: SAMEORIGIN` — so the page zone
editor can embed a preview, and an entity picker can embed the target's create/edit form, in an iframe.
A host-supplied `frame-ancestors` directive still wins. The policy strings are built once at startup.
Every other path keeps `'none'` / `DENY`.

**`script-src` deliberately allows no `'unsafe-inline'`.** Keep admin scripts in files, never in
inline `<script>` blocks. This is why the CKEditor license key reaches the browser through a
`<meta name="ckeditor-license-key">` tag that `admin.js` reads, rather than an inline assignment.

**Accepted limitation: `style-src` allows `'unsafe-inline'`.** CKEditor sets `style` attributes at runtime and views use inline
ones, and a nonce can't cover attributes. What is left is that injected markup could restyle a page; it can't run a script. Every
stored rich-text value is sanitized on the server (§1), which is what keeps such markup out.

### Merge semantics

`CspPolicyBuilder.Build(options)`:
- returns `""` when `Enabled` is false, and the middleware then emits no header at all
- starts from the defaults in order, then applies `Directives` over them
- a directive the host does not mention **keeps the CMS default**
- a directive set to an **empty or whitespace value is dropped** from the policy
- a directive the defaults do not contain is **appended** in the order the host declared it

```jsonc
"Csp": {
  "Directives": {
    "script-src": "'self' https://cdn.ckeditor.com/ckeditor5/46.1.1/ https://my-cdn.example",  // override
    "frame-ancestors": "",                                                   // drop
    "report-uri": "https://csp.example/report"                               // add
  }
}
```

The header name and value are computed **once at startup** from `IOptions<CspOptions>`, then written
on every response — changing configuration requires a restart. `CspPolicyBuilder` is pure logic and
unit-tested to the 100% gate; the header write itself lives in the pipeline.

---

## 5. Fixed Security Headers

Written on every response by the same middleware, unconditionally:

| Header | Value |
|---|---|
| `X-Content-Type-Options` | `nosniff` |
| `X-Frame-Options` | `DENY` (`SAMEORIGIN` under `/_preview` and `/wadmin/*?modal=1` — see the framing exceptions above) |
| `Referrer-Policy` | `strict-origin-when-cross-origin` |
| `Permissions-Policy` | `geolocation=(), microphone=(), camera=()` |

`UseHsts()` and `UseHttpsRedirection()` run before it — with only `UseSerilogRequestLogging()` in
between — so `Strict-Transport-Security` is present too.

---

## 6. Auth Endpoint Rate Limiting

`AuthRateLimiting` throttles the Identity endpoints that accept credentials or trigger emails, per
client IP **and per endpoint family**: by default **5 requests per 1-minute fixed window** per
`"{ip}|{matchedPrefix}"` partition, returning HTTP **429** over the limit. The budget is configurable
through the `AuthRateLimiting` section (`PermitLimit`, `WindowSeconds`; both ≥ 1 and capped
(`PermitLimit` ≤ 10 000, `WindowSeconds` ≤ 86 400), validated at startup);
keep the default on a public site. Partitioning by matched
prefix keeps an external-login round trip (four requests across four prefixes) from exhausting the
budget of a password login behind the same NAT egress IP. Every other path is explicitly unlimited.

Full details — limited paths (including `/Identity/Account/ResetPassword` and the anonymous
`/Identity/Account/PasskeyRequestOptions`), partitioning, and the `UseForwardedHeaders` interaction that
makes it correct behind a proxy — are in [Area 8](08-identity-auth.md#6-auth-endpoint-rate-limiting).

---

## 7. Authentication Cookie `SameSite`

The Identity application cookie is `HttpOnly`, `Secure=Always`, and `SameSite=Lax` (configured in
`CmsIdentityRegistration.ConfigureAuthorization`). It lasts `AuthCookie:LifetimeHours` (default 8 hours,
sliding unless `AuthCookie:SlidingExpiration` is false; see
[Area 8](08-identity-auth.md#5-password-policy-lockout-and-cookie-hardening)).

- **Why `Lax`, not `Strict`:** Chromium computes `SameSite` across the entire redirect chain. An OAuth
  sign-in begins at the provider, so the final navigation back to the app is treated cross-site;
  `Strict` would withhold the cookie and land the user apparently signed out until a manual refresh.
  `Lax` allows the cookie on top-level cross-site *navigations* (GET) so the OAuth return is signed in.
- **Why `Lax` is still safe here:** `Lax` still withholds the cookie on cross-site **POSTs**. That is
  what keeps the passkey minimal-API endpoints (`PasskeyAssertion`, etc.) safe from cross-site
  request forgery without antiforgery middleware — an attacker's cross-site `<form>` POST cannot carry
  the authenticated session cookie.

---

## 8. CKEditor License Key

The admin editor loads CKEditor 5 from `https://cdn.ckeditor.com/ckeditor5/46.1.1/` on every admin
page. Both the stylesheet and the UMD bundle carry Subresource
Integrity hashes (`integrity="sha384-…" crossorigin="anonymous"`; the CDN sends
`Access-Control-Allow-Origin: *`), so a changed file on the CDN fails closed instead of running in the
admin. Upgrading CKEditor means new hashes in `_LayoutAdmin.cshtml` and a new
`CspPolicyBuilder.CkEditorScriptSource`.

The license key is supplied by the **host** through `CKEditor:LicenseKey`. There is no options
class and no DI wiring: `_LayoutAdmin.cshtml` injects `IConfiguration` and emits

```html
<meta name="ckeditor-license-key" content="@Configuration["CKEditor:LicenseKey"]" />
```

which `WebWayCMS.Admin/wwwroot/js/admin.js` reads (falling back to
`window.__APP_CONFIG__.ckEditorLicenseKey`). Empty or missing ⇒ no editor: the CDN build has no
evaluation mode (`create()` throws `license-key-missing`), so rich-text fields stay plain textareas.
A licensed editor validates its key against `https://proxy-event.ckeditor.com`, which the default
`connect-src` admits (`CspPolicyBuilder.CkEditorLicenseEndpoint`).

The meta tag exists precisely so the key never needs an inline `<script>`, which would force
`'unsafe-inline'` into `script-src`. A CKEditor license key is a JWT that ships to the browser
regardless, so — unlike an MCP personal access token — it is not a server-side secret.

---

## 9. Checklist for a Production Host

- [ ] `ConnectionStrings:DefaultConnection` in user-secrets or environment, not `appsettings.json`
- [ ] `PublicUrl:BaseUrl` set to the site's public address (account-email links are built on it; outside
      Development the host starts without it only when the default site has its own or a host name); with a separate
      admin host name that the site doesn't declare, also `PublicUrl:AdminBaseUrl`
- [ ] `AdminUser:Password` in user-secrets or environment for the first boot only; remove it once the admin
      exists (a boot that finds the account logs a warning) and rotate the password
- [ ] `Mcp:Enabled` left `false` unless you genuinely need it; if enabled, give personal access tokens an
      expiry, revoke unused ones at `/wadmin/apitokens`, and restrict network access to the endpoint
- [ ] `ContentApi:Enabled` left `false` unless programs need it; the same advice for its tokens applies
- [ ] Before `ContentDelivery:Enabled`: it returns the published items of **every** content type to anyone. Opt your internal types and
      fields out, and list only the origins that need it ([Area 28](28-content-api.md#8-what-is-delivered))
- [ ] No `Mcp:SeedTokens` and no `Mcp:AllowSeedTokensOutsideDevelopment` on a real deployment
- [ ] Configure `Smtp:*` (host, credentials, from address) so account confirmation and password-reset
      emails are actually delivered; supply `Smtp:Password` via user-secrets/environment. Leaving
      `Smtp:Host` unset means confirmation links are only written to the log — useful in development,
      not in production.
- [ ] If enabling external login, supply `Authentication:{Google,Microsoft,GitHub}:ClientId`/`:ClientSecret`
      via user-secrets/environment; leave a provider's keys unset to keep it disabled
- [ ] For each enabled provider, register the production callback URL on the OAuth app itself —
      `https://yourhost.example/signin-google` / `/signin-microsoft` / `/signin-github`. The provider
      matches `redirect_uri` as an exact string and rejects the request before the browser returns, so
      a missing entry fails with nothing in the CMS logs. See
      [Area 8](08-identity-auth.md#redirect-uris-to-register-with-each-provider); each origin the app
      is reachable on (dev, integration host, production) needs its own entry, and
      `X-Forwarded-Proto` must reach the app or the generated `redirect_uri` will be `http://`.
- [ ] If enabling passkeys, set `Passkeys:ServerDomain` to the production host name (the app otherwise
      infers it from the request `Host` header, which is not trustworthy behind a proxy)
- [ ] Review `Csp:Directives` for any CDN or analytics host your branding adds; validate with
      `Csp:ReportOnly` first, then enforce
- [ ] Choose the sign-in lifetime (`AuthCookie:LifetimeHours`, default 8; `AuthCookie:SlidingExpiration`,
      default true) — shorter for shared or high-privilege machines
- [ ] Serve over HTTPS — the auth cookie is `Secure=Always` and will not be sent otherwise, and
      WebAuthn passkey operations only work over a secure context
- [ ] If terminating TLS at a proxy, configure which proxies are trusted (see
      [Forwarded headers](#forwarded-headers) below) and confirm `X-Forwarded-For` / `X-Forwarded-Proto`
      reach the app, or rate limiting will partition every request onto the proxy's IP
- [ ] Declare the site's host names in its seed file and set `Sites:UnknownHost=NotFound`, so a name someone else points at the
      server shows nothing. Behind a proxy, pass the original `Host` through (`X-Forwarded-Host` is not read). A `Public`
      host name hides the admin paths but is not access control: see [Area 19](19-sites.md#3-the-site-of-a-request)
- [ ] With tenants that have a database of their own: set `DataProtection:Certificates` on every host that uses the main database
      (a host refuses to start without it), keep a copy of the certificate apart from the database backups, and give each tenant's
      database its own user — see [Area 19](19-sites.md#10-tenants)
- [ ] Limit an API token to the sites it is for
- [ ] Consider running the public host in rendering-only mode, isolated when it serves one tenant — see
      [Area 11](11-deployment-modes.md)

### Forwarded headers

`X-Forwarded-For` / `X-Forwarded-Proto` are honoured only from trusted proxies
(`CmsHttpInfrastructureRegistration.ConfigureForwardedHeaders`). The default is the framework's
**loopback-only** list, so a client cannot spoof its IP (and dodge the per-IP rate limits) or scheme.
A host behind a proxy on another machine or container must opt in, from the `"ForwardedHeaders"`
config section:

| Key | Effect |
|---|---|
| `KnownProxies` | Array of proxy IP addresses; replaces the loopback default |
| `KnownIPNetworks` | Array of CIDR ranges (e.g. `10.0.0.0/24`); replaces the loopback default |
| `TrustAllProxies` | `true` accepts the headers from **any** source. Only safe when nothing but the proxy can reach the app |

**Upgrading:** earlier versions trusted every source. A deployment behind a remote proxy that sets
none of these keys now ignores the proxy's headers — `UseHttpsRedirection` sees `http` (redirect
loops), OAuth `redirect_uri`s are generated as `http://`, and every client shares the proxy's
rate-limit bucket. A proxy running in its own container with no fixed address (e.g. nginx under docker compose) is the
case for `ForwardedHeaders__TrustAllProxies=true`, provided the app's port is exposed only on the
container network.

### Passkey trust posture

Passkey sign-in verifies the authenticator's assertion against the stored credential (a signed
challenge), so it does not trust the client. However, **attestation statements are not validated** by
default (Identity's `IdentityPasskeyOptions.VerifyAttestationStatement` is null). This means the app
does not cryptographically prove *which* authenticator produced the credential — the same trust
posture as the OAuth providers in [Area 8](08-identity-auth.md#8-external-login-google--microsoft--github),
and acceptable for this app's threat model, but worth noting explicitly as a documented Identity
limitation rather than an oversight.

Personal-data erasure and the content redaction action are described in the [GDPR operator guide](../gdpr-guide.md).
