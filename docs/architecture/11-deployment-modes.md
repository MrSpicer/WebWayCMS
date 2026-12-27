# Area 11: Deployment Modes

**Namespaces:**
- `WebWayCMS` — `ServiceCollectionExtensions`, `WebWayCmsApplicationBuilderExtensions` (package `WebWayCMS.Kernel`),
  `WebWayCmsAdminExtensions` (package `WebWayCMS.Admin`)

**Depends on:** every other area (this is a bootstrap concern)
**Consumed by:** Web project `Program.cs`

---

## 1. Two Choices: Packages and Mode

A host decides twice how much of the CMS it has:

- **Which packages it references** decides what is deployed. `WebWayCMS.Kernel` alone serves a public site, with no accounts,
  admin or MCP code in the output; each module package adds its feature; `WebWayCMS` brings everything.
- **Which pair of extension methods it calls** decides its mode, and so which of those modules take part:

| Mode | DI | Startup | What it serves |
|---|---|---|---|
| **Full / admin** | `AddWebWayCmsAdmin(config)` | `UseWebWayCmsAdmin()` | Public site **and** `/wadmin`, plus MCP |
| **Rendering-only** | `AddWebWayCmsRendering(config)` | `UseWebWayCmsRendering()` | Public site only |
| *(alias)* | `AddWebWayCms(config)` | `UseWebWayCms()` | Delegates to the admin pair |

The typical reason to run rendering-only is to put a public front-end in front of the same database
while the editing instance lives somewhere less exposed — no admin routes, no admin assets, and no
MCP endpoint on the public host.

A rendering-only host can also be **isolated**: given one tenant's database and nothing of the rest of the installation. See
[Area 19](19-sites.md#11-isolated-hosts).

Both modes talk to the same `CmsDbContext` and the same tables. There is no separate "published"
store; rendering-only hosts simply have no write surface.

### The read context is a mode boundary (security, not convenience)

Version selection is driven by `IContentReadContext`, registered **per mode**:

- `AddWebWayCmsRendering` registers a sealed `PublishedContentReadContext` that hard-codes
  `ContentReadMode.Published`. A rendering-only host is therefore **physically incapable of serving a
  draft** — there is no code path to a draft read.
- In admin mode the Admin module registers `PreviewAwareReadContext` instead, which serves `Draft` only when the
  user is authenticated as `Admin`/`Editor` **and** the request was marked as a draft read
  (`PreviewConstants.DraftRequestItemKey` in `HttpContext.Items` — set by `CMSRouteTransformer` for
  `/_preview/{nodeId}` and by the page zone editor). The mark is per request; there is no preview cookie.

This is the same boundary described in §5: the rendering path resolves a context that can only ever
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
redeploy. A host with `DataProtection:Certificates` needs the same certificates as the others. Give two hosts different names only when they must not trust each other's cookies. See
[08-identity-auth](08-identity-auth.md#data-protection-key-ring).

### Health endpoints

Both modes map `/healthz/live` (liveness, no checks) and `/healthz/ready` (readiness: the databases are
reachable and migrated), anonymous and never cached; see [07-cms-bootstrap](07-cms-bootstrap.md#2-addwebwaycmsrendering--di-registration-catalog).
A rendering-only host's readiness therefore tracks the database it shares with the admin host.

---

## 2. What Each Mode Registers

Both modes put the host together the same way (`CmsHostSetup`): the kernel, then every referenced module that applies to
this kind of host (`IWebWayCmsModule.HostKinds`, and `NeedsCatalog` on an isolated one), then the host's own callback.

**The kernel, in both modes** — the database, forwarded headers, the content services and registries, the write handlers
and readers of pages, page layouts and zones, the mapper, the Data Protection key ring, the health checks, caching,
localization and `CspOptions`. Full catalog in
[07-cms-bootstrap](07-cms-bootstrap.md#2-addwebwaycmsrendering--di-registration-catalog).

**Modules in both modes** — Accounts and its external sign-ins, Media, Articles, ContentBlocks,
PageHistory, EditingAwareness, Logging, ContentDelivery and Mcp. On a rendering-only host they register no admin handlers, admin screens or MCP tools, the
Mcp module does nothing, and Accounts keeps revoking the API tokens of users whose access ended. An isolated host has none of Accounts, the external
sign-ins and Mcp.

**Modules in admin mode only** — Admin, Dashboard, Scheduling, UserManagement and ContentApi.

A rendering-only host therefore has the write handlers, but nothing reaches them: no controller exposes one, rendering
reads through the read-only `I…Reader`s, and the lifecycle gate refuses every write that is not the system's, because
no authorization guard is registered (see [20-content-lifecycle](20-content-lifecycle.md#4-guards)).

---

## 3. What Each Mode Does at Startup

```
ApplyCmsPendingMigrations
EnsureSites
boot steps: BeforeRegistrations        admin: relation checks, roles and first admin, MCP seed tokens
EnsureContentTypeRegistrationsSeeded
EnsureWidgetRegistrationsSeeded
EnsureFormComponentRegistrationsSeeded
EnsurePageControllerRegistrationsSeeded
EnsureCodeBasedRoutesSeeded
boot steps: BeforeContent
EnsureJsonContentSeeded
boot steps: AfterContent
ConfigureCmsPipeline
```

Both modes run the same sequence and the same middleware pipeline. The difference is which modules take part: only admin mode has
the admin pages' seeds and the boot steps and pipeline steps of the admin features (the admin culture, MCP). A module says which kinds of
host it applies to with `IWebWayCmsModule.HostKinds`.

Note that **both modes run the registration seeders and the site step** (which reads the content
seed's `site` blocks in both modes, so whichever host boots first creates the same sites; see
[Area 19](19-sites.md)), and both apply migrations. A
rendering-only instance is therefore not read-only against the database — it will migrate the
schema, insert registration rows and seed content on startup. If that is not what you want (for example, several
rendering replicas behind a load balancer), set

```
Tenancy__Provision=false
```

The host then skips the whole sequence but the last step. `/healthz/ready` answers 503 until another host has migrated the
databases. A module only this host has is not registered or seeded, so let a host with every content module prepare them. An
isolated host never prepares a database, whatever this setting says. The `WEBWAYCMS_SKIP_*` variables turn off single steps
([Area 7](07-cms-bootstrap.md#6-environment-variable-overrides)).

---

## 4. What Lives in `WebWayCMS.Admin`

`WebWayCMS.Admin` is a `Microsoft.NET.Sdk.Razor` class library (`AddRazorSupportForMvc`) with MVC views only; the account
pages are Razor Pages in `WebWayCMS.Accounts`.

**Controllers**
| Type | Route |
|---|---|
| `AdminContentController` | `[Route("wadmin")]` — the generic CRUD dispatcher for every content type |
| `AdminContentZoneController` | `[Route("wadmin/contentzones")]` — the inline zone editor |
| `ContentZoneApiController` | `[Route("api/contentzones")]` — JSON API for inline zone editing |
| `GenericAdminPageController` | `[PageController]` page type behind `[RequirePermission(KernelPermissions.UseAdmin)]` (`admin.use`) |

**Handlers** — `AdminHandlerRegistry` (the implementation only; the interfaces and `AdminCrudModel<T>` are in
`WebWayCMS.Core`, so a content module has its admin handlers without depending on this package).

**Views** — the screens of the kernel's content types and registries, the form controls, the zone editor, and `Shared/`
(`_LayoutAdmin`, `_AdminNavbar`, `_DeleteConfirmModal` and the shared partials). A module ships its own screens: articles in
`WebWayCMS.Articles`, images in `WebWayCMS.Media`, and so on.

**Assets** — `wwwroot/css/content-zone-edit.css` and `wwwroot/js/{admin,content-zone-edit,content-zone-drag,page-upsert,page-zones-edit,form-components,relation-modal,relation-children}.js`,
served as `~/_content/WebWayCMS.Admin/...`. `admin.css`, Bulma, Font Awesome and `cms-text.js` are in Accounts, whose pages
use them too.

---

## 5. What a Rendering-Only Host Guarantees

In rendering-only mode the admin modules are skipped, so **no admin route is mapped and no admin handler is resolvable**:
the `WebWayCMS.Admin` application part is removed, and `AdminContentController`'s attribute routes are never discovered by
`MapControllers()`. This holds even when the admin packages are in the output, as they are for a host on the `WebWayCMS`
metapackage that picks its mode by configuration.

To keep the code off a public server as well, reference `WebWayCMS.Kernel` and the modules the site shows (for example
`WebWayCMS.Widgets`) instead of the metapackage. Then there is no admin, Identity or MCP assembly in the output at all.

Hosts that share a database should have the same **content** modules. A host without one leaves its data alone (see
[14-host-extensibility](14-host-extensibility.md)): public pages skip its widgets, and page types it would serve answer 404.

A page renders in its Page Layout only when this host has the layout's file. The seeded **Admin** layout names
`_LayoutAdmin`, which is in the admin package, so on a rendering-only host a page set to it keeps its `_ViewStart`
layout. The views, controllers and widgets of a module for another kind of host are not added to this one at all.

A rendering-only host seeds content like any other, from the modules it has: the kernel's Home page and default page layout,
its other modules' and its own seed files. So `/` answers on a database no admin host has ever started against. The admin
pages wait for a host that has the admin. The seed ledger and the provisioning lock keep hosts on one database from seeding
twice.

---

## 6. Choosing a Mode

Use **full/admin** unless you have a specific reason not to — it is the default and the alias
`AddWebWayCms`/`UseWebWayCms` points at it.

Use **rendering-only** when the host is internet-facing and editing happens elsewhere. Pair it with
`Tenancy:Provision=false` (§3) so the public replicas leave migrating and seeding to the admin host. Make it **isolated** when it
serves one tenant and must not be able to reach the others.

```csharp
// Public front-end
builder.Services.AddWebWayCmsRendering(builder.Configuration);
// ...
app.UseWebWayCmsRendering();
```

---

*See also:* [07-cms-bootstrap](07-cms-bootstrap.md) for the full registration catalog and pipeline
order, [06-admin-crud-framework](06-admin-crud-framework.md) for what the admin surface does,
[12-mcp-server](12-mcp-server.md) for the MCP endpoint that only admin mode maps, and the TestHost repo's `KernelHost/` for a
host on the kernel alone and `MinimalHost/` for a public site on the kernel and only the modules its pages use.
