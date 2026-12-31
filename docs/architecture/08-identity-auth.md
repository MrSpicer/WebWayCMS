# Area 8: Identity & Authentication

**Namespaces:**
- `WebWayCMS.Data.DbContexts` — `AccountsDbContext`
- `WebWayCMS.Identity` — `SmtpEmailSender`, `SmtpOptions`, and `GoogleAuthOptions`, `MicrosoftAuthOptions`, `GitHubAuthOptions`, each in its own sign-in package
- `WebWayCMS.Areas.Identity` — scaffolded ASP.NET Identity Razor Pages
- `WebWayCMS` — `AuthRateLimiting`; `WebWayCMS.Startup` — `CmsIdentityRegistration`, `CmsIdentitySeeder`, `CmsPasskeyEndpoints`

All in the `WebWayCMS.Accounts` package unless noted. A host without it has no sign-in, no account pages and no
authentication scheme.

**Depends on:** ASP.NET Identity, EF Core (`AccountsDbContext`), ASP.NET Core rate limiting
**Consumed by:** The permission rules ([Area 24](24-permissions.md)), which read the request's role claims; `CmsIdentitySeeder` for seeding

> Roles and the admin user are seeded only by `UseWebWayCmsAdmin`. A rendering-only host with the Accounts package still has
> Identity wired up (login, cookies, lockout, rate limiting) but seeds no roles and no admin user.

---

## 1. Role Model

Three roles are seeded at startup. What a role may do is not built in: it is the permission rules that name it
([Area 24](24-permissions.md)), and the CMS starts with these default rules:

| Role | Starts with |
|------|-------------|
| `Admin` | Every permission (`*`) |
| `Editor` | `admin.use`, and view, create, edit, publish, unpublish, restore, move, submit and restore deleted on every content type except the registry types (content types, widgets, page types, form components, CMS routes), which are denied; not delete, delete for good, approve, reject, redact or the named permissions for users, roles, settings, logs, MCP and emptying the recycle bin |
| `User` | Nothing beyond what `Everyone` and `Signed-in users` hold (viewing published content) |

**A role is granted somewhere** (`SiteGrants`, `SiteGrantDTO`): on one **site**, on every site of a **tenant**, or
**system**-wide. `SiteRoleClaimsTransformation` replaces the role claims of every request's principal, cookie or API token,
with the roles granted for the request's site, so the checks below always mean "on this site". Work outside a request
(scheduled publishing) goes through the same transformation in `IdentityUserPrincipalSource`.

| Who | May |
|---|---|
| **Site Admin** (Admin granted on the site or its tenant) | administer that site, its users and its settings |
| **System Admin** (Admin granted system-wide) | administer every site, the tenants and sites themselves, and tenant-wide and system grants |

Identity's own role memberships (`AspNetUserRoles`) are global, and an **Admin membership means system Admin**. Never add one
for a site's Admin: user management stores it only for work that belongs to no site.

No code checks a role by name (a test fails on `IsInRole`, `[Authorize(Roles = …)]` or `RequireRole` in a CMS package):
a screen or tool requires a permission, and the rules decide who holds it on the request's site.

---

## 2. Checking permissions

- A controller, action or Razor page: `[RequirePermission("users.manage")]` (a signed-in user holding the permission on the
  current site; `PermissionPolicyProvider` builds the policy, `PermissionAuthorizationHandler` asks `IPermissionService`).
- A view component or other code: `IPermissionService.CheckAsync(PermissionSubject.From(user), new PermissionRequest(key))`;
  widgets use `WidgetViewComponent.IsAllowedAsync(key)`.
- One content item: `IItemPermissions.AllowsAsync(user, permission, nodeId)` (looks up its type, creator, state and parents).
- A content write: the lifecycle gate, which every write already runs through.

See [Area 24](24-permissions.md).

---

## 3. Email Sending (`SmtpEmailSender`)

`CmsIdentityRegistration.ConfigureEmailSender` registers a single `IEmailSender`:

```csharp
services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));

// SmtpEmailSender is registered unconditionally: an unconfigured SMTP host is only an error
// when a send is actually attempted, and the sender throws naming the missing key then.
// AddDefaultIdentity seeds a NoOpEmailSender IEmailSender before this runs, so TryAdd* alone
// would be a no-op. Replace that framework default with the real sender, but leave a
// host-registered IEmailSender untouched (a host that registers its own sender keeps it).
var existing = services.FirstOrDefault(d => d.ServiceType == typeof(IEmailSender));
if (existing is null || existing.ImplementationType == typeof(NoOpEmailSender))
    services.Replace(ServiceDescriptor.Singleton(typeof(IEmailSender), typeof(SmtpEmailSender)));
```

- **`SmtpEmailSender`** is a real sender built on the BCL's `System.Net.Mail.SmtpClient` — no third-party
  package. It reads the `Smtp` section and, when `SendEmailAsync` is called, builds an HTML
  `MailMessage` and delivers it over SMTP. It is registered unconditionally and throws an
  `InvalidOperationException` naming the missing key if `Smtp:Host` **or** `Smtp:FromAddress` is empty at
  send time — an unconfigured host is not an error until a send is attempted, and a failed send is never
  faked into the log.

**Host precedence:** `AddDefaultIdentity` itself registers a `NoOpEmailSender` `IEmailSender`; the CMS
replaces that default with the sender chosen above, but leaves a host that has already registered its
own `IEmailSender` untouched — the CMS never overrides an explicit host registration.

**Config keys (`Smtp` section):**

| Key | Type | Default | Description |
|---|---|---|---|
| `Smtp:Host` | `string` | — | SMTP server host. Blank ⇒ a send attempt throws. |
| `Smtp:Port` | `int` | `587` | SMTP server port (submission over TLS). |
| `Smtp:EnableSsl` | `bool` | `true` | Use TLS (STARTTLS/SMTPS). |
| `Smtp:UserName` | `string` | — | Optional user name for authenticated relays. |
| `Smtp:Password` | `string` | — | Optional password; supply via user-secrets/env. |
| `Smtp:FromAddress` | `string` | — | From address on outgoing mail. Required when `Smtp:Host` is set. |
| `Smtp:FromName` | `string` | — | Optional from display name. |

Because `SignIn.RequireConfirmedAccount = true`, a host **must** configure `Smtp` (or a mail catcher
like smtp4dev in development) for registration confirmation and password-reset emails to actually
be delivered — otherwise the send fails (logged, never faked) and an Admin confirms the account
through user management.

**General email sending:** `IEmailSender` is also the CMS's general email API — a host site (or CMS
code) that needs to send mail injects `IEmailSender` and gets the same configured sender; there is no
separate email service.

**Send failures never break an account page:** the scaffolded `Register`, `ExternalLogin`,
`ForgotPassword` and `ResendEmailConfirmation` pages send through
`EmailSenderExtensions.TrySendEmailAsync` (`WebWayCMS.Identity`), which catches any exception and logs
an error with the subject, the thrown error, and the account id when the caller knows it — never the
recipient, which is personal data, or the body, which carries the token. An unreachable or
misconfigured SMTP server therefore still lands the user on `RegisterConfirmation` /
`ForgotPasswordConfirmation` (or the Resend page's usual "Verification email sent" message, which is the
same whether or not the account exists); the user retries with Resend / Forgot password once mail works.
Both pages treat a **soft-deleted** user as absent (`IUserAdminService.IsDeletedAsync`): the same answer, no
email.

**Link origin (`PublicUrl:AdminBaseUrl`, `PublicUrl:BaseUrl`):** every link an account email carries (invitation, confirm email, password
reset — from the `Register`, `ExternalLogin`, `ForgotPassword` and `ResendEmailConfirmation` pages and from
`UserAccountLinks` for admin/MCP-sent mail) is built by `IPublicUrlBuilder` (`WebWayCMS.Core/Hosting`) on the
configured address, never on the request's `Host` header. The `Host` header is chosen by the client:
built from it, an anonymous `POST ForgotPassword` with `Host: attacker.example` would mail the victim a valid
reset token on a link to the attacker's site. The address is `PublicUrl:AdminBaseUrl`, else the site's host name for the
admin when its names are split, else `PublicUrl:BaseUrl`, else its primary host name; a site can have its own values
([Area 19](19-sites.md#settings-of-a-site)). A value is an absolute http(s) URL, optional base path, no
query/fragment/user info (`ValidateOnStart`). Outside Development a host whose default site has none of these does not start
(`PublicUrlCheck`), and a link that has no address fails instead of using the request; a page then gets a relative canonical
link. In Development the request's origin is used. The pages pass `Url.Page(...)` (relative, with `PathBase`) to
`AbsoluteForAdminFromRequestPath`, which swaps the `PathBase` for the base URL.

**Integration host:** `WebWayCMS.TestHost`'s compose stack runs an smtp4dev mail catcher (UI + REST API
on `http://localhost:45852`) and points `Smtp:*` at it; the Playwright `account.write.spec.ts` walks
register → confirm → login, unconfirmed login, resend confirmation, and forgot → reset password by
reading the mail through the smtp4dev API.

---

## 4. Admin User Seeding

`CmsIdentitySeeder` (the "Roles and first admin" boot step, admin mode) is idempotent:

1. Creates roles `Admin`, `Editor`, `User` if they do not exist
2. Reads `AdminUser:Email` and `AdminUser:Password` from configuration (user-secrets in development)
3. Creates the admin user with `EmailConfirmed = true` and makes it a system Admin, **only when the
   email is not already registered**

An existing account is never touched: removing its Admin role, or deleting it, is not undone at the next
restart, so the configuration entry can't serve as a standing way back into Admin. A boot that finds the
account logs a warning that `AdminUser:Password` is still configured and should be removed.

A failed create stops the seeding and fails startup (with `throwOnError`, the admin default) with an
`InvalidOperationException` that names the email and Identity's errors, usually a password that fails the
policy. A failed Admin role grant removes the just-created account first so the next boot retries, so no
partial admin account is left behind.

**Required secrets:**
```
AdminUser:Email     = admin@example.com
AdminUser:Password  = (must meet password policy)
```

If either secret is missing, seeding is skipped with a warning logged. The application still starts; you must seed manually or provide the secrets.

Seeding is skipped entirely if `WEBWAYCMS_SKIP_ROLESEED=true`.

---

## 5. Password Policy, Lockout, and Cookie Hardening

All configured in `CmsIdentityRegistration.ConfigureAuthorization`:

```csharp
services.AddDefaultIdentity<IdentityUser>(identityOptions =>
{
    identityOptions.SignIn.RequireConfirmedEmail = true;
    identityOptions.SignIn.RequireConfirmedAccount = true;

    identityOptions.Password.RequireDigit = true;
    identityOptions.Password.RequireLowercase = true;
    identityOptions.Password.RequireNonAlphanumeric = true;
    identityOptions.Password.RequireUppercase = true;
    identityOptions.Password.RequiredLength = 12;

    identityOptions.User.RequireUniqueEmail = true;

    // Schema version 3 adds the AspNetUserPasskeys table (passkey/WebAuthn support).
    identityOptions.Stores.SchemaVersion = IdentitySchemaVersions.Version3;

    identityOptions.Lockout.AllowedForNewUsers = true;
    identityOptions.Lockout.MaxFailedAccessAttempts = 5;
    identityOptions.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AccountsDbContext>();

services.ConfigureApplicationCookie(cookieOptions =>
{
    cookieOptions.Cookie.HttpOnly = true;
    cookieOptions.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    cookieOptions.Cookie.SameSite = SameSiteMode.Lax;
});
```

- **Passwords** — minimum 12 characters; requires digits, lower, upper, and a non-alphanumeric character.
- **Unique email** — `RequireUniqueEmail = true` rejects a second account registering an email that is
  already in use.
- **Email confirmation** — `RequireConfirmedEmail = true` **and** `RequireConfirmedAccount = true` are both
  set. They are the same predicate (the default `IUserConfirmation<IdentityUser>` checks
  `IsEmailConfirmedAsync`), but setting both is what makes the scaffolded `Register` / `ExternalLogin`
  pages' `RequireConfirmedAccount` gates actually block an unconfirmed user. This is bypassed for the
  seeded admin user (`EmailConfirmed = true` is set directly on the seeded user entity).
- **Lockout** — 5 failed attempts locks the account for 15 minutes, including brand-new users.
- **Auth cookie** — `HttpOnly` (no JS access), `Secure` always (never sent over plain HTTP), and
  `SameSite=Lax` (sent on top-level cross-site navigations — required for OAuth redirect chains — but
  withheld on cross-site POSTs; see [Area 13](13-security.md)). Its lifetime is configurable (below).

**Auth cookie lifetime (`AuthCookie` section, `AuthCookieOptions`):**

| Key | Type | Default | Description |
|---|---|---|---|
| `AuthCookie:LifetimeHours` | `int` | `8` | How long a sign-in stays valid: the authentication ticket's lifetime, and the cookie's expiry when "Remember me" is ticked (otherwise it is a browser-session cookie). 1–720. |
| `AuthCookie:SlidingExpiration` | `bool` | `true` | When true, a request past the halfway point renews the cookie, so the lifetime is an idle timeout; when false, the user signs in again `LifetimeHours` after signing in. |

`LifetimeHours` is validated at startup (`ValidateOnStart`), so a value outside 1–720 stops the host from
booting. Independently of the lifetime, the security stamp is re-validated every 30 minutes, so a lock,
sign-out-everywhere or role change reaches an existing session within that interval.

### Data Protection key ring

Auth cookies, antiforgery tokens, TempData and the Identity token providers (invitation — `InvitationTokenProvider`
is a `DataProtectorTokenProvider` — password reset, email confirmation, email change) are all protected with the
ASP.NET Core Data Protection key ring. `CmsDataProtectionRegistration` (both modes) persists that ring to the CMS
database (`DataProtectionKeys`, via `CmsKeyRepository`) under one application name, so:

- a redeploy or container rebuild keeps everyone signed in, and emailed links stay valid;
- the admin host and a rendering-only host (and any number of instances of either) accept each other's cookies and
  tokens.

An isolated host uses the key ring of the tenant it serves instead ([Area 19 §11](19-sites.md#11-isolated-hosts)).

| Key | Type | Default | Description |
|---|---|---|---|
| `DataProtection:ApplicationName` | `string` | `WebWayCMS` | The application discriminator. Hosts that must share cookies use the same name; two sites on one database that must not trust each other's cookies use different names. Must not be empty (`ValidateOnStart`). |
| `DataProtection:PersistToDatabase` | `bool` | `true` | When false the CMS configures nothing and the framework default (a per-machine key directory) applies, unless the host configures its own key storage. |

| `DataProtection:Certificates` | list of `{ Path, Password }` | *(none)* | PKCS #12 (`.pfx`) files with an RSA private key. The first encrypts the keys, all of them decrypt. |

Without a certificate the keys are stored **unencrypted** (the framework logs "No XML encryptor configured" at first key
creation), as with the file-system default on Linux, so database access implies the ability to forge cookies.

**An installation with tenants must encrypt them**, outside Development: the keys protect the tenants' connection strings, which are in the same
database ([Area 19](19-sites.md#the-key-ring-must-be-encrypted)).

```bash
openssl req -x509 -newkey rsa:2048 -nodes -days 3650 -subj "/CN=WebWayCMS keys" -keyout key.pem -out cert.pem
openssl pkcs12 -export -inkey key.pem -in cert.pem -out key-ring.pfx
```

- Put the same file on **every** host that uses the main database, before any of them starts with it. A host without it can't
  read the keys: it rejects the others' cookies and can't open a tenant's database.
- Keep a backup of it apart from the database backups. If it is lost, everyone signs in again and every tenant's connection string
  and secret setting must be entered again.
- The keys already stored are encrypted at the next boot of a host that prepares databases.
- To replace a certificate, put the new one first and keep the old one in the list for as long as a key it encrypted is stored.

A host can call `services.AddDataProtection().ProtectKeysWith…(…)` itself instead, after `AddWebWayCms*`. The table belongs to the CMS: host migration contexts
(`CmsExtensionDbContext`) exclude it like the other CMS and Identity tables.

---

## 6. Auth Endpoint Rate Limiting

`AuthRateLimiting` throttles the credential-accepting and email-triggering Identity endpoints per
client IP **and per endpoint family**, to slow credential brute force and password-reset email flooding.

- **Limit:** `AuthRateLimitOptions.PermitLimit` (default **5**) requests per `WindowSeconds` (default
  **60**), fixed window, partitioned on
  `"{RemoteIpAddress}|{matchedPrefix}"` (`"unknown"` for the IP when unavailable). Each limited path is
  its own bucket, so one endpoint family's traffic never exhausts another's budget.
- **Limited paths** (prefix match, case-insensitive): `/Identity/Account/Login`,
  `/Identity/Account/LoginWith2fa`, `/Identity/Account/LoginWithRecoveryCode`,
  `/Identity/Account/Register`, `/Identity/Account/ForgotPassword`, `/Identity/Account/ResetPassword`,
  `/Identity/Account/ResendEmailConfirmation`, `/Identity/Account/AcceptInvitation`,
  `/Identity/Account/ExternalLogin`, `/Identity/Account/PasskeyAssertion`, `/Identity/Account/PasskeyRequestOptions`,
  `/Identity/Account/Manage/EnableAuthenticator`, `/Identity/Account/Manage/TwoFactorAuthentication`
  — the second-factor endpoints are limited because `LoginWith2fa`/`LoginWithRecoveryCode` are an
  **anonymous** code-verification gate at the end of every sign-in flow (password, external, passkey),
  and the Manage endpoints verify authenticator codes during setup. Segment-boundary matching keeps
  them distinct buckets from `/Login` (`LoginWith2fa` does not start a `/Login` segment).
- **Everything else** gets `RateLimitPartition.GetNoLimiter("unlimited")` — no throttling
- **Over the limit** returns HTTP **429**

`MatchLimitedPath(path)` returns the matched prefix (or `null`); `IsRateLimitedPath` is
`MatchLimitedPath(path) is not null`. A single external sign-up costs four requests (Login GET →
ExternalLogin POST → callback GET → confirmation POST); because those span distinct prefixes, a retry or
a second user behind the same NAT egress IP does not 429 an unrelated login.

**Configuration (`AuthRateLimiting` section, `AuthRateLimitOptions`):**

| Key | Type | Default | Description |
|---|---|---|---|
| `AuthRateLimiting:PermitLimit` | `int` | `5` | Requests allowed per window, per client IP and endpoint family. |
| `AuthRateLimiting:WindowSeconds` | `int` | `60` | Length of the fixed window. |

Both must be at least 1 — the options are validated at startup (`ValidateOnStart`), so a bad value stops
the host from booting. There is no off switch. The integration host raises `PermitLimit` to 100 because
its Playwright suite drives several account flows from one IP.

Wired by `ConfigureRateLimiting` (binds `AuthRateLimitOptions`, then configures `RateLimiterOptions` with
`GlobalLimiter = PartitionedRateLimiter.Create(ctx => AuthRateLimiting.GetPartition(ctx, options))`)
and activated by `UseRateLimiter()` in the shared middleware pipeline, immediately after
`UseRouting()`. The path matching and partition selection are pure static methods so they can be
unit-tested without a server.

Because the partition key is the connection's remote IP, `UseForwardedHeaders()` running first in
the pipeline is what makes this correct behind a reverse proxy.

---

## 7. Identity UI Area

`AddDefaultUI()` in `ServiceCollectionExtensions` embeds ASP.NET Identity's default Razor Pages. The CMS ships scaffolded versions of the most commonly customized pages:

```
Areas/Identity/Pages/Account/
    Login.cshtml.cs
    Logout.cshtml.cs
    Register.cshtml.cs
    ForgotPassword.cshtml.cs
    ForgotPasswordConfirmation.cshtml.cs
    ConfirmEmail.cshtml.cs
    ResetPassword.cshtml.cs
    ResetPasswordConfirmation.cshtml.cs
    ResendEmailConfirmation.cshtml.cs
    RegisterConfirmation.cshtml.cs
    AcceptInvitation.cshtml.cs   (WebWayCMS addition: an Admin's invitation link, §12)
    ExternalLogin.cshtml.cs
    Manage/
        Index.cshtml.cs
        ChangePassword.cshtml.cs
        SetPassword.cshtml.cs
        DeletePersonalData.cshtml.cs
        DownloadPersonalData.cshtml.cs
        PersonalData.cshtml.cs
        ExternalLogins.cshtml.cs
        TwoFactorAuthentication.cshtml.cs
        EnableAuthenticator.cshtml.cs
        GenerateRecoveryCodes.cshtml.cs
        ShowRecoveryCodes.cshtml.cs
        Disable2fa.cshtml.cs
        ResetAuthenticator.cshtml.cs
        Passkeys.cshtml.cs
        ApiTokens.cshtml.cs   (WebWayCMS addition: personal access tokens)
        ManageNavPages.cs
```

`RegisterConfirmation` (where `Register` and `ExternalLogin` send a user who still has to confirm) is a
WebWayCMS replacement for the Identity UI default: it only says "Please check your email to confirm your
account" with a Resend link. The default page looked the user up from its `email` query value — answering
"Unable to load user" for an unknown address — and could show the raw confirmation link; this one does
neither.

These pages live in **`WebWayCMS.Accounts`**, are compiled into that assembly, and are served via `CompiledRazorAssemblyPart`. With the package, both bootstrap modes ship login and account management. To customize them in the Web project, scaffold the specific page(s) into `MySite/Areas/Identity/Pages/` — Web project views take precedence over CMS library views.

---

## 8. External Login (Google / Microsoft / GitHub)

Three OAuth providers can be enabled. Each is a package of its own (`WebWayCMS.Accounts.Google`, `.Microsoft`, `.GitHub`;
the metapackage has all three), gated on its own configuration:

| Provider | Built on | Config section |
|---|---|---|
| Google | `Microsoft.AspNetCore.Authentication.Google` | `Authentication:Google` |
| Microsoft Account | `Microsoft.AspNetCore.Authentication.MicrosoftAccount` | `Authentication:Microsoft` |
| GitHub | `AspNet.Security.OAuth.GitHub` (aspnet-contrib) | `Authentication:GitHub` |

Each section has `ClientId` and `ClientSecret` keys, supplied via user-secrets/environment and never
committed. Each package's module binds its section to its options class
and calls `.AddGoogle()`/`.AddMicrosoftAccount()`/`.AddGitHub()` **only when that provider's
`ClientId` and `ClientSecret` are both non-empty**. A host that omits a provider's keys simply gets no
button for it — the `Login`/`Register`/`ExternalLogins` UI already degrades gracefully to "no external
services configured" (or hides the link) with zero providers registered.

### Redirect URIs to register with each provider

Configuring `ClientId`/`ClientSecret` is only half the setup. Each OAuth handler owns a
**`CallbackPath`** — the local route the provider sends the browser back to with the authorization
code — and every provider refuses to issue a code unless that exact URL is pre-registered on the OAuth
app. `ConfigureExternalLogins` sets only the client credentials, so the handler defaults apply:

| Provider | Callback path | Where to register it |
|---|---|---|
| Google | `/signin-google` | Cloud Console → APIs & Services → Credentials → OAuth 2.0 Client ID → **Authorized redirect URIs** |
| Microsoft Account | `/signin-microsoft` | Azure Portal → Entra ID → App registrations → Authentication → Web → **Redirect URIs** |
| GitHub | `/signin-github` | Settings → Developer settings → OAuth Apps → **Authorization callback URL** |

These routes are **not** declared anywhere in this codebase — no controller, no Razor page, no
`MapPost`. `UseAuthentication()` (`CmsMiddlewarePipeline.cs`) runs ahead of `UseRouting()` and the
remote handler intercepts its own `CallbackPath` before endpoint matching, so `CMSRouteTransformer`'s
`{**slug}` catch-all never sees them.

At challenge time ASP.NET Core builds the `redirect_uri` parameter from the **current request's scheme
and host** plus that path, and the provider compares it against its registered list as an exact string
— scheme, host, port, path, and trailing slash all count. A mismatch fails at the provider *before the
browser ever returns*, so nothing in the CMS logs it: Google shows `Error 400: redirect_uri_mismatch`,
GitHub shows "The redirect_uri MUST match the registered callback URL". That is the anti-hijacking
control in OAuth — without it, anyone holding the (public) `ClientId` could point an authorization
request at their own server and harvest codes issued for this app.

Because the URI is derived per-request, **each origin the app is reachable on needs its own entry**:

| Origin | Register |
|---|---|
| Dev server (`https://localhost:7046/`) | `https://localhost:7046/signin-google` |
| Integration host (`scripts/StartIntegrationHost.sh`, `http://localhost:45847`) | `http://localhost:45847/signin-google` |
| Production | `https://yourhost.example/signin-google` |

Plain `http` works for the integration host only because all three providers make an explicit
exception for `localhost`. One OAuth app can hold several redirect URIs, so dev and production can
coexist — though separate apps per environment keeps a leaked dev secret away from production.

Behind a TLS-terminating proxy this is where `UseForwardedHeaders` matters: if `X-Forwarded-Proto`
does not reach the app it will build an `http://` `redirect_uri` and the provider will reject it.

### Enabling a provider locally

`WebWayCMS.TestHost/appsettings.json` is git-tracked, so use user-secrets rather than adding the keys
to that file:

```bash
cd WebWayCMS.TestHost
dotnet user-secrets set "Authentication:Google:ClientId"     "<id>"
dotnet user-secrets set "Authentication:Google:ClientSecret" "<secret>"
```

With no keys set, the `Login` page renders "There are no external authentication services configured"
— note that a **misspelled config key is indistinguishable from an intentionally disabled provider**,
since `ConfigureExternalLogins` skips silently.

### Sign-in round trip

The sign-in round trip is the standard scaffolded callback page, `Account/ExternalLogin.cshtml.cs`:
`OnPost` challenges the provider, `OnGetCallback` signs an existing user in via
`ExternalLoginSignInAsync`, and `OnPostConfirmation` creates a new `IdentityUser`, links the login
(`AddLoginAsync`), and sends a confirmation email.

`OnGetCallbackAsync` handles the full sign-in result surface rather than falling through to the
create-account form for non-`Succeeded` results:

- **`Succeeded`** → `LocalRedirect` to the return URL.
- **`RequiresTwoFactor`** → redirect to `LoginWith2fa` (`bypassTwoFactor: false`, so a 2FA-enrolled user
  is challenged on external sign-in just like password sign-in).
- **`IsLockedOut`** → `Lockout`.
- **`IsNotAllowed`** (unconfirmed email) → redirect to `Login` with an `ErrorMessage` pointing at
  *Resend email confirmation*, instead of dead-ending on the create-account form (whose `CreateAsync`
  would fail `DuplicateEmail`).

---

## 9. Two-Factor Authentication (self-service opt-in)

TOTP authenticator support is built into `Microsoft.AspNetCore.Identity` (no extra package). The
`TwoFactorAuthentication` Manage page links to the now-scaffolded sub-pages:

- `EnableAuthenticator` — generates/resets the authenticator key + `otpauth://` URI, verifies a TOTP
  code, enables 2FA, and hands off to `ShowRecoveryCodes`.
- `ShowRecoveryCodes` — display-only page that renders the recovery codes carried across the redirect
  in `[TempData]`.
- `GenerateRecoveryCodes` — regenerates a fresh set of 10 recovery codes.
- `Disable2fa` — `SetTwoFactorEnabledAsync(user, false)`.
- `ResetAuthenticator` — resets the authenticator key and forces re-enrollment.

Scope is self-service opt-in only: there is no enforcement of 2FA for Admin/Editor. Login's existing
`RequiresTwoFactor` branch still redirects to `LoginWith2fa`/`Lockout`, which are served by the
framework default UI.

The `EnableAuthenticator` page shows the shared key, the `otpauth://` URI (as a readonly input for
manual entry), **and a scannable QR code**. The QR code is generated server-side by `QRCoder`
(`SvgQRCode`, pure managed — no `System.Drawing`) and rendered as inline `<svg>`, which needs no CSP
change; the stock scaffold's `qrcode.min.js`/`qr.js` bundle is not used, so no inline `<script>` is
required.

---

## 10. Passkeys (WebAuthn)

Passkeys are supported by the `SignInManager`/`UserManager` passkey APIs added in .NET 10 Identity
(`Microsoft.AspNetCore.Identity` / `.EntityFrameworkCore` 10.0 — no extra package). Because
WebWayCMS is an MVC/Razor Pages app rather than the Blazor Web App template that ships this feature's
scaffolding, the endpoints and UI are hand-written against those framework-agnostic APIs.

**Storage.** The accounts registration sets `identityOptions.Stores.SchemaVersion =
IdentitySchemaVersions.Version3`, which is what maps the `AspNetUserPasskeys` table in `AccountsDbContext`.

**Endpoints** (minimal APIs in `WebWayCMS.Accounts/Startup/CmsPasskeyEndpoints.cs`, mapped by a
pipeline step in both modes):

| Endpoint | Auth | Purpose |
|---|---|---|
| `POST /Identity/Account/PasskeyCreationOptions` | `[Authorize]` | `MakePasskeyCreationOptionsAsync` → creation-options JSON |
| `POST /Identity/Account/PasskeyRegistration` | `[Authorize]` | `PerformPasskeyAttestationAsync` → `AddOrUpdatePasskeyAsync` (null transports stored as `[]`: Identity cannot read a null list back) |
| `POST /Identity/Account/PasskeyRequestOptions` | anonymous | `MakePasskeyRequestOptionsAsync` → request-options JSON |
| `POST /Identity/Account/PasskeyAssertion` | anonymous | `PasskeySignInAsync` → sign-in result |

`PasskeyAssertion` responds with the full result surface rather than a generic 400: `Ok` on success,
`Ok({ requiresTwoFactor = true })` when the user has 2FA enabled (the two-factor user-id cookie is
already issued by `PasskeySignInAsync`, so `passkeys.js` redirects to `LoginWith2fa`), and a
problem-details `title` for `IsLockedOut`/`IsNotAllowed`/generic failure. `PasskeyAssertion` and
`PasskeyRequestOptions` are rate-limited (they accept credentials / mint challenges); the other two are
`[Authorize]`-gated.

**UI.** `Manage/Passkeys.cshtml` lists `GetPasskeysAsync`, triggers the add flow through
`wwwroot/js/passkeys.js` (the `PublicKeyCredential.parseCreationOptionsFromJSON` /
`parseRequestOptionsFromJSON` + `toJSON` Safari polyfill from the Microsoft docs), and posts
rename/remove back to `OnPostRenameAsync`/`OnPostRemoveAsync`. `Login.cshtml` adds a "Sign in with a
passkey" button that runs the request-credential flow and posts the assertion to `PasskeyAssertion`.

**Config.** `Passkeys:ServerDomain` (bound to `IdentityPasskeyOptions`) may be set by a production
host to pin the expected RP domain; it is left unset for development (host-header inference is fine on
`https://localhost:7046/`).

---

## 11. Personal Access Tokens

A personal access token (`wwc_…`) lets a program act as the user who made it, with that user's current rights. The Accounts
module owns all of it: the `ApiTokens` and `ApiTokenSites` tables (hash only, FK to `AspNetUsers` with cascade delete),
`IApiTokenService`, the pages' rules, the personal data contributor and the authentication. It knows nothing of who takes
tokens. **An endpoint that takes tokens registers what for:**

```csharp
services.AddSingleton(new ApiTokenUse("mcp.use", "MCP") { Setup = McpTokenSetup.For });
```

- The account page opens for a user who holds **any** registered use's permission (policy `ApiTokenUseRequirement.PolicyName`), and so
  does its `_ManageNav` link (`AccountNavLink.AnyPermission`). With no use registered nobody sees it.
- A limited token always carries every use's permission, so a list never has to name them. Its user must hold them too: a check
  asks both.
- `Setup` returns a text to paste into a program, shown once with a new token.

**The page.** `Manage/ApiTokens.cshtml` (not scaffolded; a WebWayCMS page in the same area) issues and revokes the user's own
tokens. It 404s on a rendering-only host, where `IApiTokenService` is not registered.
A token is created with **Full access**, **Read only** or a picked list of permissions ([Area 24 §12](24-permissions.md#12-tokens-mcp-and-seeding));
the list of tokens shows each one's access.
A new token's plaintext is rendered straight from the create POST (never through TempData) with copy buttons
(`wwwroot/js/api-tokens.js`). Every user's tokens are at `/wadmin/apitokens` (`AdminApiTokensController`, Admin module).

**Schemes.** `ApiTokenAuthenticationHandler` (scheme `ApiToken`) reads the `Authorization` header. It is never a default scheme:
only an endpoint whose policy names it accepts a token, so a token cannot sign in to the admin. An endpoint of another kind derives from
it under its own scheme name, as MCP does (`McpToken`, [Area 12 §3](12-mcp-server.md#3-security-model)), and its calls can be told apart
by the identity's authentication type. A policy for tokens also adds `ApiTokenSiteRequirement` (the token's sites).
`ApiTokenFailureThrottle` counts failed tokens per client address over all of them.
A token stops working while its user is locked
out or has an unconfirmed email (the same rule as a cookie sign-in), so an admin email change suspends it until
the new address is confirmed.

An Admin of several sites can limit a token to some of them, when creating it or later in its row (`OnPostSitesAsync`). Only
sites they are an Admin of are offered; with none ticked it works on every site they can use. On any other site the token gets 403.

The tables have their own migrations context (`ApiTokensMigrationsDbContext`) with the history table `__EFMigrationsHistory_Mcp`.
Never rename it: the migrations would run again on a database that has the tables.

---

## 12. User Management (Users / User Roles widgets)

Admins list and manage users through two content-zone widgets on admin pages. The CMS seeds a ready-made
**Users** page at `/wadmin/users` (navbar "Users", the Users widget) and a **Roles** page at `/wadmin/roles`
(navbar "Roles", the User Roles widget), as entries in the module's JSON seed file
(`user-pages.contentseed.json` in `WebWayCMS.UserManagement`, see [Area 15](15-content-seeding.md) §11). The Users widget and its controller need
`users.manage`, the User Roles widget `roles.manage`: they render nothing for anyone else and on public pages. The Roles page also opens each
role's permission matrix and copies a role ([Area 24](24-permissions.md#11-permission-screens)).

**Storage.** The user type stays `IdentityUser`. CMS data about a user lives 1:1 in **`UserProfiles`**
(`UserProfileDTO`: `DisplayName`, `FirstName`, `LastName`, `LastLoginUtc`, `IsDeleted`/`DeletedUtc`/`DeletedBy`,
`InvitedUtc`/`InvitedBy`; FK to `AspNetUsers` with cascade delete). A user without a row has an empty profile.

**Layers.**

| Piece | Project | Role |
|---|---|---|
| `IUserAdminService` / `UserAdminService` | Data (`Services/Users`) | Identity `UserManager`/`RoleManager` + the profile rows: list (role / status filters, paging), detail, invite, update, roles, confirm, lock/unlock, sign-out-everywhere, reset 2FA, revoke tokens, remove passkeys / external logins, soft delete / restore / purge, role CRUD, `RecordLoginAsync`. One Serilog audit line per write (`User management: {Actor} {Action} {Target}`), with user ids only, never an email: after a purge nothing in it ties an id back to a person. |
| `IUserCredentialSource` | Data (`Services/Users`) | A feature's own way for a user to sign in (`ApiTokenCredentialSource`: API tokens). `UserAdminService` shows and revokes them through it, so it names no such feature. |
| `IUserPrincipalSource` | Core (`Users`) | Builds a user's principal for work that runs without a request (the scheduler), or null when the user may not act now. `IdentityUserPrincipalSource` answers from Identity. |
| `UserManagementGuards` | Data | Never leave no **active** Admin (a system Admin, not locked, not deleted); no self-destructive action (delete, lock, removing your own Admin role). |
| `IUserManagementModel` / `UserManagementModel` | Core (`Users`) | The service plus the account emails and password re-entry; returns one user-facing message. Used by the widget controller and the MCP tools. |
| `IUserAccountEmails` / `IUserAccountLinks` | Core | Invitation, confirmation, reset and "email changed" emails, sent through `TrySendEmailAsync` with the account id (a failed send is reported in the message and logged with the id, never thrown); links from the current request's origin. |
| `AdminUserManagementController` | Admin | `POST /wadmin/usermanagement/…` (one action per operation, antiforgery, local `returnUrl`, TempData flash). |
| `UsersViewComponent`, `UserRolesViewComponent` | Presentation (views in Admin) | The widgets. |
| `UserToolset` | Mcp | The MCP tools. |

**Status.** `UserStatus` is decided in order: **Deleted** (profile flag), **Locked** (`LockoutEnd` in the
future), **Unconfirmed**, **Active**. A user is shown as "Invited" while an invitation is pending: an
`InvitedUtc`, no password, and an unconfirmed email.

**Actions and rules.**
- **Invite:** creates a passwordless, unconfirmed user with the profile and roles (User preselected in the form)
  and emails a link to `/Identity/Account/AcceptInvitation`. That page sets the password and confirms the email
  in one step. The link uses its own token provider, `InvitationTokenProvider` ("Invitation" /
  "AcceptInvitation"), valid `UserManagement:InvitationLifetimeDays` days (default 7, 1–90, `ValidateOnStart`).
  It dies once a password is set, because that rotates the security stamp the token is bound to. A
  locked/deleted account or a bad link gets one generic message. If the password write succeeds but the
  email-confirm write fails, the page says so and points at the admin's Send-confirmation action (the admin
  Users screen can recover that state; resending the invitation cannot — the account has a password now).
  A soft-deleted user's email can't be invited ("restore it, or delete it permanently first").
- **Edit:** email (also the username; a change makes the email **unconfirmed**, sends a confirmation to the new
  address and a notice to the old), phone, profile names. For a user whose **invitation is pending**, an email
  change (it rotates the stamp, killing the old link) sends a **new invitation** instead, and no notice to the
  never-confirmed old address. An Admin can't change **their own** email here (`UserManagementGuards.SelfEmailChange`:
  "Use Account → Email", which keeps the old address until the new one is confirmed), and an email change is
  refused when it would take the last active Admin out of service (an unconfirmed account can't sign in).
- **Never leave no active Admin:** lock, delete, removing the Admin role and an email change are refused when
  the target is the only **active** system Admin — email **confirmed**, not locked, not deleted. `set_site_grants` follows
  the same rule. A site may be left without an Admin of its own: a system Admin can always add one. An
  invited (unconfirmed) Admin can't sign in under `RequireConfirmedAccount`, so it never counts. No self lock,
  delete, purge or Admin removal either.
- **An account is shared by every site.** A site Admin changes the account (email, profile, confirm, lock, sign-in methods,
  tokens, delete) only of a user whose every grant is on that site; for anyone else it takes a system Admin
  (`OutsideSiteMessage`). Otherwise a site Admin could take over the account of someone with more access.
- **The list, its role filter and the role counts** show the roles a user has on the current site. A membership counts only for a user who has no grant
  at all (an account from before the grants).
- **Set roles** decides which roles the user has on the current site, by granting them there. Taking away a role that comes
  from a tenant-wide or system grant removes that grant, so it ends on the other sites too, and needs a system Admin
  (`RolesOutsideSiteMessage`).
- **Lock** sets `LockoutEnd` to `UserAdminService.IndefiniteLockoutEnd` (9999-01-01, not `MaxValue`, which
  `timestamptz` can't hold) and rotates the stamp. **Unlock** clears it and the failed-attempt count.
- **Sign out everywhere**, **Lock**, **Delete** and role changes take effect when the cookie's security stamp
  is next validated (the framework default, every 30 minutes).
- **Delete** is soft: it flags the profile, locks the account, rotates the stamp and revokes API tokens. The user
  is hidden from the list unless filtered by status Deleted. **Restore** undoes it. **Delete permanently**
  (purge) is offered only for a soft-deleted user: `UserManager.DeleteAsync` removes roles, logins, passkeys,
  tokens and profile, and frees the email. Content keeps its `CreatedBy` Guid. A soft-deleted user refuses
  every other write.
- **Password re-entry:** delete, purge and granting Admin (invite or role change) take the acting Admin's
  password, checked with `CheckPasswordSignInAsync(lockoutOnFailure: true)`. An Admin with no password is told to
  set one. MCP calls skip re-entry (the token authenticated the call); the guards still apply.
- **Roles:** built-in Admin/Editor/User (`UserProfileRules.BuiltInRoles`) can't be renamed or deleted. A custom
  role can be deleted only once it has no members on any site. Grants name their role, so renaming one renames them too.

**Self-registration.** `Register` and `ExternalLogin` add new users to the **User** role
(`UserProfileRules.DefaultRole`); a failed role assignment is surfaced as a form error instead of
signing the user in (the account exists but is unusable until an Admin fixes the role).
`Identity:AllowRegistration` (`IdentityRegistrationOptions`, default true) set to false makes `Register`
answer 404, hides Login's "Register" link, and stops `ExternalLogin` creating accounts (existing linked users
still sign in). **Resend email confirmation stays available** either way: an Admin's email change unconfirms
an existing account, and this is how that user recovers (its answer is the same for every email).

**Last login.** `CmsSignInManager` (registered with `AddSignInManager`) overrides `SignInWithClaimsAsync`, the
step every successful sign-in ends in, and stamps `LastLoginUtc`. `RefreshSignInAsync` (the cookie re-issue
after a password, 2FA or profile change on the Manage pages) ends there too and is **not** recorded. A failure
is logged, never fatal; a failed first-login insert (two concurrent first sign-ins) is detached from the scoped
context so a later save in the same request doesn't retry it.

---

## 13. Personal Data: Export and Erasure

Every package that owns personal data registers an **`IPersonalDataContributor`** (Kernel,
`WebWayCMS.PersonalData`) with `cms.AddPersonalDataContributor<T>()`: a section name, whether its data is in the **catalog**
or in **tenant databases**, `ExportAsync(userId)` and `EraseAsync(userId)` (both safe to repeat). The shipped contributors are
Accounts (Identity fields, roles and grants, external logins, passkeys' names and dates, profile names, last login and
invite/delete stamps — never the password hash, authenticator key, recovery codes, security stamp or token hash), MCP (token
name, created, expiry, last used — never the hash), Editing Awareness (presence and activity), Kernel (content items and
versions created/published; clears `RecycleBinEntries.DeletedBy` and cancels the user's scheduled publishes) and Logging
(deletes log rows that carry the user's email, before the Identity user is deleted).

**`IPersonalDataService`** (Accounts, scoped, both modes) runs the contributors in the catalog and in every tenant database:

- **Export** returns `PersonalDataExport`: catalog sections by name and one `PersonalDataTenantExport` per tenant (a tenant
  that can't be read has its `Error` set rather than failing the whole export). The self-service download, the admin
  "Export data" action (`POST /wadmin/usermanagement/{userId}/export`) and MCP `export_user_data` use it. It contains only
  the user's own data, sends `no-store`, logs that an export happened and (self-service) asks for the password again with
  lockout on failure. The admin action and MCP tool need `users.export` on every site the data spans.
- **Erase** locks the account at once, rotates its security stamp and revokes credentials; erases every tenant database in its
  own transaction; then clears `UserProfiles.InvitedBy`/`DeletedBy` references, runs the catalog contributors, deletes the
  Identity user and marks the erasure done. A tenant that can't be reached leaves a **`PendingErasures`** row (Accounts migration
  `PendingErasures`) and the account stays locked until `PendingErasureService` retries and finishes it on catalog-mode hosts.
  A crash at any point is safe to repeat. Content keeps its bare `CreatedBy` / `PublishedBy` ids; `VersionHistory` and the
  page-history views show the display name or "Deleted user".
- **The sites the data spans** are the current one, those the user's grants reach, and those each tenant contributor names in
  `SitesAsync(userId)`: the sites of the content the user created, changed, published or deleted (Kernel) and of the items in
  their editing activity (Editing Awareness). `null` in that list is content shared by the whole tenant (images, for example)
  and counts as each of its sites; so does a tenant that can't be read. A contributor whose data belongs to a site must name it.
- `UserAdminService.PurgeAsync` uses the service and needs `users.purge` on every site the data spans. The user
  screen lists the scheduled publishes an erase cancels before the Admin confirms the purge.
- After restoring a backup the erased user's rows return: keep erased user ids outside the database (and re-run the erasure)
  or restore only a backup that predates the erasure's completion.

**Content redaction.** The Admin **Version history** screen's **Redact personal data** action (permission `content.redact`,
Admin by default) runs through the lifecycle gate as `ContentLifecycleAction.Redact` (one transaction, `ContentChangeKind.Redacted`,
audit log names actor/item/count only) and replaces a literal case-insensitive search string with a replacement in every
version of the item across variants and states — title, slug, change note, custom fields, mapped DTO string fields, JSON string
values, relation qualifiers, a page's route items, the item's routes and page-history notes/state hashes — and marks its seed ledger rows `RedactedUtc` so a
later seed run skips them. Of the CMS routes it rewrites only the item's own (the slug part of a page URL, the part after the
page's URL for a widget) and moves the URLs built on them: child pages at every depth and the widgets on those pages. Explicit
routes of child pages and other items' routes keep their text. A route conflict rolls the whole action back. See
[Area 27](27-personal-data-redaction.md) and the [GDPR operator guide](../gdpr-guide.md).

**Self-service pages.** `Manage/PersonalData.cshtml`'s "Download" button posts the password (when the account has one) to
`DownloadPersonalData`, which asks `IPersonalDataService` for the export and returns `PersonalData.json`.
`Manage/DeletePersonalData` asks the service to erase the signed-in user; password re-entry
(`CheckPasswordSignInAsync(..., lockoutOnFailure: true)`) and `IUserAdminService.CanSelfDeleteAsync` (never leave no active
Admin) stay. A rendering-only host that serves the account pages may not reach every tenant, so its erasure can stay pending.
