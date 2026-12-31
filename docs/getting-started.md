# Getting Started — Build a site on WebWayCMS

WebWayCMS ships as a set of NuGet packages. A new site is a thin
`Microsoft.NET.Sdk.Web` host that references the single **`WebWayCMS`** metapackage, which brings the kernel
and every module, and supplies only its own branding. A host that wants less references the kernel and the
modules it needs instead; see [Choose your packages](#choose-your-packages).

The `MySite` host shown below is a minimal reference shape — copy it when
standing up a new site. A working example lives in a separate repo at
[WebWayCMS.TestHost](https://github.com/MrSpicer/WebWayCMS.TestHost),
which uses project references instead of the package feed.

## 1. Prerequisites

- .NET 10 SDK
- PostgreSQL (WebWayCMS is PostgreSQL-only)
- Node.js (only if your host compiles its own Sass for branding)

## 2. Configure the package feed

Add a `nuget.config` next to your host with the feed that hosts the WebWayCMS
packages. For local development against packages built from this repo
(`./scripts/PackLocalPackages.sh`, which packs every library into `./local-nuget`):

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="webwaycms" value="../WebWayCMS/local-nuget" />
  </packageSources>
</configuration>
```

For real distribution, point at GitHub Packages instead (requires a
`GITHUB_TOKEN` with `read:packages`):

```xml
<add key="github" value="https://nuget.pkg.github.com/MrSpicer/index.json" />
```

## 3. Create the host project

`MySite.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="WebWayCMS" Version="0.0.6" />
    <!-- Optional: pick up .cshtml branding edits without a rebuild in Development -->
    <PackageReference Include="Microsoft.AspNetCore.Mvc.Razor.RuntimeCompilation" Version="10.0.0" />
  </ItemGroup>
</Project>
```

### Choose your packages

| You want | Reference | Call |
|---|---|---|
| Everything, with the admin | `WebWayCMS` | `AddWebWayCms` / `UseWebWayCms` |
| A site that only renders | `WebWayCMS.Kernel` | `AddWebWayCmsRendering` / `UseWebWayCmsRendering` |
| The same, with the content widgets | `WebWayCMS.Widgets` (it brings the kernel) | `AddWebWayCmsRendering` / `UseWebWayCmsRendering` |
| An admin with fewer features | `WebWayCMS.Admin` and the modules you need, e.g. `WebWayCMS.Articles`, `WebWayCMS.Media` | `AddWebWayCms` / `UseWebWayCms` |

Modules register themselves, so a reference is all a feature takes. The
[library map](architecture/README.md#library-structure) lists them. A host on the kernel alone creates its tables in
an empty database and serves the seeded Home page; it has no accounts and no admin, and content can't be edited through
it (see [Deployment Modes](architecture/11-deployment-modes.md)).

## 4. Program.cs

```csharp
using WebWayCMS;
using WebWayCMS.Logging;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddWebWayCms(builder.Configuration);
builder.Host.UseCmsSerilog();

var mvc = builder.Services.AddControllersWithViews();
if (builder.Environment.IsDevelopment())
{
    mvc.AddRazorRuntimeCompilation();
}

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseStatusCodePagesWithReExecute("/Error/{0}");
}

app.UseWebWayCms(); // applies migrations, ensures the default site, seeds roles/admin + the CMS pages (JSON seed),
                    // and configures the middleware pipeline + dynamic page routing
app.Run();
```

`AddWebWayCms(IConfiguration)` registers all CMS services and the EF Core contexts
(PostgreSQL: content, accounts and the log share one database, and each module has its
own migrations and history table). `UseWebWayCms()` applies migrations, runs
the startup seeders, and wires up the request pipeline including routing. No
further plumbing is required.

### Rendering-only hosts

`AddWebWayCms` / `UseWebWayCms` are aliases for the full-stack pair
`AddWebWayCmsAdmin` / `UseWebWayCmsAdmin`. If a host should render published content
but never serve the admin UI — a public front-end in front of a separately
deployed editing instance — call the rendering pair instead:

```csharp
builder.Services.AddWebWayCmsRendering(builder.Configuration);
// ...
app.UseWebWayCmsRendering();
```

That skips the admin controllers, the admin handler registry, role/admin-user
seeding, and the MCP endpoint. See
[architecture/11-deployment-modes.md](architecture/11-deployment-modes.md) for
exactly what each pair registers. The admin code is still in the output when the host
references the `WebWayCMS` metapackage; to leave it out, see
[Choose your packages](#choose-your-packages).

## 5. Configuration keys

`appsettings.json` (secrets belong in `dotnet user-secrets`, not source control):

```json
{
  "ConnectionStrings": { "DefaultConnection": "Host=localhost;Port=5432;Database=mysite;Username=mysite;Password=..." },
  "AdminUser": { "Email": "admin@example.com", "Password": "<strong-password>" },
  "CKEditor": { "LicenseKey": "" },
  "Csp": { "Enabled": true, "ReportOnly": false, "Directives": {} },
  "Mcp": { "Enabled": false, "Path": "/mcp" },
  "ContentApi": { "Enabled": false },
  "ContentDelivery": { "Enabled": false, "AllowedOrigins": [] }
}
```

- `ConnectionStrings:DefaultConnection` — PostgreSQL connection (**required**;
  `AddWebWayCmsRendering` throws at startup if it is missing).
- `AdminUser:Email` / `AdminUser:Password` — the first admin, created on first run in the `Admin`
  role. Password must satisfy the Identity policy (≥12 chars, upper/lower/digit/symbol). Only
  creation uses it: an existing account is left as it is (a removed Admin role stays removed), and a boot
  that finds the account logs a warning to remove the password from configuration. A password that fails
  the policy stops startup with Identity's errors as the reason.
- `PublicUrl:BaseUrl` — the site's public address (e.g. `https://www.example.com`), which every emailed
  account link (invitation, confirm email, password reset) and the MCP metadata URL are built on, never the
  request's `Host` header. **Required outside Development** (startup fails without it); in Development
  an unset value falls back to the request's origin.
- `PublicUrl:AdminBaseUrl` — optional: the address of the account and MCP links, when the admin has an address of its own. Without it they use
  the site's `Admin` host name if it has one ([Sites](architecture/19-sites.md)), else `PublicUrl:BaseUrl`.
- `CKEditor:LicenseKey` — for the admin rich-text editor. Empty ⇒ no editor (rich-text fields stay plain textareas; the CDN build needs a key).
- `Csp` — tunes the Content-Security-Policy header. Directives you don't list keep
  the CMS default; set one to an empty string to drop it. See
  [architecture/13-security.md](architecture/13-security.md).
- `Themes:Ignore` — `Admin`, `Public` or `All` turns themes off for that side (or both) as a safety switch.
- `Mcp` — off by default. With `Enabled: true`, each Admin creates a personal access
  token on Identity → Manage → API tokens and sends it as a bearer token (there is no
  shared key). Only mapped by the admin bootstrap path. See
  [architecture/12-mcp-server.md](architecture/12-mcp-server.md).
- `ContentApi` — off by default. With `Enabled: true`, programs may manage content at `/api/content` with an API token.
- `ContentDelivery` — off by default. With `Enabled: true`, `/content-api` returns the published items of **every** content type to
  anyone, your own types included; opt a type out with `AddContentType(..., delivered: false)`, a field with `[NotDelivered]`.
  `AllowedOrigins` lists the sites whose pages may read it in a browser. For both see
  [architecture/28-content-api.md](architecture/28-content-api.md).

Set secrets for local dev:

```bash
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=mysite;Username=mysite;Password=..."
dotnet user-secrets set "AdminUser:Email" "admin@example.com"
dotnet user-secrets set "AdminUser:Password" "<strong-password>"
```

## 6. Branding (the only per-site code)

WebWayCMS provides a minimal fallback `_Layout.cshtml` so the host boots with no
branding at all. Because the host's own views are resolved **before** the
packaged (compiled) library views, you override any CMS view by adding a file of
the same name. To brand the public site, supply:

- `Views/_ViewStart.cshtml` — only to use another layout: the packaged one already names `_Layout`
- `Views/Shared/_Layout.cshtml` — your public layout (overrides the fallback)
- Public navigation/footer partials and any `ContentZone` placeholders
- `wwwroot/` — your CSS/JS, fonts, `favicon`, etc.

The admin UI (`/wadmin`), Identity pages, content-zone editors, and their CSS/JS
come from the packages and need no host files (the Identity pages share the admin's
look: their layout loads the admin stylesheet). Each package serves its
own assets under `_content/{package}/...`.

### Themes

Instead of copying views into the host, package branding as a Razor class library with an embedded `theme.json` and views
under `Themes/{Name}/Views/` (including `_ViewStart.cshtml` and `_ViewImports.cshtml`). Register it with
`cms.AddTheme(typeof(MyTheme).Assembly)` in every host that renders the site (admin and rendering-only). Select it per
site with a seed block's `publicTheme`/`adminTheme` or MCP `set_site_themes`; set `Themes:Ignore` to `Admin`, `Public` or
`All` to bypass a broken theme. See [architecture/25-themes.md](architecture/25-themes.md).

## 7. Optional startup toggles (environment variables)

All comparisons are case-insensitive against the literal string `true`.

- `WEBWAYCMS_SKIP_MIGRATIONS` — skip applying EF migrations on startup.
- `WEBWAYCMS_SKIP_ROLESEED` — skip seeding roles + the admin user.
- `WEBWAYCMS_SKIP_DEFAULTSITE` — skip ensuring the default site (content writes then fail; for hosts
  with no database, e.g. tests).
- `WEBWAYCMS_SKIP_DEFAULTCONTENTTYPES` — skip syncing content type registrations.
- `WEBWAYCMS_SKIP_DEFAULTWIDGETS` — skip seeding widget registrations from
  `[ContentZoneComponent]`-decorated ViewComponents.
- `WEBWAYCMS_SKIP_DEFAULTPAGECONTROLLERS` — skip seeding page-type registrations
  from `[PageController]`-decorated controllers.
- `WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS` — skip seeding form component registrations
  from `[CMSFormComponent]`-decorated ViewComponents.
- `WEBWAYCMS_SKIP_CODEBASEDROUTES` — skip seeding routes declared with `[CmsRoute]`.
- `WEBWAYCMS_SKIP_CONTENTSEED` — skip JSON content seeding, including the CMS's own Home and `/wadmin` pages.

One more variable applies only to the EF design-time tooling, not the running app:

- `WEBWAYCMS_DESIGNTIME_CONNECTION` — connection string used by
  the design-time context factories when scaffolding migrations (default
  `Host=localhost;Database=webwaycms_designtime;Username=postgres;Password=postgres`).

## 8. Dev-loop note when iterating on the CMS itself

NuGet caches a restored package by version. If you change CMS source and re-run
`dotnet pack` **without bumping the version**, consumers keep the cached copy.
While actively developing the CMS, either bump `<Version>` in
`Directory.Build.props` per pack, or clear the cached package:

```bash
dotnet nuget locals global-packages --clear   # or: rm -rf ~/.nuget/packages/webwaycms
```
