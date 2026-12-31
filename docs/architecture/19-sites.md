# Area 19: Sites and Tenants

**Namespaces:**
- `WebWayCMS.Data.Models` — `SiteDTO`, `SiteHostnameDTO`, `SiteHostnameKind`; `ContentNode.SiteId`, `CMSRouteDTO.SiteId`,
  `ContentSeedRecordDTO.SiteId`
- `WebWayCMS.Data.Services.Sites` — `ISiteContext` / `HostSiteContext`, `ISiteScope` / `SiteScope`, `ISiteResolver` /
  `SiteResolver`, `SiteResolution`, `SiteOptions`, `UnknownHostMode`, `ISiteRegistry` / `SiteRegistry`, `ISiteService` /
  `SiteService`, `SiteDefinition`, `SiteDeclarations`, `SiteInfo`, `SiteHostnameInfo`, `SiteHostnames`
- `WebWayCMS.Data.Services.Tenancy` — `ITenantService`, `ITenantProvisioner`, `ITenantMirror`, `ITenantConnectionResolver`,
  `ITenantDataProtection`, `ITenantSecretPolicy`, `ICatalogGuard`, `TenantOverrideScope`; `WebWayCMS.TenancyOptions`
- `WebWayCMS.Data.Services.Settings` — `ISiteSettings` / `SiteSettings`, `SiteSettingCache`, `ISiteOptions<T>`, `SiteSettingKeys`
- `WebWayCMS.Data.DbContexts` — `CatalogDbContext`, `CmsQueryFilters` (the `Site` filter), `CmsDbContext.CurrentSiteId` /
  `SiteFilterEnabled` / `SiteIdForNewRow`
- `WebWayCMS.Services.ContentSeeding` — `ContentSeedSite`, `ContentSeedHostname`, `ContentSeedSiteReader`, `SeedTargets`
- `WebWayCMS` — `SiteHostMiddleware`, `AdminPathOptions`, `CmsBootStepScope`
- `WebWayCMS.Startup` — `CmsSiteRegistration` (DI, both modes), `CmsSiteSeeder` (the boot step), `CmsSiteBoot`, `SitePreparer`, `TenantProvisioner`, `TenantReconcileService`
- `WebWayCMS.Mcp` — `SiteToolset`, `TenantToolset`, `SiteSettingsToolset`, `SiteGrantToolset`

**Depends on:** Data (entities, `CmsDbContext`), Core (content seed sources)
**Consumed by:** every content and route read and write, in both deployment modes

---

## 1. Overview

Every content node and every CMS route row belongs to a **site**, and every site to a **tenant**. An installation runs one or
more sites. All of them belong to the **default tenant**, in the main database, unless a tenant with a database of its own is
added (§10). A request belongs to the site of its **host name**; all it reads and writes is that site's. One site is the
**default site**, which a single-site installation never has to think about. Sites are declared in content seed files;
a system Admin can also manage them over MCP ([Area 12](12-mcp-server.md)). There is no admin screen for them, and nothing
moves content between sites. User accounts and API tokens are shared by all sites, and media files by the sites of a tenant,
but a user's roles are granted per site ([Area 8](08-identity-auth.md#1-role-model)).

| Piece | What it does |
|---|---|
| `Sites` table (`SiteDTO`) | `Id`, `Name`, `IsDefault` (at most one; filtered unique index `UX_Sites_Default`), `CreatedUtc`, `TenantId`, `DefaultPageLayoutNodeId` (nullable FK → `ContentNodes`, Restrict: the page layout of pages that pick none; set only by the seed, in the database of the site's tenant), `PublicTheme` and `AdminTheme` (nullable installed theme names, max 64; copied by `TenantMirror`, see [25-themes](25-themes.md)). Not versioned and not a content node, since nodes point at sites. |
| `SiteHostnames` table (`SiteHostnameDTO`) | `SiteId`, `Hostname` (lowercase, **unique across all sites**), `IsPrimary`, `Kind` (`Both`, `Public` or `Admin`, §3). |
| `SiteCultures` table (`SiteCultureDTO`) | `SiteId`, `Culture` (lowercase BCP 47, unique per site), `IsDefault` (one per site), `IsPublic` (default on), `Order`. The site's enabled languages. The default culture maps to the `""` variant and its URLs are bare; every other enabled public culture is a URL prefix (`/fr-ca/about`). A culture declared `"public": false` is **admin-only**: usable in the admin and `/_preview?culture=`, but its prefix is never stripped (so a prefixed request is a 404), it gets no `hreflang` links and it never serves as a fallback for another public culture. The default culture is always public. Site configuration, not content. |
| `ContentNodes.SiteId`, `CMSRoutes.SiteId` | FK → `Sites` (Restrict); required on routes. |
| `ISiteContext` | The current site and its cultures (§3). |
| `ContentNodes.SiteId` is null | The item belongs to the whole tenant: images and the widget, page type and content type registrations (`ContentTypeScope.Tenant`). |
| `ISiteScope` | Sets the site of work that is not a request (§4). |
| `ISiteRegistry` | Every site, host name and culture, in memory. |
| `Site` query filter | Scopes every read of nodes, versions, content rows and routes to the current site (§5). |
| Boot step `EnsureSites` | Creates and syncs the declared sites (both modes, §2). |

## 2. Creating the Sites

`CmsSiteSeeder.EnsureSites` runs in **both** modes, right after the migrations and before anything writes a node or a
route. It hands `ISiteService.EnsureSitesAsync` the `site` blocks the content seed declares (`ContentSeedSiteReader`).
Blocks with one id describe one site (`SiteDeclarations.Merge`): the first that says something wins, in seed-source name
order. The block marked `"default": true`, else the first, is the default site.

- **No site yet:** every declared site is created under its declared id. With none declared, a default site is generated
  (`"Default site"`).
- **A declared site exists:** its name, host names and cultures are synced, so a seed change takes effect on the next boot.
  `publicTheme` and `adminTheme` fill only an empty setting and never replace an existing theme.
- **A declared site is new:** it is created beside the others.
- **The declared default is not in the database, and no block names the site that is the default there:** the existing one is
  kept, with a warning, and the declaration is ignored. The content of its files goes to the existing default site.
  A site's id never changes.
- **Two hosts boot a fresh database at once:** the default-site index lets only one insert succeed. The loser clears its
  change tracker and reads the winner's site.

**Every site has the same default language.** The text a package ships is the `""` variant, so it has one language. A
declared site with another default culture than the default site's is refused: it is not created, and its files are skipped,
with a warning.

A declaration's `cultures` list is synced on every boot (a declaration without one leaves the existing
cultures alone): tags are trimmed and lowercased and invalid ones skipped; the culture marked `default`
(else the first) maps to the `""` variant, and the rest become URL prefixes. Each declared culture's
`public` flag (absent = true) is applied as declared, and the default culture is always public; a culture
that is no longer declared keeps its flag. Changing the site's existing default
culture is refused with a warning (the old default keeps the `""` variant; the requested tag is enabled as a prefix),
because the `""` variant is the default culture and moving it would strand existing content and rows. Enabling a new
culture whose tag is already the first segment of a route of that site (in the database of its tenant) is refused with a
warning, so it can never shadow a live URL. It is also refused while that database can't be read.

A site that is no longer declared stays, with its content and host names.

The `site` blocks are read in both modes so that whichever host boots first creates the same sites.
With seeding off (`ContentSeed:Enabled=false` or `WEBWAYCMS_SKIP_CONTENTSEED=true`) no block is read and a default site is
generated. `WEBWAYCMS_SKIP_DEFAULTSITE=true` skips the step, for a host without a database. A host that only renders
databases another host maintains sets `Tenancy:Provision=false` instead ([Area 11](11-deployment-modes.md)).

**A site added while the host runs** (MCP `create_site`) gets what a boot gives it at once: its registrations, its Home and
Dashboard and every other `everySite` seed (`ISitePreparer`, under the provisioning lock). Create sites on a host that prepares
databases: on another one the site stays empty until one that does starts.

**Deleting a site** (`ISiteService.DeleteAsync`, MCP `delete_site`) is refused while it has content. Every site has at least its
registrations and seeded pages, so that is the usual answer; `deleteContent: true` deletes all of it, history included, with the
site's routes, seed ledger and settings. The default site can't be deleted.

`SiteRegistry` is a singleton that keeps every site, host name and culture in one snapshot, so a request never queries
them. It loads on first use, with a synchronous query (the site is read while EF evaluates the filter's parameters), and
again after a change of a site or a public change on any host (with the other registries, see [Area 18](18-caching.md)) or
after 60 seconds. A
failed reload keeps the last good snapshot. What a load logs asks the registry again (the database log sink tags each entry
with its site's tenant): such a call is answered from the last snapshot and never starts another load. `IsolatedSiteRegistry`
does the same.

**Upgrading a database** that predates sites: the `AddSites` migration inserts a default site under a
generated id, but only when `ContentNodes` or `CMSRoutes` already has rows. It places every existing
node and route in that site before making the columns required. A seed `site` block naming another id is
then ignored with the warning above.

## 3. The Site of a Request

`SiteResolver` looks the request's host name up, once per request: first with its port (`localhost:5001`), then without.
Case and a trailing dot do not matter. `HostSiteContext` (`ISiteContext`) then answers that site wherever the request reads
or writes.

**A name no site declares** shows the default site, so a fresh installation needs no host names. With
`Sites:UnknownHost=NotFound` it gets 404 for everything except the health checks. Use that on a public server, so a name
someone else points at it shows nothing.

```json
"Sites": { "UnknownHost": "NotFound" }
```

**The name comes from the `Host` header only.** `X-Forwarded-Host` is not read. A reverse proxy must pass the original host
through (nginx: `proxy_set_header Host $host;`), or every request looks like the proxy's own name.

**Host-name kinds** split a site's names between its visitors and its editors:

| Kind | Serves |
|---|---|
| `Both` (default) | the public site and the admin paths |
| `Public` | the public site; the admin paths are 404 |
| `Admin` | the public site and the admin paths |

The admin paths are `/wadmin`, `/_preview`, `/Identity`, `/api` and what modules add to `AdminPathOptions.Paths` (MCP adds its
endpoint and its OAuth metadata). `SiteHostMiddleware` answers the 404 before anything else runs, so no endpoint, sign-in or
cache is reached. As soon as **any** name in the installation is `Public` or `Admin`, an undeclared name no longer serves
the admin paths either. Until then it does, as in an installation that declares no names.

A kind is not access control. Whoever can reach the server can send any `Host` header, so the admin still depends on its
sign-in. To keep the admin off a public server, deploy a rendering-only host ([Area 11](11-deployment-modes.md)).

Links to pages (canonical, `hreflang`, sitemap) use the site's own `PublicUrl:BaseUrl` setting, else the host's, else `https://` and a host
name of the site, its primary one unless that is an `Admin` name and it has another. Links to the admin paths (account emails, MCP metadata) use
`PublicUrl:AdminBaseUrl` in the same way, else `https://` and the site's `Admin` (or `Both`) host name when its names are split, else the address of
the page links. Neither uses the request's `Host` header outside Development. Code asks for them with `IPublicUrlBuilder.Absolute` and
`AbsoluteForAdmin`.

### Settings of a site

Some settings can be different per site or per tenant. They are read in layers: the site's value, else its tenant's, else the
host's configuration. A site Admin sets them with MCP `set_site_setting`; `SiteSettingKeys` lists what can be set (public URL,
SMTP, turning MCP off, CSP, CKEditor key, media limits, registration, robots.txt, the types that need approval: `Review:ApprovalTypes`,
[Area 24](24-permissions.md#10-review)) and what only a system Admin sets (`Smtp:*`, `PublicUrl:*`). A
secret is stored encrypted and never shown.

`SiteSettingCache` keeps each site's rows in memory until a setting changes on any host, or for 60 seconds. When the
database can't be read, the last known rows are used. A host that has none yet answers **503** rather than run a site on the
host's configuration, which could send its mail from another site's account.

## 4. The Site of Other Work

Work outside a request has no host name, so it says which site it is for:

```csharp
foreach (var siteId in _siteRegistry.SiteIds)
{
    using var site = _siteScope.Use(siteId);
    using var scope = _scopes.CreateScope();
    // reads and writes here are that site's
}
```

`ISiteScope` is ambient (it follows the async flow, like `SystemActorScope`), and an open scope wins over the request's
site. With neither, `ISiteContext.SiteId` **throws**: a background job that forgot its site fails instead of working on
the wrong one. `UseNoSite()` is for work on tables that belong to no site, such as users; content reads find nothing in it
and content writes throw. Open the site scope outside any variant or actor scope.

| Work | Site |
|---|---|
| Registration syncs (content types, widgets, page types), code routes, content seed | once per site |
| Form component sync | none (its table belongs to no site) |
| Boot steps | once per site, or none with `CmsBootStepScope.NoSite` (roles and first admin, MCP seed tokens) |
| Scheduled publishing | once per site; a site whose run fails does not stop the others |
| Editing awareness pruning | none: it deletes old rows of every site in one pass |
| Lifecycle handlers after a write | the site of the write |
| Registry loads | the site they are for |

## 5. The `Site` Query Filter

`CmsQueryFilters.ApplySite` adds the named query filter `Site` at the end of `CmsDbContext.OnModelCreating`,
after every model extension, so host content types are covered too:

| Entity | Filter |
|---|---|
| `ContentNode` | `SiteId == current`, or null (the whole tenant's) |
| `ContentVersion` | the same, by its `Node` |
| every `IVersionedContent` root entity (CMS and host types) | the same, by its `Version.Node` |
| `CMSRouteDTO` | `SiteId == current` |

The filter expression reads `CmsDbContext.SiteFilterEnabled` and `CurrentSiteId`, which EF re-binds to the
context running each query. It is off when the context has **no** `ISiteContext` (the design-time factory,
unit tests that build a context directly). With no current site (early boot, `UseNoSite()`) the filter matches nothing.

Rows that hang off a node or version by id (relations, page-history snapshots, editor presence) carry no
filter of their own. They are reached through an id that is already in the current site, or checked against it
(`list_active_editors`, a page history entry opened by its own id). The seed ledger has a `SiteId` in its key. EF's
"required navigation with a filtered principal" warning is ignored for that reason
(`CmsDatabaseRegistration`).

Code that must see past the current site opts out by name: `IgnoreQueryFilters([CmsQueryFilters.Site])`.
That applies to global uniqueness checks:

- `ContentStore.CreateWithNodeIdAsync`: node ids are one key space.
- `CMSRouteService.UpsertAsync`: the route-item ownership check. Patterns are unique **per site**
  (`SiteId`, `Culture`, `Pattern`), so every site has its own `/`, and the collision check sees the current site only.
- `ContentRelations.AnyInAnotherSiteAsync`: tells a picked item of another site from a deleted one, so the form can say "the
  selected item belongs to another site".
- `MediaLibrary`: the "blob still used by an image" checks, because the media library belongs to the tenant.

## 6. Writes

`CmsDbContext.SiteIdForNewRow(preferred)` is the one rule for a new row's site: the `preferred` site when
one is given, else the current site. It throws when a site context exists but no site does, and returns
`Guid.Empty` when there is no site context (unit tests).

- **Content nodes:** `ContentStore` stamps the site when it creates a node (the entity's own non-empty
  `Node.SiteId`, else the current site). **A save never changes a node's `SiteId` or `IsArchived`**:
  `ApplyNodeFields` carries only `IsHidden`, because view models do not carry the other two, so copying
  them would reset them. Moving a node to another site will be its own operation.
- **Route rows:** `CMSRouteService.UpsertAsync` gives a new row its owning node's site (looked up past the
  filter), else the current site. Every route write goes through it.

## 7. Caching

- The output cache key carries the host and the site's id.
- The data read cache keys end with the site (`{typeKey}:{suffix}:{culture}:{segment}:{site}`, and likewise for zones and
  relations).
- The in-memory registries hold one snapshot per site. They are all invalidated together.

A public change in one site empties the caches of every site of its tenant: there is one generation stamp per database.

## 8. Surfaces

- **MCP** ([Area 12](12-mcp-server.md)): the site, tenant, settings and grant tools. `list_sites` answers every site with `isDefault`, `isCurrent`, its host names and its enabled
  cultures (`{ culture, isDefault, isPublic }`).
- **Dashboard:** the Site section's heading names the request's site (`DashboardSiteSummary.SiteName`).
- The admin shows and edits the site of the host name it is opened on. MCP works on the site of the host name it is called
  on, so an agent needs one server entry per site.

## 9. Declaring Sites in Seed Files

```json
{
  "site": {
    "id": "517e0000-0000-4000-8000-000000000001",
    "name": "Example",
    "default": true,
    "hostnames": [
      { "name": "www.example.com", "kind": "Public" },
      { "name": "admin.example.com", "kind": "Admin" },
      "example.test"
    ],
    "cultures": [
      { "culture": "en-us", "default": true },
      { "culture": "fr-ca" },
      { "culture": "es", "public": false }
    ],
    "defaultPageLayout": "@seed:c5ed0000-0000-4000-8000-000000000101"
  },
  "items": [ ... ]
}
```

A file's items belong to the site its block names, and to the default site when it has no block. Declare a second site in a
file of its own. A file marked `"everySite": true` is applied to each site; the CMS's own pages are, so every site has a Home
and a Dashboard. See [Area 15](15-content-seeding.md).

`id` is required (a block without one is ignored with a warning). `name` is optional (blank keeps the
existing name, or a generated one for a new site). `default` marks the default site (else the first declared is). `hostnames`
are names, or objects with a `kind` (§3); a misspelled kind makes the file invalid, so a name is never served with the admin by
mistake. They are trimmed and lowercased, and the first is primary. An invalid host name (a scheme, path or whitespace) or one another site holds is skipped with
a warning. `cultures` is optional (absent keeps the existing enabled cultures); `culture` tags are
normalized lowercase, `default` marks the one culture whose variant is `""` (an existing default cannot be changed —
a warning keeps the old one), `public` (absent = true) marks an admin-only language (the default culture is always
public), and a culture that is already a route's first segment is skipped with a warning. `defaultPageLayout` is applied by the content seeder after its items (it resolves `@seed:` through the
ledger) and synced on every boot, so the seed owns it; `ISiteService.SetDefaultPageLayoutAsync` writes it, and a change
counts as a public change (cache bump). A page layout that is a site's default can't be deleted. The block is not part
of any item's hash, so adding it re-applies nothing.

`publicTheme` and `adminTheme` fill only while the site's stored value is null. `ISiteService.SetThemesAsync(siteId,
publicTheme, adminTheme)` validates installed themes and their supported sides, saves, mirrors and invalidates the
registry. `Themes:Ignore` (`Admin`, `Public`, `All`) disables themes for a side. See [25-themes](25-themes.md).

## 10. Tenants

A tenant is one customer's data: its sites, content, routes and media in **a database of its own**. What belongs to the
installation stays in the **main database**, the *catalog*: users and their grants, API tokens, tenants, sites, host names,
languages, settings, role permission rules, the host's own log and the Data Protection keys. The default tenant's content is in the main database too, so an
installation without other tenants has one database.

```
main database                                tenant database
  users, grants, tokens                        content, routes, media, registrations
  the host's log                               the tenant's log
  tenants (with their connection strings)      copy of the tenant's sites, host names,
  sites, host names, languages, settings  ──►  languages and settings
  Data Protection keys                         the tenant's own Data Protection keys
  the default tenant's content
```

Create one with a `tenant` block in a seed file ([Area 15](15-content-seeding.md#3-file-format)) or with MCP `create_tenant`,
then give it sites. There is no tool that deletes a tenant; `Disabled` turns it off. The default tenant can't be disabled.

**Provisioning** (`TenantProvisioner`) creates the database when it does not exist, migrates it, gives it its key ring, copies
the tenant's sites and settings, and prepares its sites like a boot does. It runs at every boot, when a tenant is created or
activated, and when its connection string changes. The database user needs `CREATEDB`, unless you create the database first and
make that user its owner.

| State | Meaning |
|---|---|
| `Provisioning` | Created, not finished yet |
| `Active` | Served |
| `Unavailable` | Its database failed: its host names answer **503**, every other tenant is served as usual |
| `Disabled` | Turned off by a system Admin: 503, and nothing retries it. A mark in its own database (`SiteSettingKeys.TenantDisabled`, not a setting anyone can store) tells the isolated hosts |

**The periodic run** (`TenantReconcileService`, every `Tenancy:ReconcileInterval`) copies each active tenant's sites and settings
again, in case a copy failed, and retries the tenants that are `Unavailable` or still `Provisioning`. It also marks a disabled
tenant whose database could not be reached when it was turned off, and logs a warning while it still can't.

**The copy** (`TenantMirror`) is what a host that sees only the tenant's database reads: sites, host names, languages,
settings and the role permission rules that apply to the tenant. Edit the catalog, never the copy. It is
updated with every change of a site or setting and writes only what differs. The one value a tenant's database owns is a
site's default page layout, since the layout itself is in that database.

**A database that goes down while its tenant is served** does not change the tenant's state. Its cached pages are still shown,
other requests to it fail with 500, and it is served again as soon as the database answers.

### Logs

With the Logging module, an entry logged for a tenant (by a request to one of its sites, or by background work for it) is written
to that tenant's own database. Every other entry goes to the main database: those of the default tenant and those of the host
itself, such as startup. The main database also takes a tenant's entries while the tenant is not `Active` or its database fails,
so the errors about that database are kept; a database that failed is tried again after a minute.

`/wadmin/logs` and MCP `list_logs` show, on a tenant's site, the tenant's own database together with what the main one holds of that
tenant and, for a system Admin, of the host itself. So a tenant's log is read on the tenant's own site, not on the default one. An
entry in the tenant's own database has a negative id there.

### `Tenancy` settings

| Key | Default | Meaning |
|---|---|---|
| `Tenancy:Mode` | `Catalog` | `Isolated`: this host reads only the databases in `Tenancy:Tenants` (§11). Rendering-only hosts only |
| `Tenancy:Provision` | `true` | Whether this host migrates, seeds and provisions. Off, it only serves; an isolated host never does |
| `Tenancy:ReconcileInterval` | `00:05:00` | Time between periodic runs; `0` turns them off |
| `Tenancy:MaxPoolSize` | `20` | The most connections one host opens to one tenant's database. A `Maximum Pool Size` in the connection string wins. PostgreSQL allows 100 connections by default, for all hosts and tenants on the server together |
| `Tenancy:Served` | *(all)* | Tenant or site ids this host serves. Other host names answer 404, and polling, health checks, scheduled publishing, retention, pruning and the per-site boot work leave the others out |
| `Tenancy:Tenants` | *(none)* | Isolated mode: `TenantId`, `ConnectionString` and optionally `Sites` of each tenant |

### The key ring must be encrypted

The tenants' connection strings are stored encrypted, but with keys that are in the same database. So, outside Development, an
installation with tenants needs a **certificate** for its key ring (`DataProtection:Certificates`, on every host that uses the
main database). Without it `create_tenant` is refused, and a host that finds tenants does not start. See
[Area 8](08-identity-auth.md#data-protection-key-ring).

### In code

`TenantOverrideScope.Use(tenantId)` makes the content context open that tenant's database, for work that names a tenant but no
site. Inside a site scope the tenant follows from the site. `ICatalogGuard` (DI) is asked before every change of a tenant, site,
grant or setting made over MCP, and can refuse it with a message.

## 11. Isolated Hosts

A rendering-only host with `Tenancy:Mode=Isolated` is given the databases of the tenants it serves and nothing else: not the
main database, its connection string or its certificate. So a customer's public site can run on its own servers, and whoever
takes over that host reaches only that customer's data.

```json
"Tenancy": {
  "Mode": "Isolated",
  "Tenants": [ { "TenantId": "7e4a0000-0000-4000-8000-000000000002", "ConnectionString": "Host=…;Database=customer;Username=customer;…" } ]
}
```

- It needs no `ConnectionStrings:DefaultConnection`.
- It never migrates or seeds. Until a host with the main database has provisioned the tenant, `/healthz/ready` answers 503.
- It has no accounts: the Accounts, external sign-in and Mcp modules are left out, with their services, pages and endpoints
  (`IWebWayCmsModule.NeedsCatalog`). `/Identity` is 404, like the admin, and so is a page that a visitor may not view. A view of the
  host's own that injects an Identity service, or uses the Accounts package's `_LoginNavPartial`, must do without them there
  (`<partial name="_LoginNavPartial" optional="true" />`).
- Its database log (Logging module) is written to the tenants' databases; entries of no tenant go to its first one's. Read them on
  the tenant's site on the admin host.
- Its first tenant is its default one: a host name none of its sites declares shows that tenant's default site, unless
  `Sites:UnknownHost=NotFound`.
- Publishes, host names and settings arrive within one poll ([Area 18](18-caching.md)), through the tenant's database.
- A tenant that is disabled answers 503 here too, within one poll; once it is active again it is served within a minute.
- Each tenant's cookies, form tokens and secret settings use the key ring in that tenant's own database
  (`IsolatedDataProtectionProvider`), so a cookie or token of one tenant's site is refused by another's. These rings are not
  encrypted by `DataProtection:Certificates`: each protects only what is in the same database. With
  `DataProtection:PersistToDatabase=false` the host's own key storage is used for all of them.

Give the tenant's database a user of its own that can't connect to the main database. The TestHost's `isolated` service is a
worked example.

## 12. Not Supported

- Admin screens for tenants and sites, and an operation that moves a node and its containment subtree between sites.
- Deleting a tenant, or moving a site to another one.
- Accounts on an isolated host.
- Sites with different default languages.
- Content shared between sites. Registrations exist once per site, and uploaded media files are shared as bytes within a
  tenant.
