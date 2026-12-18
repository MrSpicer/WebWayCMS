# Area 19: Sites

**Namespaces:**
- `WebWayCMS.Data.Models` — `SiteDTO`, `SiteHostnameDTO`; `ContentNode.SiteId`, `CMSRouteDTO.SiteId`
- `WebWayCMS.Data.Services.Sites` — `ISiteContext` / `DefaultSiteContext`, `ISiteRegistry` / `SiteRegistry`,
  `ISiteService` / `SiteService`, `SiteDefinition`, `SiteInfo`, `SiteHostnames`
- `WebWayCMS.Data.DbContexts` — `CmsQueryFilters` (the `Site` filter), `CmsDbContext.CurrentSiteId` /
  `SiteFilterEnabled` / `SiteIdForNewRow`
- `WebWayCMS.Services.ContentSeeding` — `ContentSeedSite`, `ContentSeedSiteReader`
- `WebWayCMS.Startup` — `CmsSiteRegistration` (DI, both modes), `CmsSiteSeeder` (the boot step)
- `WebWayCMS.Mcp` — `SiteToolset` (`list_sites`)

**Depends on:** Data (entities, `CmsDbContext`), Core (content seed sources)
**Consumed by:** every content and route read and write, in both deployment modes

---

## 1. Overview

Every content node and every CMS route row belongs to a **site**. The schema and the read/write paths
are site-aware: they hold the site id, stamp it on new rows and scope reads to it. An installation runs
**one site, the default site**. Nothing resolves a site from the request's host name yet, there is no
admin screen for sites, and nothing moves content between sites. Those are future features built on
these pieces.

| Piece | What it does today |
|---|---|
| `Sites` table (`SiteDTO`) | `Id`, `Name`, `IsDefault` (at most one; filtered unique index `UX_Sites_Default`), `CreatedUtc`, `DefaultPageLayoutNodeId` (nullable FK → `ContentNodes`, Restrict: the page layout of pages that pick none; set only by the seed). Not versioned and not a content node, since nodes point at sites. |
| `SiteHostnames` table (`SiteHostnameDTO`) | `SiteId`, `Hostname` (lowercase, **unique across all sites**), `IsPrimary`. Stored only; nothing reads it for routing yet. |
| `SiteCultures` table (`SiteCultureDTO`) | `SiteId`, `Culture` (lowercase BCP 47, unique per site), `IsDefault` (one per site), `IsPublic` (default on; migration `AddIsPublicToSiteCultures`), `Order`. The site's enabled languages. The default culture maps to the `""` variant and its URLs are bare; every other enabled public culture is a URL prefix (`/fr-ca/about`). A culture declared `"public": false` is **admin-only**: usable in the admin and `/_preview?culture=`, but its prefix is never stripped (so a prefixed request is a 404), it gets no `hreflang` links and it never serves as a fallback for another public culture. The default culture is always public. Site configuration, not content. |
| `ContentNodes.SiteId`, `CMSRoutes.SiteId` | Required, FK → `Sites` (Restrict). |
| `ISiteContext` | The current scope's site. `DefaultSiteContext` (registered with `TryAdd`) always answers the default site. |
| `Site` query filter | Scopes every read of nodes, versions, content rows and routes to the current site. |
| Boot step `EnsureDefaultSite` | Creates the default site if none exists (both modes). |

## 2. The Default Site

`CmsSiteSeeder.EnsureDefaultSite` runs in **both** modes, right after the migrations and before
anything writes a node or a route (the registration syncs, code routes and content seed). It calls
`ISiteService.EnsureDefaultSiteAsync` with the `site` blocks the content seed declares
(`ContentSeedSiteReader`):

- **No default site yet:** the first declared site (in seed-source name order) becomes it, under its
  declared id. With none declared, one is generated (`"Default site"`). A second, different declared id
  is logged as a warning and ignored, because only one site is supported.
- **A default site exists and the declaration names it:** its name and host names are synced from the
  declaration, so a seed change takes effect on the next boot.
- **A default site exists under a different id:** it is kept, with a warning. A site's id never changes.
- **Two hosts boot a fresh database at once:** the default-site index lets only one insert succeed. The
  loser clears its change tracker and reads the winner's site.

The step then primes `ISiteRegistry` with the id and the site's enabled cultures. `SiteRegistry` is a
singleton that memoizes the default site's id and cultures; it memoizes an **empty** culture list too, so a
default-only site never queries `SiteCultures` per request (the boot step primes the real list). Until it is
primed it loads them on first use, in its own scope, with a synchronous query (the id is read while EF
evaluates the filter's parameters). Sites change only at boot today, so nothing invalidates the memo.
`ISiteContext` answers the same cultures (`DefaultSiteContext.Cultures`).

A declaration's `cultures` list is synced on every boot (a declaration without one leaves the existing
cultures alone): tags are trimmed and lowercased and invalid ones skipped; the culture marked `default`
(else the first) maps to the `""` variant, and the rest become URL prefixes. Each declared culture's
`public` flag (absent = true) is applied as declared, and the default culture is always public; a culture
that is no longer declared keeps its flag. Changing the site's existing default
culture is refused with a warning (the old default keeps the `""` variant; the requested tag is enabled as a prefix),
because the `""` variant is the default culture and moving it would strand existing content and rows. Enabling a new
culture whose tag is already the first segment of a route is refused with a warning, so it can never shadow a live URL.

The seed's `site` block is read in both modes so that whichever host boots first creates the same site.
The seed **sources** (`IContentSeedSourceProvider`s, `ContentSeedOptions`) are therefore registered in
both modes; the content **seeder** stays admin-only. With seeding off (`ContentSeed:Enabled=false` or
`WEBWAYCMS_SKIP_CONTENTSEED=true`) no block is read and a site is generated. `WEBWAYCMS_SKIP_DEFAULTSITE=true`
skips the step (for test hosts without a database; a real host with a site-less database cannot write
content).

**Upgrading a database** that predates sites: the `AddSites` migration inserts a default site under a
generated id, but only when `ContentNodes` or `CMSRoutes` already has rows. It places every existing
node and route in that site before making the columns required. A seed `site` block naming another id is
then ignored with the warning above.

## 3. The `Site` Query Filter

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
unit tests that build a context directly). When the context has one but no site exists yet (early boot),
the filter matches nothing.

Rows that hang off a node or version by id (relations, page-history snapshots, seed records) carry no
filter of their own. They are always reached through an id that is already in the current site. EF's
"required navigation with a filtered principal" warning is ignored for that reason
(`CmsDatabaseRegistration`).

Code that must see past the current site opts out by name: `IgnoreQueryFilters([CmsQueryFilters.Site])`.
That applies to global uniqueness checks:

- `ContentStore.CreateWithNodeIdAsync`: node ids are one key space.
- `CMSRouteService.UpsertAsync`: the pattern collision check and the route-item ownership check. The
  pattern index is still global, so two sites cannot yet share `/`.
- `MediaLibrary`: the "blob still used by an image" checks, because the media library is shared.

## 4. Writes

`CmsDbContext.SiteIdForNewRow(preferred)` is the one rule for a new row's site: the `preferred` site when
one is given, else the current site. It throws when a site context exists but no site does, and returns
`Guid.Empty` when there is no site context (unit tests).

- **Content nodes:** `ContentStore` stamps the site when it creates a node (the entity's own non-empty
  `Node.SiteId`, else the current site). **A save never changes a node's `SiteId` or `IsArchived`**:
  `ApplyNodeFields` carries only `IsHidden`, because view models do not carry the other two, so copying
  them would reset them. Moving a node to another site will be its own operation.
- **Route rows:** `CMSRouteService.UpsertAsync` gives a new row its owning node's site (looked up past the
  filter), else the current site. Every route write goes through it.

## 5. Caching

The data read cache keys end with the site (`{typeKey}:{suffix}:{culture}:{segment}:{site}`,
`zonesvc:{suffix}:{culture}:{segment}:{site}`), so per-host site resolution will not serve one site's
reads to another. The four in-memory registries (routes, widgets, page types, form components) load in a
background scope, which resolves the default site.

## 6. Surfaces

- **MCP** `list_sites` (read-only): every site with `isDefault`, `isCurrent`, its host names and its enabled
  cultures (`{ culture, isDefault, isPublic }`).
- **Dashboard:** the Site section's heading names the current site (`DashboardSiteSummary.SiteName`).

## 7. Declaring the Site in a Seed File

```json
{
  "site": {
    "id": "517e0000-0000-4000-8000-000000000001",
    "name": "Example",
    "hostnames": ["www.example.com", "example.com"],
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

`id` is required (a block without one is ignored with a warning). `name` is optional (blank keeps the
existing name, or `"Default site"` for a new site). `hostnames` are trimmed and lowercased, and the first
is primary. An invalid host name (a scheme, path or whitespace) or one another site holds is skipped with
a warning. `cultures` is optional (absent keeps the existing enabled cultures); `culture` tags are
normalized lowercase, `default` marks the one culture whose variant is `""` (an existing default cannot be changed —
a warning keeps the old one), `public` (absent = true) marks an admin-only language (the default culture is always
public), and a culture that is already a route's first segment is skipped with a warning. `defaultPageLayout` is applied by the content seeder after its items (it resolves `@seed:` through the
ledger) and synced on every boot, so the seed owns it; `ISiteService.SetDefaultPageLayoutAsync` writes it, and a change
counts as a public change (cache bump). A page layout that is a site's default can't be deleted. The block is not part
of any item's hash, so adding it re-applies nothing.

## 8. What Full Multi-site Still Needs

- An `ISiteContext` that resolves the site from the request host (`SiteHostnames`), plus per-site
  `PublicUrl` base URLs.
- Per-site route pattern uniqueness (today's index on `CMSRoutes.Pattern` is global) and per-site
  in-memory route/registry caches.
- Admin UI and MCP tools to create, edit and delete sites, plus an operation to move a node and its
  containment subtree between sites.
- Deciding which content is shared across sites (registrations, media) rather than per site.
