# Area 11: Deployment Modes

**Namespaces:**
- `WebWayCMS` — `ServiceCollectionExtensions`, `WebWayCmsApplicationBuilderExtensions`
- `WebWayCMS.Admin` — admin controllers, admin Razor views, `AdminHandlerRegistry`, admin `wwwroot`

**Depends on:** every other area (this is a bootstrap concern)
**Consumed by:** Web project `Program.cs`

---

## 1. Two Modes, One Codebase

A host chooses how much of the CMS to switch on by picking a pair of extension methods:

| Mode | DI | Startup | What it serves |
|---|---|---|---|
| **Full / admin** | `AddWebWayCmsAdmin(config)` | `UseWebWayCmsAdmin()` | Public site **and** `/wadmin`, plus MCP |
| **Rendering-only** | `AddWebWayCmsRendering(config)` | `UseWebWayCmsRendering()` | Public site only |
| *(alias)* | `AddWebWayCms(config)` | `UseWebWayCms()` | Delegates to the admin pair |

The typical reason to run rendering-only is to put a public front-end in front of the same database
while the editing instance lives somewhere less exposed — no admin routes, no admin assets, and no
MCP endpoint on the public host.

Both modes talk to the same `CmsDbContext` and the same tables. There is no separate "published"
store; rendering-only hosts simply have no write surface.

### The read context is a mode boundary (security, not convenience)

Version selection is driven by `IContentReadContext`, registered **per mode**:

- `AddWebWayCmsRendering` registers a sealed `PublishedContentReadContext` that hard-codes
  `ContentReadMode.Published`. A rendering-only host is therefore **physically incapable of serving a
  draft** — there is no code path to a draft read.
- `AddWebWayCmsAdmin` replaces it with `PreviewAwareReadContext`, which serves `Draft` only when the
  user is authenticated as `Admin`/`Editor` **and** the request was marked as a draft read
  (`PreviewConstants.DraftRequestItemKey` in `HttpContext.Items` — set by `CMSRouteTransformer` for
  `/_preview/{nodeId}` and by the page zone editor). The mark is per request; there is no preview cookie.

This is the same DI boundary described in §5: the rendering path resolves a context that can only ever
return published rows.

### Cache staleness on split deployments — solved

Both modes register the caching stack from [18-caching](18-caching.md): an output cache for
anonymous public responses and a data read cache for published-mode reads, both per-process, both
evicted by a **cross-host generation stamp in the shared database**. The admin host's interceptor
bumps the stamp at commit of every public save; every rendering-only host polls the stamp
(`Caching:GenerationPollInterval`, default 5 s) and evicts its caches when it moves. A publish
therefore appears on the rendering instances within one poll interval, and on the admin host itself
within milliseconds. The cache TTLs (`Caching:*Expiration`, default 10 min) are the backstop for
failed bumps and database outages; draft-only saves and direct SQL writes do not invalidate.

### Shared cookies and tokens across hosts

Both modes persist the Data Protection key ring to the shared database under one application name
(`DataProtection:ApplicationName`, default `WebWayCMS`), so a sign-in, an antiforgery token or an emailed
invitation/password-reset link issued by one host is valid on every other host, and all of them survive a
redeploy. Give two hosts different names only when they must not trust each other's cookies. See
[08-identity-auth](08-identity-auth.md#data-protection-key-ring).

### Health endpoints

Both modes map `/healthz/live` (liveness, no checks) and `/healthz/ready` (readiness: the shared database is
reachable), anonymous and never cached; see [07-cms-bootstrap](07-cms-bootstrap.md#2-addwebwaycmsrendering--di-registration-catalog).
A rendering-only host's readiness therefore tracks the database it shares with the admin host.

---

## 2. What Each Mode Registers

`AddWebWayCmsAdmin` calls `AddWebWayCmsRendering` first, so the admin mode is strictly additive.

**`AddWebWayCmsRendering`** — the database, forwarded headers, all content services and registries,
all domain models under their **domain interfaces**, the mapper, Identity + cookie hardening, the
database-backed Data Protection key ring, the health checks, rate limiting, `CspOptions`, and the `WebWayCMS.Core` / `.Forms` / `.Presentation` application parts.
Full catalog in [07-cms-bootstrap](07-cms-bootstrap.md#2-addwebwaycmsrendering--di-registration-catalog).

**`AddWebWayCmsAdmin` adds:**
- the `"notreserved"` route constraint
- `IAdminHandlerRegistry` → `AdminHandlerRegistry`
- one `IAdminCrudHandler` per admin screen, each over the already-registered write handler, and the role guard that
  authorizes writes
- the `WebWayCMS.Admin` assembly as an `AssemblyPart` **and** a `CompiledRazorAssemblyPart`
- `AddWebWayCmsMcp(configuration)`
- the startup step that runs the JSON content seeder (a rendering-only host shares the admin host's database and
  never seeds; see [15-content-seeding](15-content-seeding.md))

A rendering-only host therefore has the write handlers, but nothing reaches them: no controller exposes one, rendering
reads through the read-only `I…Reader`s, and the lifecycle gate refuses every write that is not the system's, because
no authorization guard is registered (see [20-content-lifecycle](20-content-lifecycle.md#4-guards)).

---

## 3. What Each Mode Does at Startup

```
UseWebWayCmsRendering                  UseWebWayCmsAdmin
─────────────────────                  ─────────────────────
ApplyCmsPendingMigrations              ApplyCmsPendingMigrations
EnsureDefaultSite                      EnsureDefaultSite
                                       EnsureContentRelationsValid
                                       EnsureCmsRolesAndAdminSeeded
                                       EnsureMcpSeedTokens
EnsureContentTypeRegistrationsSeeded   EnsureContentTypeRegistrationsSeeded
EnsureWidgetRegistrationsSeeded        EnsureWidgetRegistrationsSeeded
EnsureFormComponentRegistrationsSeeded EnsureFormComponentRegistrationsSeeded
EnsurePageControllerRegistrationsSeeded EnsurePageControllerRegistrationsSeeded
EnsureCodeBasedRoutesSeeded            EnsureCodeBasedRoutesSeeded
                                       EnsureJsonContentSeeded
ConfigureRenderingPipeline             ConfigureAdminPipeline
```

The only differences: admin mode seeds roles and the admin user, runs the JSON content seeder (which
creates every page the CMS ships, Home and the `/wadmin` pages included), and
its pipeline calls `MapWebWayCmsMcp()` before mapping endpoints. Both pipelines run the identical
`ConfigureSharedMiddleware` and `MapCmsEndpoints`.

Note that **both modes run the registration seeders and the default-site step** (which reads the content
seed's `site` block in both modes, so whichever host boots first creates the same site; see
[Area 19](19-sites.md)), and both apply migrations. A
rendering-only instance is therefore not read-only against the database — it will migrate the
schema and insert registration rows on startup. (It will **not** seed JSON content — that is
admin-mode only.) If that is not what you want (for example, several
rendering replicas behind a load balancer), set the skip variables:

```
WEBWAYCMS_SKIP_MIGRATIONS=true
WEBWAYCMS_SKIP_DEFAULTSITE=true
WEBWAYCMS_SKIP_DEFAULTCONTENTTYPES=true
WEBWAYCMS_SKIP_DEFAULTWIDGETS=true
WEBWAYCMS_SKIP_DEFAULTPAGECONTROLLERS=true
WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS=true
WEBWAYCMS_SKIP_CODEBASEDROUTES=true
```

---

## 4. What Lives in `WebWayCMS.Admin`

`WebWayCMS.Admin` is a `Microsoft.NET.Sdk.Razor` class library (`AddRazorSupportForMvc`). It
contains MVC views only — no Razor Pages; the Identity pages stayed in `WebWayCMS.Presentation`.

**Controllers**
| Type | Route |
|---|---|
| `AdminContentController` | `[Route("wadmin")]` — the generic CRUD dispatcher for every content type |
| `AdminContentZoneController` | `[Route("wadmin/contentzones")]` — the inline zone editor |
| `ContentZoneApiController` | `[Route("api/contentzones")]` — JSON API for inline zone editing |
| `GenericAdminPageController` | `[PageController]` page type behind `[Authorize(Roles = "Admin")]` |

**Handlers** — `AdminHandlerRegistry` (the implementation only; the interfaces and
`AdminCrudModel<T>` stay in `WebWayCMS.Core` so a content type's handlers don't depend on this assembly).

**Views** — `AdminArticle/`, `AdminCMSRoute/`, `AdminContentBlock/`, `AdminContentZone/`,
`AdminPage/`, `AdminShared/`, `GenericAdminPage/`,
`PageControllerRegistration/`, `WidgetRegistration/`, and `Shared/` (`_LayoutAdmin`,
`_AdminNavbar`, `_DeleteConfirmModal`).

**Assets** — `wwwroot/css/{admin,content-zone-edit}.css` (Bulma and Font Awesome come from Presentation's `wwwroot`),
`wwwroot/js/{admin,content-zone-edit,page-upsert,page-zones-edit}.js`, served as
`~/_content/WebWayCMS.Admin/...`.

---

## 5. The Split Is a DI Boundary, Not an Assembly Boundary

This is the important caveat. Rendering-only mode does not *remove* the admin code from the
deployment:

- `WebWayCMS.csproj` has a `<ProjectReference>` to `WebWayCMS.Admin` (and to `WebWayCMS.Mcp`), so
  the umbrella package always brings both along.
- `EnsurePageControllerRegistrationsSeeded` and `EnsureCodeBasedRoutesSeeded` reference
  `typeof(AdminContentController).Assembly` to decide what to scan — and both run in the rendering
  path. The admin assembly is loaded either way.

What rendering-only actually guarantees is that **no admin route is mapped and no admin handler is
resolvable**: `MapAdminTypes` never runs, so the `WebWayCMS.Admin` application part is never added
and `AdminContentController`'s attribute routes are never discovered by `MapControllers()`.

Treat it as defence in depth for a public host, not as a way to ship a smaller artifact.

The admin layout (`_LayoutAdmin`, the file of the seeded **Admin** Page Layout) renders only in admin mode: its navbar
injects admin services. Any page may pick any Page Layout, so a public page set to the Admin layout answers 500 on a
rendering-only host (known issue L14). Public pages should use a public layout.

A rendering-only host seeds **no content**, not even a Home page: the CMS's pages are JSON seed content
(`cms-pages.contentseed.json` in the admin assembly) and only the admin host runs the content seeder. A
rendering-only host shares its database with an admin host, which seeds them; on a database no admin host
has started against, `/` answers 404.

---

## 6. Choosing a Mode

Use **full/admin** unless you have a specific reason not to — it is the default and the alias
`AddWebWayCms`/`UseWebWayCms` points at it.

Use **rendering-only** when the host is internet-facing and editing happens elsewhere. Pair it with
the skip environment variables from §3 so the public replicas do not race each other to migrate and
seed.

```csharp
// Public front-end
builder.Services.AddWebWayCmsRendering(builder.Configuration);
// ...
app.UseWebWayCmsRendering();
```

---

*See also:* [07-cms-bootstrap](07-cms-bootstrap.md) for the full registration catalog and pipeline
order, [06-admin-crud-framework](06-admin-crud-framework.md) for what the admin surface does, and
[12-mcp-server](12-mcp-server.md) for the MCP endpoint that only admin mode maps.
