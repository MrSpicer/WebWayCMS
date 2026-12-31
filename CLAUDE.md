# CLAUDE.md

## Dev Server

- **URL:** `https://localhost:7046/`

## Commands

- **Build:** `dotnet build`
- **Add a migration** (on the context that owns the table, see [01-data-tier](docs/architecture/01-data-tier.md#migrations)): `dotnet tool restore && dotnet ef migrations add <Name> -p WebWayCMS.Data/WebWayCMS.Data.csproj -s WebWayCMS.Data/WebWayCMS.Data.csproj -c KernelMigrationsDbContext -o Migrations/Kernel`
- **Run all tests + coverage gate:** `./scripts/RunTests.sh` (or `dotnet test WebWayCMS.sln`)
- **Run one project's tests:** `dotnet test tests/WebWayCMS.Core.Tests/WebWayCMS.Core.Tests.csproj`
- **Run integration host end-to-end (dev secrets — the CKEditor key from `CKEDITOR_LICENSE_KEY` or the TestHost user-secret `CKEditor:LicenseKey` — + docker compose; builds the libraries from source via project references, polls `http://localhost:45847`; tears down any existing stack and its DB volume first, so every start is a fresh database — add `-p`/`--persist` to keep the existing volume, or `-u`/`--update` to rebuild and redeploy only the web + rendering + minimal + isolated containers of a running stack, keeping postgres/smtp4dev and the data):** `./scripts/StartIntegrationHost.sh`
- **Tear down integration host (drops the DB volume; add `-p`/`--persist` to keep it):** `./scripts/TearDownIntegrationhost.sh`

## Database Migrations

- Each module migrates its own tables through its own context and history table, from one baseline. **Every schema change is
  a new, additive EF migration** on the context that owns the table. Never regenerate a baseline or delete or edit an
  existing migration: a rebuilt history cannot be applied to a live database.
- A database from before the beta (one `__EFMigrationsHistory` with `InitialCreate`) is refused at boot, never migrated.
- A module's table may reference a kernel table, never the reverse, and never with a `Restrict` key to content (its rows
  outlive the module's removal).
- Write migrations so existing data survives: add columns as nullable or with a default, backfill in the
  migration (`migrationBuilder.Sql(...)`) when needed, and split a rename/type change/drop into steps that
  preserve data. Review the generated `Up`/`Down` before keeping it (EF may emit a drop + add for a rename).
- **Each schema change bumps the version by 0.0.1** (`<Version>` in `Directory.Build.props`, e.g. 0.0.2 → 0.0.3),
  in the same change as the migration.
- Host migration contexts (`CmsExtensionDbContext<TSelf>`, e.g. the TestHost's) follow the same rule for their
  own tables.

## Where Things Are Documented

This file holds only what every task needs. **Details live in `docs/`: read the area's doc before changing that area, and
put new detail there, not here** (add here only a rule that is easy to break without knowing it).

| Working on | Read |
|---|---|
| Overview, library map, dependency direction | [docs/architecture/README.md](docs/architecture/README.md) |
| DTOs, node/version model, `ContentStore`, page history, zone service | [01-data-tier](docs/architecture/01-data-tier.md) |
| `[FormProperty]`, form controls, field render modes | [02-form-generation](docs/architecture/02-form-generation.md), [form-control-system](docs/form-control-system.md) |
| Routes, preview, page controllers, page publish | [03-page-routing](docs/architecture/03-page-routing.md), [page-system](docs/page-system.md) (also page head/SEO) |
| Zones, nested zones, zone editor, moving items | [04-content-zone-framework](docs/architecture/04-content-zone-framework.md) |
| Widgets, render/display modes, widget context (inherited fields) | [widget-system](docs/widget-system.md) |
| Content types, admin CRUD, content type registry, children panel | [content-system](docs/content-system.md), [05](docs/architecture/05-content-domain-models.md), [06](docs/architecture/06-admin-crud-framework.md) |
| Startup, pipeline order, env overrides, database logging | [07-cms-bootstrap](docs/architecture/07-cms-bootstrap.md) |
| Identity, email, user management, API tokens | [08-identity-auth](docs/architecture/08-identity-auth.md) |
| Built-in view components, Dashboard, view overrides, assets, admin UI translations | [09-cms-presentation](docs/architecture/09-cms-presentation.md), [10](docs/architecture/10-web-application.md) |
| Admin vs. rendering-only hosts | [11-deployment-modes](docs/architecture/11-deployment-modes.md) |
| MCP tools and tokens | [12-mcp-server](docs/architecture/12-mcp-server.md) |
| CSP, sanitization, rate limiting, forwarded headers, CKEditor key | [13-security](docs/architecture/13-security.md) |
| Host tables/migrations, `IWebWayCmsBuilder`, modules | [14-host-extensibility](docs/architecture/14-host-extensibility.md) |
| JSON seed files, `@seed:`/`@media:` | [15-content-seeding](docs/architecture/15-content-seeding.md) |
| Media and images | [16-media-and-images](docs/architecture/16-media-and-images.md) |
| `[ContentRelation]`, containment, delete cascade, config relations, recycle bin | [17-content-relations](docs/architecture/17-content-relations.md) |
| Output/data cache, generation stamp, registries | [18-caching](docs/architecture/18-caching.md) |
| Sites, tenants, per-site settings, isolated hosts | [19-sites](docs/architecture/19-sites.md) |
| Guards, lifecycle events, actors | [20-content-lifecycle](docs/architecture/20-content-lifecycle.md) |
| Presence and change notices | [21-editing-awareness](docs/architecture/21-editing-awareness.md) |
| Scheduled publish/unpublish | [22-scheduled-publishing](docs/architecture/22-scheduled-publishing.md) |
| Languages, segments, per-culture routes, admin culture | [23-content-variants](docs/architecture/23-content-variants.md) |
| Permissions, rules, the permission catalogue | [24-permissions](docs/architecture/24-permissions.md) |
| Themes: packages, which theme applies, view lookup | [25-themes](docs/architecture/25-themes.md) |
| Cookie consent, cookie declarations | [26-consent](docs/architecture/26-consent.md) |
| Personal data: what an operator must do | [gdpr-guide](docs/gdpr-guide.md) |
| Redacting text from content history | [27-personal-data-redaction](docs/architecture/27-personal-data-redaction.md) |
| The JSON APIs: management (`/api/content`), delivery (`/content-api`), `[NotDelivered]` | [28-content-api](docs/architecture/28-content-api.md) |
| Open defects | [known-issues](docs/known-issues.md) |
| What a host must change per version | [release-notes](docs/release-notes.md) |

The worked-example host is a separate repo, [WebWayCMS.TestHost](https://github.com/MrSpicer/WebWayCMS.TestHost)
(a submodule at `WebWayCMS.TestHost/`), with a Playwright suite in `e2e/`.

## Invariants That Are Easy to Break

**Modes**
- A host is **admin** (`AddWebWayCms`/`UseWebWayCms`) or **rendering-only** (`AddWebWayCmsRendering`/
  `UseWebWayCmsRendering`): same database, no shared filesystem. Rendering-only has no admin handlers, preview or
  MCP, and must never be able to serve a draft. Decide for each new service which mode registers it.

**Content writes**
- Identity is `ContentNode`, data is `ContentVersion`; cross-entity references point at the node id. `IContentStore<T>`
  is the only read/write engine. **Every save mints a new version**, never a rewrite in place; exactly one
  `IsCurrentDraft` and at most one `Published` per (node, culture, segment).
- Edits are drafts until an explicit publish, including zone items (published with their page or page layout) and slug/
  route/parent changes. Pass `expectedVersionNumber` through every write; a conflict returns `StaleVersionMessage`.
- Removing a zone item saves an `IsActive=false` version; it is never a delete.
- A content delete moves the item to the **recycle bin** (`IsDeleted`, routes removed, rows kept); `DeleteSelfAsync` is the
  permanent delete a purge runs. Code that frees or reuses data on a delete must wait for the purge.
- **Every write entry point runs inside the lifecycle gate** (`Lifecycle.RunAsync` / `RunGatedAsync`). In a
  `ContentWriteHandler` override the protected `…CoreAsync` hook (and `DeleteSelfAsync`), not the public method. A log entry
  "Content write outside the lifecycle gate" means one was missed.
- Content-to-content links are `[ContentRelation]`s owned by the source version: no FK columns, no `HasOne<ContentNode>()`.
- A zone has exactly one owner (page, page layout or container item); there are no global zones. Zone item CRUD goes
  through `IContentZoneService`/`ContentZoneModel`.
- A write must respect the ambient variant (`IContentVariantScope`); a non-default save must not change `[Invariant]`
  fields, and only a culture-level variant touches route rows.

**Reads and caching**
- Version selection lives only in `ContentQueryExtensions.AtReadContext`. Mark draft requests only through
  `PreviewConstants.MarkDraftRequest`/`MarkSnapshotRequest` (they also send `no-store`).
- **The catalog** (users, grants, tokens, tenants, sites, settings, Data Protection keys) is in the main database only; content,
  routes and media are in the database of the site's tenant. No foreign key or join crosses the two. Code that names a tenant but
  no site uses `TenantOverrideScope`; a tenant's failing database must never stop the host or another tenant.
- **Work outside a request opens an `ISiteScope`** (`Use(siteId)`, one per site, or `UseNoSite()`) before it creates its DI scope;
  without one `ISiteContext` throws. A singleton never holds a site. CMS seed files are marked `"everySite": true`.
- A public list (widget, menu, delivery API) leaves out items marked Hidden (`WithoutHidden()`); a read by id, slug or URL returns them.
- The `Site` query filter scopes every read; opt out (`IgnoreQueryFilters([CmsQueryFilters.Site])`) only for checks that
  are truly global. A save never changes `SiteId`.
- Public caches are evicted by an EF interceptor at commit: writes that bypass `SaveChanges` (raw SQL,
  `ExecuteUpdate`) do not invalidate them.

**Views and widgets**
- Widget and form views are `{mode}.{variant}.cshtml`; un-prefixed files are silently ignored. The mode is derived,
  never passed. Mode-aware widgets derive from `WidgetViewComponent` and return `ModeView(...)`.
- Every CMS request has a `slug` route value: widgets read route values only when `IsOwnWidgetRoute(config)`. Route
  parameters may not be named `action`/`area`/`controller`/`handler`/`page`.
- Never ship navbar markup as `admin.default` for `RouteNavigation` (it would take over every admin-page instance).
- Layouts emit the page head through `<cms-page-head>`, not page views.
- A module references the kernel and the modules it names, never a metapackage (`WebWayCMS`, `WebWayCMS.Widgets`, which
  hold no code). The kernel references no module. A module registers itself (`IWebWayCmsModule`) and offers MCP tools
  through `WebWayCMS.Mcp.Tools`, never through the server package. Namespaces don't follow the package.
- Content type keys, widget component names and page controller names are stored in rows: never change one when code moves.
- Admin text ships in fr/es/zh-Hans: a new view text, `[FormProperty]` text, shown message or script text needs its
  package's `Resources/*.{fr,es,zh-Hans}.resx` entries (`TranslationCompletenessTests` fails otherwise). Dynamic text
  goes through `Localizer.GetString(...)`, never `Localizer[...]` (the indexer writes its value raw); messages stay
  English where built (MCP, logs) and are translated where shown.

**Admin, MCP and seeding**
- A content type has a write handler (`ContentWriteHandler<T>`, both modes: the seeder, scheduler and relation engine write
  through it) and an admin handler (`AdminCrudModel<T>`, which only delegates writes to it). MCP dispatches through the same
  `IAdminCrudHandler`s as the admin UI: no per-type tool code. Rendering reads through `I…Reader`s, never a write handler.
- What a caller outside the admin screens does with content goes through `IContentOperations` (MCP tools and the management API share it):
  a new content operation gets both an MCP tool and an endpoint (`ContentApiParityTests` fails otherwise).
- The delivery API returns every content type and form field unless it opts out: a type or field that is not for the public is registered
  with `delivered: false` or marked `[NotDelivered]`, and a page type that needs a sign-in says so with an attribute ([28](docs/architecture/28-content-api.md) §8).
- With no `IContentAuthorizationGuard` registered (a host without the admin), the gate refuses every non-system write.
- Never check a role by name (`IsInRole`, `[Authorize(Roles = …)]`, `RequireRole`): require a named or content permission
  ([24-permissions](docs/architecture/24-permissions.md) §6); a role's rights are default rules. `NoHardCodedRoleChecksTests` fails otherwise.
- A column that names a user (`CreatedBy`, `PublishedBy`, `DeletedBy`, `InvitedBy`, `UserId`) needs a personal data contributor
  owner; `PersonalDataUserColumnsTests` fails when a new one has no map entry ([08](docs/architecture/08-identity-auth.md) §13).
  Modules register contributors with `cms.AddPersonalDataContributor<T>()`; erasure must be safe to repeat.
- Code that changes roles, a user's roles, permission rules or a limited API token records an `AccessChange` on
  `IAccessChangeRecorder` after it commits, so add-ons are told ([24-permissions](docs/architecture/24-permissions.md) §13).
- Lists and counts are narrowed to what the user may view only inside `IContentPermissionFilters.Use()` (admin GETs, read-only
  MCP tools); a read by id never is, so a screen or tool that shows one item checks `content.view` on it (404 if refused).
- CMS pages are entries in the owning module's `ContentSeed/*.contentseed.json` (Home in the kernel, `/wadmin` in Admin),
  never a seeder class or startup step. The seed owns `/` and `/wadmin`. A seed item's id never changes, even when it moves
  to another module: the ledger is keyed by it.
- Bytes never go through a view model (the merger JSON round-trips it on every update); images carry a `BlobHash`.

**Security**
- The CSP `script-src` has no `'unsafe-inline'`: scripts go in files. A CKEditor upgrade needs new SRI hashes in
  `_LayoutAdmin` and `CkEditorLanguage` (its translation files) and a new `CspPolicyBuilder.CkEditorScriptSource`.
- Rich text is sanitized on save by `[FormProperty(EditorType = EditorType.RichText)]`; never render other
  stored content with `@Html.Raw`. Build input attributes with `FormAttributeBuilder` (it encodes once).
- Links that leave the request (emails, MCP metadata) use `IPublicUrlBuilder`, never the `Host` header. A link to `/wadmin`,
  `/Identity`, `/mcp` or `/api` uses its `AbsoluteForAdmin…` methods: a site's public name may serve none of them.
- There is no conventional `{controller}/{action}` route, on purpose: it would expose page controllers past the
  published/visibility checks.

**Consent**
- Every first-party cookie a module or host sets is declared with `cms.AddCookie(new CookieDeclaration(...))`; the Consent
  module's banner and cookie list widgets read `ICookieRegistry`. The consent choice is client-side (a first-party cookie per
  host name with `Consent:PolicyVersion`): never vary a cached public response by consent, and never add inline script block Csp
  policy (tagged scripts are `type="text/plain"` with `data-consent-category`). Rich-text embeds stay stripped (Area 26).

**Infrastructure**
- Not tied to Serilog or PostgreSQL: the log pipeline's only Serilog-aware type is `SerilogLogEntrySink`, and EF queries
  stay provider-portable.
- No `HasData` on CMS tables: EF diffs seed data even for tables a host migration context excludes, so every host would
  be asked for a spurious migration.

## Testing

- Test projects live under `tests/`, one per source project (NUnit + NSubstitute). Each references
  only its own source project and mocks cross-project dependencies, so it runs independently.
- Coverlet enforces **100% line + branch** coverage per project on every `dotnet test` run
  (configured in `tests/Directory.Build.props`); the build fails if a project drops below 100%.
- EF-backed data services are tested against the EF Core InMemory provider; everything else uses
  NSubstitute mocks. Coverage excludes generated EF migrations, the scaffolded ASP.NET Identity
  Razor Pages, and the database/Identity-seeding + migration orchestration in
  `WebWayCMS.Kernel/Startup/`, the modules' `Startup/` and their `…Module` classes (`[ExcludeFromCodeCoverage]`; validated by
  running the app). `WebWayCMS.Host.Tests` covers the modules together (seeds, translations, every module combination).

## Code Conventions

- File-scoped namespaces, nullable reference types enabled
- **One top-level type per file** (class, record, interface, enum, struct, delegate), the file named after the
  type; an interface and its implementation are separate files; tests included. Nested types are fine.
- **Infrastructure is generic, never per feature.** Don't add a seeder, registry or startup step for one area
  (e.g. "user management pages"); extend the generic mechanism (JSON seed data, handler registry, …) instead.
- Private fields: `_camelCase`; async methods: suffix `Async`
- ViewModels: `{Name}ViewModel.cs`; DTOs: `{Name}DTO.cs` (in the owning package's `Data/Models/`)
- Constructor injection with `?? throw new ArgumentNullException(nameof(...))`
- Fallible operations return `(bool Success, string? ErrorMessage)` tuples
- Async methods include `CancellationToken ct = default`
- Logging: `Serilog.Log.ForContext<ClassName>()`
- Controller routing: attribute-based with `[RequirePermission(key)]` (or `[Authorize]`), `[ValidateAntiForgeryToken]`
- Test naming: `MethodName_Scenario_ExpectedBehavior`, NUnit constraint model (`Assert.That(...)`)
- Import order: System > Microsoft > Third-party > Project
- Configuration form fields use `[FormProperty]` attribute with `EditorType` enum
- Admin scripts exist in two places: the `Views/**/{edit,drag,PageZonesEdit,PageUpsert,form-components,relation-modal,relation-children}.js`
  sources and the `wwwroot/js/*` copies the `CopyViewScripts` MSBuild target generates on every build.
  Edit only the `Views/**` source — a hand-edit to a `wwwroot` copy is silently reverted by the next build.
  The shared admin styles are SCSS in **Accounts** (`WebWayCMS.Accounts/Styles/`, because the account pages use them and
  Admin depends on Accounts): `admin.scss` (partials in `Styles/admin/`, in cascade order; `_variables.scss` feeds the
  `--admin-*` custom properties) is compiled into its `wwwroot/css/admin.css` (`~/_content/WebWayCMS.Accounts/css/…`);
  `WebWayCMS.Admin/Styles/content-zone-edit.scss` into Admin's. Each project's `CompileSass` target does it on every build
  (`npx sass`, Node needed); never hand-edit the CSS. The generated files stay committed (the `wwwroot` glob is evaluated
  before any target runs). All these targets run `BeforeTargets="BeforeBuild"`, ahead of the static web asset targets, so the
  build-time fingerprint/ETag/length matches the generated file; keep them there.
  Shared client helpers live on `window.WebWayAdmin` in `wwwroot/js/admin.js` (loaded first by `_LayoutAdmin`):
  `token()` (the layout's `csrf-token` meta), `request`/`fetchJson`/`fetchText` (antiforgery header, `{ json }`
  bodies, throw the server's `{ error }`), `ready`, `isEmptyGuid`, `initRichTextEditors(container)`; `admin.js` also handles every
  `form[data-confirm]`. Use them instead of a local token lookup or fetch wrapper. A view-level script that runs
  before the layout's scripts (the zone editor's) loads with `defer`.
- **Admin screens are built from shared partials** in `WebWayCMS.Admin/Views/Shared` (models are records in
  `WebWayCMS.Admin/Models/Partials`, namespace `WebWayCMS.Admin.Partials`): `_AdminPageHeader` (crumbs, title,
  node id/subtitle, "New …", actions, the item's Permissions link), `_EmptyState`, `_RowPublishToggle`, `_RowMenu` (⋯ menu: extra items,
  Version history, Delete via the shared modal) and `_UpsertForm` (validation summary, `returnUrl` round trip via
  `AdminReturnUrl.Resolve`, `<form-fields>`, `_UpsertPublishActions` or Save, Cancel). Extra markup goes in as
  Razor templates (`ItemsBefore = @<a …>…</a>`). Flash messages use `TempData.FlashSuccess/FlashError/Flash`
  (`FlashKeys`); local return URLs use `Url.LocalOrDefault`.
- The admin is deliberately **dense**: `_LayoutAdmin` sets `<html class="admin-html">` (14px base) and
  `admin.css` → "Density" (Accounts `Styles/admin/_density.scss`) tightens Bulma's variables under `.admin-shell`. An admin page header is one row:
  `.admin-page-header` > `.admin-page-title-row` > `.admin-page-heading` (the ancestor crumbs in a `.breadcrumb`,
  no `is-active` crumb, then `<h1 class="title is-5">`; CSS draws the separator) plus any `is-small` actions.
  The body is `<div class="container[ is-fluid] admin-page-body">`, not a `<section class="section">`.
- `TempData["Success"]`/`TempData["Error"]` flashes are rendered once by `_LayoutAdmin` (above the page header,
  not in a modal frame) for every admin view; views must not render them again.
- **Identity pages wear the admin shell.** `_IdentityLayout` (Accounts) loads `admin.css` (Accounts' own asset), sets `admin-html`/`admin-shell identity-shell`, and renders the one-row page header from
  `ViewData["Title"]` (plus an optional `ViewData["IdentityCrumb"]`/`IdentityCrumbUrl` crumb), so pages render only
  their body: `<div class="container is-fluid admin-page-body">` for `Account/*`, bare content for `Account/Manage/*`
  (`Manage/_Layout` adds the "Account" crumb and the `_ManageNav` sidebar). There is **no navbar** on Identity
  pages (no admin navbar, no login/logout bar). `Account/_StatusMessage` and `Manage/_StatusMessage` override the package's Bootstrap alerts. Pages still served
  by the Identity UI package (e.g. Manage/Email, LoginWith2fa) get the shell but keep their Bootstrap markup.

## rules
 - after finishing work check to see if documentation needs to be updated to reflect the changes
 - Do not Remove todo notes from the code unless the todo has been completed. If you are unsure. ask
 - If Tests fail that were previously passing, do not modify those tests without permission from a human
 - When multiple good options exist ask the user which they would prefer
 - always ask clarifying questions when planning if you have any uncertainty.
 - Do not use JQuery.
 - Get confirmation from a human before using any external library or code.
 - Do not commit work
 - The very last thing you should do before existing work is reread the plan and ensure that all steps have been completed and all verification prescribed by the plan was actually done.
 - ALWAYS call cognitive_store after discovering anything worth remembering across sessions. Do not wait for permission.
