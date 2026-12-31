# WebWayCMS

This software is in beta, use at your own risk

This repository contains **WebWayCMS** — a modular, reusable ASP.NET Core MVC CMS
distributed as NuGet packages. To build a site on WebWayCMS, reference the
`WebWayCMS` package and supply your own branding; see
[docs/getting-started.md](docs/getting-started.md).
The architecture is documented in [docs/architecture](docs/architecture/README.md).

## License
Apache-2.0 

## Built With
* [dotnet 10.0](https://dotnet.microsoft.com)
* [ASP.Net Core MVC](https://dotnet.microsoft.com/en-us/apps/aspnet)
* [PostgreSQL](https://www.postgresql.org/)
* [Serilog](https://serilog.net/)
* [NUnit](https://nunit.org/)
* [NSubstitute](https://nsubstitute.github.io/)
* [coverlet](https://github.com/coverlet-coverage/coverlet)

### Dependencies
* [dotnet sdk](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
* [PostgreSQL](https://www.postgresql.org/)
* [Node.js](https://nodejs.org/) - compiles the admin styles (`npx sass`) when building this repository
* [dotnet-ef](https://learn.microsoft.com/en-us/ef/core/cli/dotnet) (optional, for adding migrations) - pinned in the repository's tool manifest: `dotnet tool restore`
* [docker](https://docs.docker.com/desktop/setup/install/linux/) (optional)

This software uses code from [ComJustinSpicer](https://github.com/MrSpicer/comjustinspicer)

## Features

WebWayCMS is a code-first, attribute-driven CMS: you declare page types, widgets, content types,
and routes as C# classes and attributes rather than configuring them through an admin UI, then
consume the whole thing as a NuGet package.

- **Code-first extensibility** — custom page types (`[PageController]`), widgets
  (`[ContentZoneComponent]`), content types (`ContentWriteHandler<T>` + `AdminCrudModel<T>`, with their own EF tables and
  migrations in the host project), and code-based routes (`[CmsRoute]`) are declared in C#, with no
  per-type admin plumbing to write. Packages self-register through `IWebWayCmsModule`.
- **Generic admin CRUD framework** — a single controller drives list/edit/version-history/publish
  and child reordering for every content type automatically, including types you add yourself.
  Display names, icons and grouping of each content type are editable in the admin.
- **Admin dashboard** — `/wadmin` shows quick actions, recent changes, live/draft/pending counts per
  content type, and site, user and media summaries; it is a seeded page built from widgets.
- **Database-backed content zones** — named slots in views hold ordered widget instances with
  inline add/remove editing and drag-and-drop moves within and between a page's zones. Container
  widgets (layouts) hold their own zones and carry their content when their view changes.
- **Take only what you need** — a small kernel serves a public site on its own; accounts, the admin, media,
  articles, history, scheduling, MCP and the rest are modules that register themselves when referenced.
- **Built-in widgets** — Rich Text, Layout and Route Navigation in the kernel; Content Block, Image,
  Article and a Log Viewer in their modules. A widget dropped into
  another widget can inherit the parent's related content with no code on either side.
- **Page layouts** — layout files with their own zones (header, footer, …), edited, versioned and
  published like pages; each page picks one, with a site default.
- **Built-in content versioning** — every content type gets version history and a draft/publish
  workflow for free (identity split from version; every save is a restorable version; edits are
  drafts until published), with draft preview of any page, even one never published.
- **Multilingual content** — each language of an item has its own versions, drafts, publish state and
  slug. Translated pages live under a URL prefix (`/fr/…`) with `hreflang` links, and untranslated content
  falls back to a parent language, then the default one. Editors pick a language in the admin navbar and see
  what is not translated yet. Languages are enabled in the site's JSON seed, and one can be kept admin-only
  until it is ready.
- **Translated admin** — the admin and account pages ship in English, French, Spanish and Simplified
  Chinese, and follow the language the editor selected.
- **Scheduled publishing** — publish and unpublish dates on any content type, entered in the
  editor's local time and carried out by the admin host as the user who set them.
- **Whole-page history** — every change to a page or any widget on it records a page-set snapshot;
  diff, compare, preview, and revert to any entry, or discard unpublished changes back to what is live.
- **Concurrent editing awareness** — editors see who else has the same page or item open and are
  told when someone saved a change since they loaded it; the version check still stops a stale save.
- **Content lifecycle hooks** — every content change (save, publish, delete, move, revert, …) passes
  one gate: guards can refuse it before it runs, handlers get an event after it commits.
- **Content relations** — one `[ContentRelation]` attribute declares a typed containment, reference,
  or owned relation; relations are versioned with the content, drive children panels and pickers in
  the admin, hide content under unpublished parents, and cascade or block deletes.
- **Articles** — article lists and articles, with a list-capable Article widget that serves each
  article at its own URL under the page.
- **Page SEO** — SEO title, meta description, canonical URL, robots and Open Graph fields on every
  page, rendered into the layout's head by one tag helper.
- **Media library** — images stored content-addressed (SHA-256) in PostgreSQL, so admin and
  rendering-only hosts share them through the database with no shared filesystem.
- **JSON content seeding** — ship content (pages, widgets, images) as JSON with your host; it is
  applied at startup, hash-tracked so admin edits survive reboots.
- **Widget render modes** — public, admin, and zone-editor views per widget, so the site is styled
  independently of the admin; list-capable widgets and widgets that register their own URL routes.
- **User management** — invite, lock, soft-delete and restore users and manage roles from the admin
  (and over MCP).
- **Granular permissions** — Allow and Deny rules per role on content types, fields, widgets, page types and single
  items (with their descendants), at site, tenant or global scope, edited in a matrix that explains each result; applied
  to the admin, MCP and the public site alike. Drafts can need approval before they are published.
- **Caching** — anonymous output caching, fingerprinted static assets and a published-content read
  cache, invalidated across hosts through a generation stamp in the shared database.
- **Two deployment modes from one codebase** — full admin, or a rendering-only mode for a public
  front end with no admin surface.
- **Multi-site and multi-tenant** — several sites by host name, each with its own content, languages, settings and
  user roles; a tenant can have a database of its own, and a public host that can reach only that database. Managed
  through seed files and MCP.
- **MCP server** — exposes the entire admin CRUD surface to AI agents generically (no per-type tool
  code), so any content type you add is automatically usable by an AI agent; callers authenticate
  with per-user personal access tokens, which act with that user's rights and can be limited further (read only, or a
  list of permissions).
- **Operations** — database-backed log with a `/wadmin/logs` viewer, liveness/readiness health
  endpoints, and Data Protection keys in the database so sign-ins and emailed links work on every host.
- **Security defaults baked in** — configurable Content-Security-Policy, server-side rich-text
  sanitization at the single save choke point, Identity account lockout and hardened auth cookies,
  per-IP rate limiting on auth endpoints, and a configured public base URL for every emailed link.
- **Open source, self-hosted** — Apache-2.0, PostgreSQL, .NET 10 / ASP.NET Core MVC.

### How this compares

> verify against each vendor's current docs.

| | WebWayCMS | Sitefinity | Sitecore | Umbraco | Kentico |
|---|---|---|---|---|---|
| **License / cost** | Open source, free (Apache-2.0) | Commercial license | Commercial license | OSS core, free; paid Cloud/enterprise tiers | Commercial license |
| **Database support** | PostgreSQL | SQL Server, Oracle | SQL Server (content); MongoDB used historically for xDB/analytics | SQL Server, SQLite | SQL Server |
| **ORM / data layer** | Entity Framework Core | Telerik Data Access ORM (formerly OpenAccess ORM) — in-house | No default ORM — native item-based Sitecore API; Third party| NPoco | Proprietary in-house ORM |
| **Runtime** | .Net Core (.NET 10) | .NET Framework, with ASP.NET Core support added incrementally (hybrid two-tier architecture) | .NET Framework 4.8 (XP and XM Cloud backend); ASP.NET Core SDK available for headless front-end rendering | ASP.NET Core (.NET 8/9 depending on version) | Hybrid — Xperience 13 admin is ASP.NET Web Forms (.NET Framework), live site .NET Framework or .NET 6; newer "Xperience by Kentico" is ASP.NET Core |
| **Split Admin Rendering** | Yes, configurable (full admin vs. rendering-only mode) | (Framework) No | Yes  | No | Yes — (split projects) |
| **Content versioning/history** | Yes — every save is a restorable version | Yes | Yes | Yes | Yes |
| **AI Ready** | Yes — built-in MCP server, generic across all content types, per-user access tokens | No | Yes | Yes | No |
| **Visual/drag-and-drop page builder** | Yes | Yes | Yes | Yes | Yes |
| **Distributed as NuGet packages (host in your own app)** | Yes — reference `WebWayCMS` from any ASP.NET Core app | Yes (NuGet-based project) | No — installer / containers | Yes | Yes (Xperience by Kentico) |
| **Code-first content types** | Yes — C# classes + attributes, no per-type admin code; host-defined EF tables + migrations | Partial — Module Builder (UI) or API | No — templates are items; code via serialization tools | Via packages — document types are defined in the backoffice | No |
| **Draft / publish with preview** | Yes | Yes | Yes | Yes | Yes |
| **Whole-page history (page + widgets) with revert / discard** | Yes | Yes (page revisions) | Partial — item versions; datasource items versioned separately | Yes (rollback) | Yes |
| **Structured content relations** | Yes | Yes | Yes | Yes  | Yes |
| **Media library** | Yes | Yes | Yes | Yes | Yes |
| **Content as code / deployable seed content** | Yes — JSON seed files | Yes (Site Sync / export-import) | Yes (serialization, SCS) | Via uSync / Umbraco Deploy (paid) | Yes |
| **Separate public vs. admin widget rendering** | Yes — per-mode widget views, so the site is styled independently of the admin | No | Partial (Experience Editor mode checks) | No | Partial |
| **Built-in security defaults (CSP, sanitization, auth rate limiting)** | Yes — configurable CSP, server-side rich-text sanitization, account lockout + per-IP auth throttling | Partial (configurable security headers) | No — manual / add-ons | Partial — via packages | Partial |
| **Output caching** | Yes — output cache + published-content read cache, invalidated across hosts | Yes | Yes | Yes | Yes |
| **Scheduled publishing** | Yes — publish/unpublish dates on every content type | Yes | Yes | Yes | Yes |
| **Localization / multilingual content** | Yes — per-language versions, publish state, slugs and URLs, with fallback; admin UI in 4 languages | Yes | Yes | Yes | Yes |
| **User role-based permissions** | Yes — Allow/Deny rules per role on content types, fields, widgets, page types and items, per site, tenant or globally | Yes | Yes | Yes | Yes |
| **Multi-site / multi-tenant** | Yes — sites by host name, a database per tenant, isolated render hosts; managed through seed files and MCP, no admin screens yet (see [docs/architecture/19-sites.md](docs/architecture/19-sites.md)) | Yes | Yes | Yes | Yes |
| **Headless** | Yes (JSON delivery and management APIs) | Yes | Yes (native for XM Cloud) | Yes (Content Delivery API) | Yes |
| **Content approval/workflow engine** | Partial — submit, approve and reject per content type; a configurable workflow engine coming later* (lifecycle guards and events exist as the hook) | Yes, configurable | Yes, configurable | Yes, configurable | Yes, configurable |
| **Personalization / A-B testing** | Coming later* (segment variants exist as the hook; a host supplies the segments and the rule that picks one per visitor) | Yes, first-class | Yes, first-class | Limited, via marketplace packages | Yes, first-class |

*maybe

## Setup

Repo-level scripts live in `./scripts/`.

### Initialize submodule
The integration host lives in a [separate repository](https://github.com/MrSpicer/WebWayCMS.TestHost)
and is linked as a git submodule:
```
git submodule update --init --recursive
```

### Public base URL (required in production)

Account emails (invitations, email confirmation, password reset) carry absolute links. They are built on
`PublicUrl:BaseUrl`, never on the request's `Host` header, which a client could forge to send a valid reset
token to someone else's site. Outside the Development environment startup fails until it is set:

```json
"PublicUrl": { "BaseUrl": "https://www.example.com" }
```

If the admin has an address of its own, set `PublicUrl:AdminBaseUrl` too: the account links then use it.

### Languages (optional)

A site has one language until its seed file's `site` block lists more. The default language keeps bare URLs;
every other public one gets a prefix. `"public": false` keeps a language in the admin and previews only.

```json
"cultures": [
  { "culture": "en", "default": true },
  { "culture": "fr" },
  { "culture": "es", "public": false }
]
```

See [docs/architecture/23-content-variants.md](docs/architecture/23-content-variants.md).

### Content-Security-Policy configuration

The CMS emits a `Content-Security-Policy` header with secure defaults that keep the admin UI working
out of the box. A host can tune it from the `"Csp"` section of its `appsettings.json` without touching
CMS code. Directives you don't list keep the CMS default; set one to an empty string to drop it.

```jsonc
"Csp": {
  "Enabled": true,        // set false to disable the header entirely
  "ReportOnly": false,    // true emits Content-Security-Policy-Report-Only (monitor without enforcing)
  "Directives": {
    "script-src": "'self' https://cdn.ckeditor.com/ckeditor5/46.1.1/ https://my-cdn.example",
    "img-src": "'self' data: https://my-cdn.example"
  }
}
```

### MCP server (optional)

The CMS can expose its admin feature set to AI agents over the Model Context Protocol. It is
**off by default**; enable it from the `"Mcp"` section. Each Admin then creates a **personal access
token** on their account's **API tokens** page (Identity → Manage) and sends it as
`Authorization: Bearer <token>`. A token acts as its user with that user's current rights (MCP needs the `mcp.use`
permission, which only Admins have by default), can be limited to read only or to a list of permissions, and Admins can
revoke any token at `/wadmin/apitokens`.

```jsonc
"Mcp": {
  "Enabled": true,
  "Path": "/mcp"          // default
}
```

The endpoint is only mapped by the admin bootstrap path; a rendering-only host never exposes it.
See [docs/architecture/12-mcp-server.md](docs/architecture/12-mcp-server.md).

### Content API (optional)

Two JSON APIs, both **off by default**:

- **Delivery** (`/content-api`): published items, and pages by URL with their zones and widgets, for a front end of your own. Turning it
  on returns the published items of **every** content type to anyone, your own types included, unless they opt out.
- **Management** (`/api/content`, admin hosts): everything the admin does with content, for programs with an API token whose user has the
  `api.use` permission.

```jsonc
"ContentDelivery": {
  "Enabled": true,
  "AllowedOrigins": [ "https://www.example.com" ]   // sites whose pages may read it in a browser
},
"ContentApi": { "Enabled": true }
```

See [docs/architecture/28-content-api.md](docs/architecture/28-content-api.md).

### CKEditor license key (optional)

The admin rich-text editor loads CKEditor 5 from `cdn.ckeditor.com`. Supply your license key via
`CKEditor:LicenseKey`. The CDN build has no evaluation mode: with no key, rich-text fields stay plain
textareas.

```json
"CKEditor": { "LicenseKey": "" }
```

## Testing

Tests live under `tests/`, one project per source project (NUnit + NSubstitute), each isolated to
its own assembly. Coverlet enforces **100% line + branch** coverage per project on every run.

```
./scripts/RunTests.sh                                              # run everything (with the coverage gate)
dotnet test tests/WebWayCMS.Core.Tests/WebWayCMS.Core.Tests.csproj # run a single project
```

Generated EF migrations, the scaffolded ASP.NET Identity Razor Pages, and the
database/Identity-seeding and migration orchestration in `WebWayCMS/Startup/` and
`WebWayCmsApplicationBuilderExtensions` are excluded from coverage (validated by running the app).

### Continuous integration

`.github/workflows/ci.yml` builds and tests the solution on every push to `main` and on pull
requests targeting `main` (Release build, full test suite with the 100% coverage gate).

### Integration host (end-to-end)

The integration host lives at **[WebWayCMS.TestHost](https://github.com/MrSpicer/WebWayCMS.TestHost)** —
a separate repository linked as a git submodule. It boots the full CMS against a real
Postgres in Docker, referencing the WebWayCMS libraries directly (project references) so the
image builds the CMS from source — no packing step. Being a throwaway test stack, all config
is hardcoded (see `WebWayCMS.TestHost/docker-compose.yml`); the only value taken from the
environment is the optional `CKEDITOR_LICENSE_KEY` (`StartIntegrationHost.sh` falls back to the
TestHost's user-secret `CKEditor:LicenseKey`). One script runs the whole flow
non-interactively and exits with a meaningful return code: it builds and starts the compose
stack, then polls `http://localhost:45847` until it answers `200`. Every run starts from a clean
database: any existing stack is torn down together with its Postgres data volume first. Pass
`-p` (`--persist`) to keep the existing volume instead, or `-u` (`--update`) to rebuild and
redeploy only the web and rendering containers of a running stack (database and data kept).

```
./scripts/StartIntegrationHost.sh
```

On success the stack is left running and the admin credentials
(`admin@example.com` / `ChangeMe!Strong12`) are printed; on a startup error or timeout
the script dumps the compose logs, tears the stack down, and exits non-zero.

Tear the running stack down with (this deletes the Postgres data volume; pass `-p` / `--persist` to keep it):

```
./scripts/TearDownIntegrationhost.sh
```

## GDPR

See the [GDPR operator guide](docs/gdpr-guide.md) for data inventory, cookies, third parties, retention and re-running erasures after a backup restore.
