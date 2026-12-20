# Area 19: Sites

**Namespaces:**
- `WebWayCMS.Data.Models` — `SiteDTO`, `SiteHostnameDTO`, `SiteHostnameKind`; `ContentNode.SiteId`, `CMSRouteDTO.SiteId`,
  `ContentSeedRecordDTO.SiteId`
- `WebWayCMS.Data.Services.Sites` — `ISiteContext` / `HostSiteContext`, `ISiteScope` / `SiteScope`, `ISiteResolver` /
  `SiteResolver`, `SiteResolution`, `SiteOptions`, `UnknownHostMode`, `ISiteRegistry` / `SiteRegistry`, `ISiteService` /
  `SiteService`, `SiteDefinition`, `SiteDeclarations`, `SiteInfo`, `SiteHostnameInfo`, `SiteHostnames`
- `WebWayCMS.Data.DbContexts` — `CmsQueryFilters` (the `Site` filter), `CmsDbContext.CurrentSiteId` /
  `SiteFilterEnabled` / `SiteIdForNewRow`
- `WebWayCMS.Services.ContentSeeding` — `ContentSeedSite`, `ContentSeedHostname`, `ContentSeedSiteReader`, `SeedTargets`
- `WebWayCMS` — `SiteHostMiddleware`, `AdminPathOptions`, `CmsBootStepScope`
- `WebWayCMS.Startup` — `CmsSiteRegistration` (DI, both modes), `CmsSiteSeeder` (the boot step), `CmsSiteBoot`
- `WebWayCMS.Mcp` — `SiteToolset` (`list_sites`)

**Depends on:** Data (entities, `CmsDbContext`), Core (content seed sources)
**Consumed by:** every content and route read and write, in both deployment modes

---

## 1. Overview

Every content node and every CMS route row belongs to a **site**. One installation, with one database, runs one or more
sites. A request belongs to the site of its **host name**; all it reads and writes is that site's. One site is the
**default site**, which a single-site installation never has to think about. Sites are declared in content seed files;
a system Admin can also manage them over MCP ([Area 12](12-mcp-server.md)). There is no admin screen for them, and nothing
moves content between sites. User accounts, API tokens and media files are shared by all sites, but a user's roles are granted
per site ([Area 8](08-identity-auth.md#1-role-model)).

| Piece | What it does |
|---|---|
| `Sites` table (`SiteDTO`) | `Id`, `Name`, `IsDefault` (at most one; filtered unique index `UX_Sites_Default`), `CreatedUtc`, `DefaultPageLayoutNodeId` (nullable FK → `ContentNodes`, Restrict: the page layout of pages that pick none; set only by the seed). Not versioned and not a content node, since nodes point at sites. |
| `SiteHostnames` table (`SiteHostnameDTO`) | `SiteId`, `Hostname` (lowercase, **unique across all sites**), `IsPrimary`, `Kind` (`Both`, `Public` or `Admin`, §3). |
| `SiteCultures` table (`SiteCultureDTO`) | `SiteId`, `Culture` (lowercase BCP 47, unique per site), `IsDefault` (one per site), `IsPublic` (default on), `Order`. The site's enabled languages. The default culture maps to the `""` variant and its URLs are bare; every other enabled public culture is a URL prefix (`/fr-ca/about`). A culture declared `"public": false` is **admin-only**: usable in the admin and `/_preview?culture=`, but its prefix is never stripped (so a prefixed request is a 404), it gets no `hreflang` links and it never serves as a fallback for another public culture. The default culture is always public. Site configuration, not content. |
| `ContentNodes.SiteId`, `CMSRoutes.SiteId` | Required, FK → `Sites` (Restrict). |
| `ISiteContext` | The current site and its cultures (§3). |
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
culture whose tag is already the first segment of a route of that site is refused with a warning, so it can never shadow a
live URL.

A site that is no longer declared stays, with its content and host names.

The `site` blocks are read in both modes so that whichever host boots first creates the same sites.
With seeding off (`ContentSeed:Enabled=false` or `WEBWAYCMS_SKIP_CONTENTSEED=true`) no block is read and a default site is
generated. `WEBWAYCMS_SKIP_DEFAULTSITE=true` skips the step: for a host without a database, or one that only renders a
database another host maintains.

`SiteRegistry` is a singleton that keeps every site, host name and culture in one snapshot, so a request never queries
them. It loads on first use, with a synchronous query (the site is read while EF evaluates the filter's parameters), and
again after a public change on any host (with the other registries, see [Area 18](18-caching.md)) or after 60 seconds. A
failed reload keeps the last good snapshot.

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

Account links in emails and MCP metadata use `PublicUrl:BaseUrl`, which a site can set for itself (`set_site_setting`).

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
| `ContentNode` | `SiteId == current` |
| `ContentVersion` | `Node.SiteId == current` |
| every `IVersionedContent` root entity (CMS and host types) | `Version.Node.SiteId == current` |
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
- `MediaLibrary`: the "blob still used by an image" checks, because the media library is shared.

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

A public change in one site still empties every site's caches: there is one generation stamp.

## 8. Surfaces

- **MCP** `list_sites` (read-only): every site with `isDefault`, `isCurrent`, its host names and its enabled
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

## 10. Not Supported

- Admin screens to create, edit and delete sites, and an operation that moves a node and its containment subtree between
  sites.
- A default page layout for a site of a tenant that has its own database, and the other limits of such tenants in
  [known issues](../known-issues.md).
- Sites with different default languages.
- Content shared between sites. Registrations exist once per site, and uploaded media files are shared as bytes while the
  image items that use them belong to a site.
