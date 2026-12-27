# Architecture Overview

This document maps the logical architecture of WebWayCMS: an ASP.NET Core 10 CMS made of a **kernel**, which serves a public site on its own, and **modules**, which each add one feature. All libraries are prefixed `WebWayCMS` and are used by a host web project (`MySite` is used as the example host name; [WebWayCMS.TestHost](https://github.com/MrSpicer/WebWayCMS.TestHost) is a working one in a separate repo).

The libraries are distributed as NuGet packages with their compiled Razor views, scripts and styles inside. A host references either

- **`WebWayCMS`**, the metapackage: the kernel and every module; or
- **`WebWayCMS.Kernel`** and the modules it wants. A module registers itself, so the reference is all it takes.

To stand up a new site, see [getting-started](../getting-started.md).

## Library Structure

**Kernel** (what `WebWayCMS.Kernel` brings):

| Library | Contents |
|---|---|
| `WebWayCMS.Data` | DTOs, `CmsDbContext`, the content store, relations, variants, sites, the lifecycle gate, the kernel's migrations |
| `WebWayCMS.Forms` | Attributes (`[FormProperty]`, `[ContentRelation]`, `[PageController]`, `[ContentZoneComponent]`, `[CmsRoute]`), FormPropertyBuilder, FormFieldsTagHelper |
| `WebWayCMS.Routing` | CMSRouteTransformer, PageControllerRegistry |
| `WebWayCMS.ContentZones` | WidgetRegistry, widget configurations |
| `WebWayCMS.Core` | Public page controllers, write handlers, readers, view models, JSON seeder, HTML sanitizer, and the contracts an admin handler implements |
| `WebWayCMS.Presentation` | ContentZone, Layout, RichText and RouteNavigation components, the fallback `_Layout`, the error view |
| `WebWayCMS.Kernel` | The composition root: `AddWebWayCmsRendering`/`UseWebWayCmsRendering`, module discovery, migrations and provisioning, the pipeline, CSP, caching, health checks, Data Protection, Serilog setup, the Home page seed |

**Modules:**

| Library | Contents | Host kinds |
|---|---|---|
| `WebWayCMS.Accounts` | ASP.NET Core Identity and its pages, passkeys, two-factor sign-in, email, rate limits, users and roles, personal API tokens, and the styles the admin shares with the account pages | all |
| `WebWayCMS.Accounts.Google` / `.Microsoft` / `.GitHub` | One external sign-in each, with its own NuGet dependency | all |
| `WebWayCMS.Admin` | `/wadmin`: content screens, zone editor, preview, form controls, the role guard | admin |
| `WebWayCMS.Media` | Images, the media library, `/media`, the image picker, social images, the Image widget | all |
| `WebWayCMS.Articles` | Articles and article lists, the Article widget | all |
| `WebWayCMS.ContentBlocks` | Content blocks and their widget | all |
| `WebWayCMS.PageHistory` | Page and page layout history: entries, compare, revert | all |
| `WebWayCMS.Scheduling` | Scheduled publish and unpublish | admin |
| `WebWayCMS.EditingAwareness` | Presence and change notices | admin |
| `WebWayCMS.UserManagement` | The Users and User Roles widgets and pages | admin |
| `WebWayCMS.Dashboard` | The Dashboard widgets on `/wadmin` | admin |
| `WebWayCMS.Logging` | The database log: store, Serilog sink, Log Viewer widget and page | all |
| `WebWayCMS.Mcp` | The MCP server | all (the server itself: admin) |
| `WebWayCMS.ContentApi` | The management API at `/api/content` | admin |
| `WebWayCMS.ContentDelivery` | The delivery API at `/content-api`: published content as JSON | all |
| `WebWayCMS.Consent` | Cookie registry widgets: consent banner, cookie list and the browser gate | all |

`WebWayCMS.Mcp.Tools` is not a module: it is the small library a module references to offer MCP tools (`AddMcpToolset<T>`) without referencing the server. `WebWayCMS.Widgets` is a second metapackage, with the modules that bring a content widget: ContentBlocks, Media, Articles and Logging.

Project references (nothing else; dependencies only flow downward):

| Library | References |
|---|---|
| `Data`, `Forms` | *(none)* |
| `Routing`, `ContentZones` | Data, Forms |
| `Core` | Data, Forms, Routing, ContentZones |
| `Presentation` | Core, ContentZones |
| `Kernel` | the six above |
| `Mcp.Tools` | Core |
| `Accounts`, `Articles`, `ContentBlocks`, `Scheduling` | Kernel |
| `Accounts.Google`, `.Microsoft`, `.GitHub` | Accounts |
| `Media`, `Logging` | Kernel, Mcp.Tools |
| `Admin` | Kernel, Accounts |
| `PageHistory` | Kernel, Admin, Mcp.Tools |
| `EditingAwareness`, `UserManagement` | Kernel, Accounts, Admin, Mcp.Tools |
| `Dashboard` | Kernel, Accounts, Admin |
| `Mcp` | Kernel, Accounts, Admin, Mcp.Tools |
| `ContentApi` | Kernel, Accounts, Admin |
| `Consent`, `ContentDelivery` | Kernel |
| `WebWayCMS`, `WebWayCMS.Widgets` | modules only; no code of their own |

A module may depend on the kernel and on modules it names, never on a metapackage. A feature without its optional partners still works: articles need no admin, and a page's social image field is hidden when Media is not installed.

**Namespaces follow the area, not the package:** `WebWayCMS.Models.Article` is in `WebWayCMS.Articles`, `WebWayCMS.Data.Models.ImageDTO` in `WebWayCMS.Media`. The area documents name the package where it is not obvious.

---

## Architecture Map

```
┌─────────────────────────────────────────────────────────────────────┐
│  Web Application Layer  (MySite — example host)                     │
│  Program.cs · custom page types · widgets                           │
│  MappingProfile · branding views · wwwroot                          │
└─────────────────────────────────┬───────────────────────────────────┘
                                  │ calls
                                  ▼
┌─────────────────────────────────────────────────────────────────────┐
│  CMS Bootstrap & Application Startup  (WebWayCMS.Kernel)             │
│  ServiceCollectionExtensions · WebWayCmsApplicationBuilderExtensions│
│  (Startup/) · SerilogExtensions                                     │
│  Rendering pair · Admin pair · module discovery · CSP               │
└──┬──────────────┬──────────────┬──────────────┬─────────────────────┘
   │              │              │              │ registers / configures
   ▼              ▼              ▼              ▼
┌──────────┐ ┌───────────────┐ ┌──────────────────┐ ┌──────────────┐
│ Identity │ │ Admin CRUD    │ │ CMS Routing      │ │ Content Zone │
│ & Auth   │ │ Framework     │ │ Subsystem        │ │ Component    │
│          │ │ (WebWayCMS.   │ │                  │ │ Framework    │
│ Users    │ │  Admin)       │ │ CMSRoute         │ │ ContentZone  │
│ Roles    │ │ AdminContent  │ │ Transformer      │ │ ViewComponent│
│ UserSvc  │ │ Controller    │ │ CMSRouteService  │ │ WidgetRegis- │
│ Email    │ │ IAdminCrud    │ │ PageController   │ │ try (DB)     │
│          │ │ Handler       │ │ Base<TConfig>    │ │ [ContentZone │
│          │ │ AdminHandler  │ │ [PageController] │ │ Component]   │
│          │ │ Registry      │ │ [CmsRoute]       │ │              │
│          │ │ ContentZone   │ │ PageController   │ │              │
│          │ │ ApiController │ │ Registry (DB)    │ │              │
└──────────┘ └───────┬───────┘ └──────┬───────────┘ └──────┬───────┘
                     │                │                     │
                     │ resolves       │ extends / reads      │ renders
                     ▼                ▼                     ▼
┌─────────────────────────────────────────────────────────────────────┐
│  Content Domain Models                                              │
│  PageModel · PageLayoutModel · ContentBlockModel · ArticleModel     │
│  ArticleListModel · ContentZoneModel · WidgetRegistrationModel      │
│  CMSRouteModel · PageControllerRegistrationModel                    │
│  ContentWriteHandler<T> · AdminCrudModel<T> · I…Reader              │
│  VersionedModel<T> · RouteRegistrationService                       │
│  ViewModels · ContentZoneConfigurations · MappingProfiles           │
└────────────────────────────────────┬────────────────────────────────┘
                                     │ uses
                                     ▼
┌─────────────────────────────────────────────────────────────────────┐
│  Form Generation & Configuration Metadata                           │
│  [FormProperty] · EditorType · FormPropertyBuilder                  │
│  FormPropertyInfo · FormFieldsTagHelper                             │
│  [PageController] · [ContentZoneComponent]                          │
└─────────────────────────────────────────────────────────────────────┘
                                     │ reads type metadata
                                     ▼
┌─────────────────────────────────────────────────────────────────────┐
│  Data Tier                                                          │
│  IVersionedContent (has-a ContentVersion) ← PageDTO · ArticleDTO    │
│    · CMSRouteDTO · WidgetRegistrationDTO · ...                      │
│  CmsDbContext (content; an IEntityTypeConfiguration<T> per entity)   │
│  IContentStore<T> · IContentZoneService                             │
│  ICMSRouteService · IWidgetRegistrationService                      │
│  IPageControllerRegistrationService                                 │
└─────────────────────────────────────────────────────────────────────┘
                                     │
                                     ▼
                              PostgreSQL Database

┌─────────────────────────────────────────────────────────────────────┐
│  CMS View Components & Presentation  (cross-cutting rendering layer)│
│  Kernel: ContentZone · RouteNavigation · Layout · RichText          │
│  Modules: ContentBlock · Article · Image · LogViewer ·              │
│    Dashboard* · Users · UserRoles, each with its Razor views        │
│  IViewDiscoveryService                                              │
└─────────────────────────────────────────────────────────────────────┘
```

---

## Area Summaries

### [Area 1: Data Tier](01-data-tier.md)
One EF Core context (`CmsDbContext`) holds all content tables, whichever module or host they come from; accounts (`AccountsDbContext`) and the database log (`LoggingDbContext`) have their own. Each module migrates its own tables with its own history table. Entities are discovered through `IEntityTypeConfiguration<T>` classes and reached via `Set<T>()`. Identity (`ContentNode`) is split from version (`ContentVersion`); content types compose a `ContentVersion` via `IVersionedContent`. `IContentStore<T>` provides generic versioned CRUD; `IContentZoneService` manages zones, items, and relation-based slot resolution (an item's `Zone` and a zone's `Owner` relation) with race-safe lazy zone creation on deterministic node ids; `ICMSRouteService` owns URL patterns.

### [Area 2: Form Generation & Configuration Metadata](02-form-generation.md)
Pure-reflection subsystem that drives all admin form rendering from C# attributes. `[FormProperty]` decorates config class properties with editor type, validation hints, and layout options. `FormPropertyBuilder` reflects these into `List<FormPropertyInfo>`. `FormFieldsTagHelper` (`<form-fields for="@Model">`) renders Bulma-styled HTML from that list — no per-type Razor form boilerplate needed.

### [Area 3: CMS Routing Subsystem](03-page-routing.md)
A `DynamicRouteValueTransformer` (`CMSRouteTransformer`) intercepts the `{**slug}` catch-all route and matches the request path against stored route patterns in the `CMSRoutes` table. Routes are owned by pages (derived from Slug), by routable widgets, or declared in code with `[CmsRoute]`. Page data and config are stored in `HttpContext.Items` for the dispatched controller. `PageControllerRegistry` is a singleton that caches page-type metadata from the database.

### [Area 4: Content Zone Component Framework](04-content-zone-framework.md)
Database-backed widget system. Zones are named slots in views, each owned by a page, a page layout or a container item; a zone holds ordered `ContentZoneItemDTO` items (placed through `Zone` relations) referencing a ViewComponent by name plus a JSON config blob. `ContentZoneViewComponent` resolves a zone by direct id, by its owning item (nested), by the page, or by the page layout (`layout = true`), and creates it on first render under a deterministic node id; there are no global zones. `[ContentZoneComponent]`-decorated ViewComponents are reflected into `WidgetRegistrations` rows at startup; `IWidgetRegistry` serves the runtime lookup from that table.

### [Area 5: Content Domain Models](05-content-domain-models.md)
The business logic tier. `VersionedModel<T>` provides version history assembly. Each content type has a write handler (`ContentWriteHandler<T>`: load, save, publish, restore, delete; both host modes), an admin handler over it (`AdminCrudModel<T>`: lists, views, pickers, roles; admin mode) and, where it is rendered, a read-only `I…Reader`. Write handlers include `PageModel`, `PageLayoutModel`, `ArticleListModel`/`ArticleModel` (articles in a list through a containment relation), `ContentBlockModel`, `ImageModel`, `ContentZoneModel`/`ContentZoneItemModel`, `WidgetRegistrationModel`, `PageControllerRegistrationModel`, `ContentTypeRegistrationModel` and `CMSRouteModel`. In-house mapping profiles handle DTO-to-ViewModel mapping.

### [Area 6: Admin CRUD Framework](06-admin-crud-framework.md)
Single `AdminContentController` (in `WebWayCMS.Admin`) handles all content type admin routes by delegating to registered `IAdminCrudHandler` implementations via `AdminHandlerRegistry`. Supports top-level CRUD, a generic children panel and reorder over containment relations, version history, and registry endpoints — all routed without per-type controllers. `ContentZoneApiController` provides a JSON API for inline zone editing. The MCP toolsets dispatch through the same registry.

### [Area 7: CMS Bootstrap & Application Startup](07-cms-bootstrap.md)
The composition root. `AddWebWayCmsRendering` registers the EF contexts, all services, registries, domain models, the in-house `IMapper`, and MVC application parts; `AddWebWayCmsAdmin` layers the admin surface and MCP on top. `UseWebWayCmsRendering`/`UseWebWayCmsAdmin` migrate the database, ensure the default site, sync the registrations (widgets, page types, form components, content types) and code-based routes, and — admin only — seed roles, the admin user and the JSON content seed (every CMS page), then configure the middleware pipeline and map endpoints.

### [Area 8: Identity & Authentication](08-identity-auth.md)
Three seeded roles, `Admin`, `Editor` and `User`, whose rights are permission rules ([Area 24](24-permissions.md)): no code checks a role by name. Admin user is seeded from `AdminUser:Email`/`AdminUser:Password` secrets at startup. Password policy requires 12+ characters with digits, upper, lower, and non-alphanumeric characters, backed by account lockout, hardened auth cookies, and per-IP rate limiting on the auth endpoints.

### [Area 9: CMS View Components & Presentation](09-cms-presentation.md)
CMS ships pre-compiled Razor views via `CompiledRazorAssemblyPart`. The kernel has `LayoutViewComponent` (11 column/layout variants) and `RichTextViewComponent`; each module ships its own widgets with their views. Admin layout partials are in the Admin package's `Views/Shared/`. `IViewDiscoveryService` scans the filesystem to populate `ViewPicker` dropdowns and available controller view lists. Web project views override CMS views by path precedence.

### [Area 10: Web Application Layer](10-web-application.md)
The host project is the top of the dependency graph. It provides five extension surfaces: custom page types (`PageControllerBase<TConfig>` + `[PageController]`), custom widgets (`ViewComponent` + `[ContentZoneComponent]`), custom content types (DTO + entity configuration + `AdminCrudModel<T>`), code-based routes (`[CmsRoute]`), and custom mapping profiles. `ErrorController` handles both exception handler and status code page routes.

### [Area 11: Deployment Modes](11-deployment-modes.md)
The CMS boots either full-stack or rendering-only. `AddWebWayCmsAdmin`/`UseWebWayCmsAdmin` (aliased as `AddWebWayCms`/`UseWebWayCms`) start every installed module, the admin ones included. `AddWebWayCmsRendering`/`UseWebWayCmsRendering` serve published content only. The mode decides which modules take part; the package references decide which code is deployed at all.

### [Area 12: MCP Server](12-mcp-server.md)
`WebWayCMS.Mcp` exposes the admin feature set to AI agents over the Model Context Protocol. Opt-in via the `"Mcp"` config section; every caller sends a per-user personal access token and acts as that user, with the Admin role required and each write checked against its type's roles. Its content toolsets dispatch generically through `IContentOperations`, so every content type is covered without per-type tool code.

### [Area 13: Security](13-security.md)
Cross-cutting defences: a configurable Content-Security-Policy plus fixed security headers, server-side rich-text sanitization at the single save choke point, per-IP rate limiting on the Identity auth endpoints, Identity lockout and cookie hardening, and how the CKEditor license key reaches the browser without an inline script.

### [Area 14: Host Extensibility](14-host-extensibility.md)
A package host can add its own EF-backed content type without touching CMS source. `AddWebWayCms(config, cms => …)` contributes `IEntityTypeConfiguration<T>` into `CmsDbContext`'s model and registers host mapping profiles, content stores, and a migrations-only `CmsExtensionDbContext<TSelf>` that migrates only the host's own tables. Host migrations run after the CMS's, keyed by a separate history table.

### [Area 15: JSON Content Seeding](15-content-seeding.md)
A host (or a satellite content DLL) can ship a JSON file of serialized content that is discovered at startup (embedded resources, a configured disk folder, or `IWebWayCmsBuilder` registration) and created or updated in the database, then published. It reuses the admin CRUD dispatch generically and tracks each item's stable seed id through the `ContentSeedRecords` ledger, re-applying only when the content hash changes. Admin mode only.

### [Area 16: Media Library and Images](16-media-and-images.md)
Uploads are validated by magic bytes, stored in Postgres `bytea` content-addressed by SHA-256 behind a swappable `IMediaBlobStore`, and served from the CMS origin at `/media/{hash}`. Images are versioned content; widgets reference them by node id.

### [Area 17: Content Relations](17-content-relations.md)
A single version-owned `ContentRelation` record that carries every content-to-content link (article lists, zone items and ownership, page parents, config pickers, routes). Relations are declared with one `[ContentRelation]` attribute and come in three kinds: containment, reference and owned. One engine supplies storage, versioning, validation, delete policy, read visibility, admin editing, MCP and seeding.

### [Area 18: Caching](18-caching.md)
Anonymous public output caching and a Published-mode data read cache (both per-process) evicted by a single-row cross-host generation stamp in the database: an EF interceptor bumps it at commit of every public save, and a background poller (default 5 s) picks up other hosts' bumps. TTLs are the backstop; draft-only saves and direct SQL writes do not invalidate.

### [Area 19: Sites](19-sites.md)
Every content node and CMS route row belongs to a site (`Sites`, with host names in `SiteHostnames`). A named EF query filter scopes every content and route read to the current site, and new rows are stamped with it. A request belongs to the site of its host name; other work opens an `ISiteScope`. Sites are declared in content seed `site` blocks and created at boot in both modes; with none declared there is one default site. A host name can serve the public site only, or the admin too.

### [Area 20: Content Lifecycle Gate](20-content-lifecycle.md)
Every content change runs through one gate (`IContentLifecycle`): registered guards may refuse it first (the shipped `PermissionLifecycleGuard` applies the permission rules, item by item through a cascade), and registered handlers get one event per action after the outermost commit. The CMS's own writes (seeder, registration sync, zone creation) run as the system actor; a write that skips the gate is logged. The seam for permissions, workflow, webhooks, audit and search.

### [Area 21: Concurrent Editing Awareness](21-editing-awareness.md)
Advisory presence and change notices on the admin edit screens (the generic edit form, the page and layout zone editors, the single-zone editor) and list rows. A heartbeat every 15 s records the open screen (`EditorPresence`) and answers who else edits the item or its page, plus what changed since the screen loaded. The changes come from a lifecycle handler that records every user's committed change (`ContentActivity`), MCP included. Admin mode only; never blocks a save.

### [Area 22: Scheduled Publishing](22-scheduled-publishing.md)
The admin host publishes a current draft when its publication date arrives and takes the live version down at its end date, through the content type's admin handler (the gate, page cascades and cache bumps included). A date counts only if it was in the future when it took effect, so display dates never fire. Setting a future date needs publish rights, and the schedule runs as the user who set it. List badges show pending schedules.

### [Area 23: Content Variants](23-content-variants.md)
One item can have a variant per language (culture) and segment, each with its own versions, drafts and publish state. Reads fall back along a culture chain that always ends in the default variant; routes are per culture behind a URL prefix; the admin, MCP and seed files all select the variant they write.

### [Area 24: Permissions](24-permissions.md)
The catalogue of permissions (content actions on targets, and named permissions each module declares) and the rules that
allow or deny them to roles, by site, tenant or everywhere, on a type, field, widget, page type or item.

### [Area 26: Cookie Consent](26-consent.md)
Every module declares its first-party cookies in the kernel cookie registry; the Consent module ships restylable banner and cookie-list widgets, a per-site policy version and a CSP-safe browser gate that activates tagged scripts/embeds only after consent and withdraws category cookies.

### [Area 25: Themes](25-themes.md)
Per-site public and admin themes from compiled Razor class libraries: `AddTheme` registers view-only parts, an ambient
theme selects lookup before host/package views, seed/MCP select themes, and the zone editor, pickers and admin/account
styles follow the page and side. Theme packages must be deployed to rendering-only hosts too.

### [Area 27: Personal Data Redaction](27-personal-data-redaction.md)
Replaces a chosen text in every version of one item, in place: what it rewrites, routes, page history, and the seed
ledger.

### [Area 28: Content API](28-content-api.md)
JSON over HTTP, in two packages: the management API (every content operation, for API tokens and the admin's scripts) and the
delivery API (published items, and pages with their zones and widgets, for public front ends).

---

## Dependency Direction Guide

Reading order for newcomers:

```
1. Data Tier            — understand DTOs, versioning, services
2. Form Generation      — understand how admin forms are declared
3. CMS Routing          — understand how URLs map to controllers
4. Content Zone FW      — understand how widgets work
5. Content Domain Models — understand how model classes orchestrate the above
6. Admin CRUD FW        — understand how admin routes are handled
7. CMS Bootstrap        — understand DI wiring and startup sequence
8. Identity & Auth      — understand roles and user service
9. CMS Presentation     — understand embedded views and ViewComponents
10. Web Application     — understand how to extend the CMS in the host project
```

Dependencies only flow downward in this list. A layer only references layers beneath it.

Areas 11–25 (Deployment Modes, MCP Server, Security, Host Extensibility, JSON Content Seeding,
Media and Images, Content Relations, Caching, Sites, Content Lifecycle Gate,
Concurrent Editing Awareness, Scheduled Publishing, Content Variants, Permissions, Themes) are cross-cutting rather than
layered — read them when you need them, in any order.

---

## Related How-To Guides

- [docs/page-system.md](../page-system.md) — Creating a custom page type (step-by-step)
- [docs/widget-system.md](../widget-system.md) — Creating a custom widget (step-by-step)
- [docs/content-system.md](../content-system.md) — Creating a custom content type (step-by-step)
- [docs/form-control-system.md](../form-control-system.md) — Adding a new form control (step-by-step)
