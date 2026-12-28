# Area 3: CMS Routing Subsystem

**Namespaces:**
- `WebWayCMS.Routing` — `CMSRouteTransformer`, `ICmsUrlMatcher` / `CmsUrlMatcher`, `NotReservedConstraint`
- `WebWayCMS.Pages` — `PageControllerRegistry`, `IPageControllerRegistry`, `PageControllerInfo`
- `WebWayCMS.Data.Services` — `ICMSRouteService`, `CMSRouteService`, `CMSRouteMatchResult`
- `WebWayCMS.Interfaces` — `IRouteRegistrationService`, `IRoutableContent`, `IRoutableViewComponent`
- `WebWayCMS.Controllers` — `PageControllerBase<TConfig>`, `GenericPageController`, `GenericAdminPageController`
- `WebWayCMS.Attributes` — `[PageController]`, `[CmsRoute]`

**Depends on:** Data Tier (`ICMSRouteService`, `IContentStore<PageDTO>`), Form Generation Metadata (`FormPropertyBuilder`), ASP.NET Core Routing
**Consumed by:** All page controllers (Web project + CMS built-ins), Content Zone `ViewComponent` (`CMS:PageData` from `HttpContext`), Admin page-edit UI (page-type dropdown populated from the registry)

> **Versioning (Node/Version model):** a page's URLs are versioned `routes` content items owned by
> the page. **Publish** publishes them and projects the live ones into the plain `CMSRoutes` table, so a
> draft slug or route change does not touch the live table until published. Projected rows are read-only
> in `/wadmin/cmsroutes`; edit them from the page.
> The route transformer resolves pages through `IContentStore<PageDTO>.GetAsync(nodeId)` (read-context
> aware — a rendering-only host serves published rows only). See
> [01-data-tier](01-data-tier.md) for the model.

---

## 1. System Overview

Routing is **database-backed**. Every CMS URL is a row in the `CMSRoutes` table holding a route
pattern plus JSON blobs for defaults, constraints, and data tokens. A single
`DynamicRouteValueTransformer` matches the request path against those rows.

All public URL traffic is caught by a catch-all route registered by the CMS inside
`UseWebWayCmsAdmin()` / `UseWebWayCmsRendering()` (their `MapCmsEndpoints` step — see
[07-cms-bootstrap](07-cms-bootstrap.md)):

```csharp
app.MapDynamicControllerRoute<CMSRouteTransformer>("{**slug}");
```

There are three ways a row gets into `CMSRoutes`:

| Source | `OwningContentType` | Written by |
|---|---|---|
| A page, from its Slug | `"Page"` | `PageModel` → `IRouteRegistrationService.RegisterContentRoutesAsync` on publish |
| A routable widget placed in a zone | e.g. `"ArticleWidget"` | `IRouteRegistrationService.TryRegisterWidgetRoutesAsync`, from the page publish cascade |
| A `[CmsRoute]`-decorated controller | `"CodeBased"` | `CmsRouteSeeder.EnsureCodeBasedRoutesSeeded` at startup |

Rows are also editable directly through the admin UI at `/wadmin/cmsroutes` (the `cmsroutes`
content type).

---

## 2. `CMSRouteTransformer.TransformAsync` — Resolution

`TransformAsync` first checks for the **preview path**, then falls back to route-table matching:

1. **Normalize** — an empty/unset path is treated as root `/`; lowercase the path; strip a
   trailing `/` (preserving root `/`)
2. **Preview** — if the path is `/_preview/{nodeId:guid}`, resolve the draft directly (see below);
   if it is `/_preview/{pageNodeId:guid}/history/{entryId:guid}`, resolve a page-history entry (see
   below); a malformed id or any other shape falls through to normal matching
3. **Match** — `ICMSRouteService.MatchRouteAsync(path)` walks the active routes and returns the
   first pattern that matches, along with the route values it extracted. No match ⇒ `return null!`
4. **Read `DefaultsJson`** — a `Dictionary<string, string>`; a `"controller"` key is required, and
   `"action"` defaults to `"Index"`. Missing `"controller"` ⇒ `return null!`
5. **Code-based short-circuit** — if `OwningContentType == "CodeBased"` (case-insensitive), skip
   straight to step 8. Code-based routes are not validated against the page-type registry and get
   no page data or page config
6. **Registry validation** — otherwise resolve `IPageControllerRegistry.GetByNameAsync(controllerName)`;
   if the controller is not a registered page type, `return null!`
7. **Load page data and config** —
   - if `OwningContentType == "Page"` and `OwningContentNodeId` is set, load that page's current
     (read-context aware) version into `HttpContext.Items["CMS:PageData"]`
   - otherwise, if `DataTokensJson` carries a `ParentPageNodeId`, load *that* page instead (this
     is how widget-owned routes still render inside their host page)
   - either way, a named page that reads as **null** (unpublished, or hidden by containment visibility —
     e.g. a published child of an unpublished parent) ⇒ `return null!` (404), never the bare controller
   - if the controller declares a `ConfigurationType`, deserialize the loaded page's
     `ConfigurationJson` column into it and store it as `"CMS:PageConfig"`, falling back to
     `Activator.CreateInstance(ConfigurationType)` on a parse failure or when no page data is loaded
8. **Dispatch** — store the matched route as `"CMS:RouteData"` and return
   `{ controller, action }` merged with every extracted route value

Steps 1 and 3–7 are `CmsUrlMatcher` (`ICmsUrlMatcher`): `Read(path)` normalizes the path and takes the language off it, and
`MatchAsync(path)` returns the route, its values, the page, its page type and its settings, without touching the request. The transformer
puts them into `HttpContext.Items`; the delivery API ([Area 28](28-content-api.md)) uses the same matcher to answer "which page is at
this URL".

When `TransformAsync` returns `null!`, routing falls through to the conventional
`{controller}/{action}/{id?}` route, which normally results in a 404.

### Preview path (`/_preview/{nodeId}`)

Preview never touches `CMSRoutes` — it exists precisely so a **never-published** page can render
its draft (a route row only exists after Publish). When the path matches `/_preview/{nodeId:guid}`:

1. **Admin mode only** — `CmsDeploymentOptions.IsAdminMode` must be true (set by `AddWebWayCmsAdmin`; the
   options are a required constructor dependency, so a host that never registered them fails closed);
   a rendering-only host has no admin pipeline around the mixed draft/published render, so the path
   resolves to 404 there
2. **Authorize** — `httpContext.User` must be allowed `content.view` on the node's draft
   (`IItemPermissions`, [Area 24](24-permissions.md)), otherwise `return null!` (404, no information leak); a host
   without the permission rules previews nothing
3. **Load the draft** — `IContentStore<PageDTO>.GetCurrentDraftAsync(nodeId)` (draft, not
   read-context aware)
4. **Resolve the controller** — `IPageControllerRegistry.GetByNameAsync(page.ControllerName)`, then
   populate `CMS:PageData` / `CMS:PageConfig` exactly as the normal path does, plus a synthetic
   `CMS:RouteData` (`Pattern = "/_preview/{nodeId}"`)
5. **Mark the request as a draft read** — `PreviewConstants.MarkDraftRequest(httpContext)` sets
   `HttpContext.Items[PreviewConstants.DraftRequestItemKey] = true` (and `Cache-Control: no-store`), so `PreviewAwareReadContext` serves drafts for the content zones and widgets rendered *inside* the
   previewed page. Set only once steps 2–4 succeed
6. **Dispatch** — return `{ controller = page.ControllerName, action = "Index" }`

When the node is not a page but a **page layout** (`IContentStore<PageLayoutDTO>.GetCurrentDraftAsync`), the request is
marked a draft read the same way and dispatched to `PageLayoutPreviewController` (`PreviewConstants.LayoutPreviewController`,
the layout in `Items[PreviewConstants.LayoutPreviewItemKey]`, `OwningContentType = "PageLayout"`), which renders a
placeholder body in the layout's file so its layout zones show their drafts. A history entry whose root is a layout
previews the same way, with the snapshot mark.

`AdminContentController.Preview` gates on `SupportsPreview` and redirects to `/_preview/{nodeId}`; it
sets no cookie. Draft reads are scoped to that one request: there is no site-wide preview mode, and a
link clicked inside a preview leads to the published site. Any response whose request carries the draft
mark is sent `Cache-Control: no-store` (`MarkDraftRequest` sets both, so the transformer, the page zone
editor and the single-zone editor can never mark one without the other) — the only
gate on draft content is the per-request permission check, so a cached draft response could otherwise be
replayed later without it. `/_preview` responses are the only ones that may be framed (same origin
only) — the admin page zone editor shows the draft preview in an iframe tab.

### Page-history preview (`/_preview/{pageNodeId}/history/{entryId}`)

Renders a page as one page-history entry (`PageSetSnapshot`) captured it, for the admin page-history
screens' Preview frame. Same shape as the draft preview, with three differences:

1. **Restore permission only** (admin mode, signed in, allowed `content.restore` on the page — what the history
   screens need); the entry must exist and belong to `pageNodeId`, else 404. A host
   with no `IPageSetSnapshotSource` answers 404 for every entry
2. **The page is the captured version** — `IContentStore<PageDTO>.GetVersionAsync(entry.PageVersionId)`
3. **Snapshot read, not draft read** — `PreviewConstants.MarkSnapshotRequest(httpContext,
   IPageSetSnapshotSource.GetReadSnapshotAsync(entryId))` stores the `ContentReadSnapshot` under
   `PreviewConstants.SnapshotRequestItemKey` (and sends `no-store`). `PreviewAwareReadContext` then reads
   `ContentReadMode.Snapshot` for an Admin: the page and its zone items show the captured versions (an
   item added since is hidden), while everything else — articles, content blocks, images, navigation,
   other pages — reads as currently published. A rendering-only host's `PublishedContentReadContext` can
   never enter snapshot mode.
4. **The entry's own variant** — the transformer marks the entry's culture (`CmsRequestCulture`) and pins
   its culture/segment (`ContentVariantScope.PinRequest`), ignoring any `?culture=`, so a segment entry's
   captured items match the read (the snapshot read context starts its chain with the pinned variant) and an
   entry opened after switching language still renders in its own.

> **Routing precedence.** Attribute-routed controllers are mapped via `app.MapControllers()`
> **before** the dynamic route, so real controller routes such as `AdminContentController`'s
> `wadmin/{contentType}` out-rank the catch-all. Without this, `/wadmin/pages` would be captured by
> the CMS route table rather than handled by its controller.

---

## 3. `ICMSRouteService` — Matching Semantics

Routes are **plain, unversioned rows** — there is no "latest version" selection. `GetActiveRoutesAsync`
returns every row ordered by `Order` ascending then `Pattern.Length` ascending. `MatchRouteAsync` then
matches the whole request culture chain in **one pass**: a literal pattern (no `{`) beats a parameterized
one in any culture, then the requested culture and its fallbacks in rank order, then `Order`, then
`Pattern.Length` — and it returns the **first** pattern that matches. A row whose culture is outside the
request's chain is never considered. (Before culture variants, `Order` alone was the primary tie-breaker.)

`MatchRouteAsync` delegates loading the active route list to `ICMSRouteRegistry`, a **singleton**
that caches the result for **60 seconds**, so a match does not query the database on every request.
Every mutation (`UpsertAsync`, `DeleteAsync`,
`DeleteByOwningContentAsync`) calls `ICMSRouteRegistry.Invalidate()` to drop the cache, so
admin edits take effect within at most one minute. **Invalidation is per-process** — in a
multi-instance deployment, another instance will not see a route change until its TTL expires.

**Reserved routes.** A row with `IsReserved = true` is skipped during matching and can therefore
never resolve. It still occupies its pattern for the uniqueness check in
`IsPatternAvailableAsync`, so reserving a pattern is how you stop an editor from creating a page
that would shadow a real controller route. Requests to a reserved pattern fall through to standard
ASP.NET routing.

**Cultures.** Every row also carries a `Culture` (default `""`, the site's default culture). The unique
index is `(SiteId, Culture, Pattern)`, so one page can have a different URL per language and every site its own `/`. A site's enabled cultures
are its `SiteCultures` rows (see [19-sites](19-sites.md)). The transformer strips an enabled **non-default public**
culture's first segment (`/fr-ca/about` → `/about`), records it in `HttpContext.Items` (`CmsRequestCulture.ItemKey`)
and matches the request's chain (fr-ca → fr → default): an untranslated page falls back to the default
culture's row and content, so a missing translation never causes a 404. The chain is matched in one pass,
so a literal route in a fallback culture beats a parameterized route in the requested culture (a default
`/about/team` child page wins over a `fr-ca` `/about/{slug}` widget); culture rank then breaks ties. A
reserved path behind the prefix
(`/fr-ca/wadmin`, `/_preview`, `/Identity`, `/api`, the MCP path) is a 404, never stripped. The reserved-path
check is one shared helper (`CmsReservedPaths`, Data), so `ICmsLinkBuilder` never prefixes those paths either.
An admin-only culture (declared `"public": false`) has no visitor URLs: its prefix is never stripped — so
`/es/…` is a 404 — and it never serves as a fallback for another public culture. `UpsertAsync` refuses a
pattern whose first segment is an enabled culture. `/_preview/{nodeId}?culture=fr&segment=…` reads and
pins that variant's draft for the request. Route rows are keyed by culture only: a segment variant shares its
culture's rows and never projects, unpublishes or deletes them. Public links go through `ICmsLinkBuilder`, which prefixes the
current culture and prefers that culture's route row.

**Slugs per culture.** Publishing a translated page projects a row in its culture for each **Derived** route
from the translated slug, even when the route item itself is not translated (the default route item gives the mode,
order and navigation name; nothing is published on it); re-projecting live descendants does the same. A translated
page's publish also registers the widget routes of its live widgets found through the fallback chain (so an untranslated
Article widget gets the translated page's URL). An untranslated
**Explicit** route gets no row in that culture, so the default row serves it. Slugs are unique per culture: among a
page's siblings (articles: across all articles), an item answers in culture C to its C slug, else to its default slug.
A save in C is checked against C; a default-language save is checked in the default culture and in every culture the
item has no translation in (there its default slug is its URL). Pattern availability also looks across cultures whose
fallback chains overlap (the culture itself, its enabled parents and the default), so an explicit row in one culture —
e.g. a translation's literal pattern equal to an untranslated page's default pattern — cannot shadow another page's
fallback URL in that culture. The same owner/route item across its own cultures is allowed.

**hreflang.** `PageHeadBuilder` emits an alternate for **every enabled public culture** — that culture's row, else the
default row behind its prefix (an untranslated page renders its fallback content under the visitor's language,
which tells them the page is not translated) — plus `x-default` (the default row). On a widget route under the page
(an article), the routable widget reports its route values per variant culture through
`WidgetRouteAlternates.Set(HttpContext, …)` while it renders (the page body renders before the layout's head); each
culture's widget row, else the default one, is filled with the first values its fallback chain reported
(`WidgetRouteAlternates.Fill`). The Article widget reports each culture's published slug. A widget that renders after
the head (a page layout zone) is resolved before it renders through
`IRoutableViewComponent.ResolveRouteAlternatesAsync` (Article looks up the article's published slugs from the matched
slug), with the matched route values for the current culture as the fallback; a widget route whose widget still
reports nothing gets no alternates.

A **default-culture rename** also rebuilds the fallback rows: a translated descendant whose parent has no row in
its culture derives its prefix from the (renamed) default parent, so its row is re-projected in that culture, and
the widget routes of every affected page are re-derived in that culture (only widgets that already had a row are
touched — a default publish never creates a translation). `/wadmin/cmsroutes` shows each row's `Culture`, and the
manual route form keeps an edited row in its own culture instead of moving it to the default one.

**Pattern syntax.** Matching is hand-rolled in `CMSRouteService.TryMatchPattern` — it is *not*
ASP.NET Core's route parser, and it supports a deliberately small subset:

| Form | Notes |
|---|---|
| `/literal/path` | Exact match, case-insensitive per segment |
| `{param}` | Captures one segment |
| `{param?}` | Optional trailing segment |
| `{param:int}` / `{param:long}` / `{param:guid}` / `{param:bool}` | Type constraints |
| `{param:regex(^[a-z]+$)}` | Regex constraint; an invalid regex fails closed |
| `{**catchall}` | Greedy — captures all remaining segments and returns immediately |
| `page-{slug}` / `{slug}-page` | A literal and **one** parameter in a single segment |

Any constraint name the matcher does not recognise is treated as satisfied. A segment mixing a
literal with more than one parameter is not supported and degrades to a plain string comparison.

**Reserved parameter names.** `UpsertAsync` rejects a pattern whose parameter is named `action`, `area`,
`controller`, `handler` or `page` (case-insensitive; `FindReservedParameter`). These are ASP.NET Core's
reserved routing names: `CMSRouteTransformer` copies every matched value into the route values it
returns, and a non-empty `page` (for example) makes endpoint selection look for a Razor Page, so the
request 404s before the page controller runs. Use another name (`{pageNumber:int}`). Every route write
goes through `UpsertAsync` (widget routes, code-based `[CmsRoute]` seeding, the admin route form), so a
widget's rejected route surfaces as a publish error and a code route as a startup warning. That includes
the rollback in `PageModel.PublishPageAsync` for a page with no route items: when a republish's new route fails to register, the previous
routes are re-upserted, and one that is rejected is appended to the publish error ("The previous route
could not be restored: …") rather than dropped silently.

**Other members:** `GetActiveRoutesAsync`, `GetByOwningContentAsync`, `GetByIdAsync`,
`IsPatternAvailableAsync(pattern, excludeNodeId, excludeRouteId, ct, excludeRouteNodeId)` (the write variant's culture
and overlapping fallback cultures; exclusions for edit-in-place),
`UpsertAsync`, `DeleteAsync`, `DeleteByOwningContentAsync` (every culture: a hard delete of the owner) and
`DeleteByOwningContentInCultureAsync` / `DeleteByOwningContentsInCultureAsync` (one culture, including the
default's `""`). A publish/unpublish (and every widget-route rebuild) deletes **only the write culture's**
rows, so a default-culture rebuild never takes a translation's URL with it; only a hard delete removes
every culture's rows.

**`UpsertAsync` keys the replace on `(OwningContentNodeId, Pattern)`, never "owner OR pattern":**

```csharp
Task<(bool Success, string? ErrorMessage, CMSRouteDTO? Route)> UpsertAsync(CMSRouteDTO route, CancellationToken ct = default);
```

1. **Collision check** — if another row already holds this pattern **in the same culture or an overlapping
   fallback culture** under a *different* owner, it returns `(false, "This route pattern is already in use by another content item.",
   null)` rather than stealing it. This is what makes two pages publishing the same slug fail loudly instead
   of the second publish silently overwriting the first's URL.
2. **Replace in place** — it deletes the row with `r.Id == route.Id` (when `route.Id` is set, which
   covers a pattern *rename*) plus any row with the same `(OwningContentNodeId, Culture, Pattern)`, then
   inserts the new row. A multi-route widget therefore replaces only its own `(owner, culture, pattern)`
   pairs, so sibling routes and other languages survive; and an admin edit that renames a pattern removes
   its own old row instead of colliding on the live primary key.
3. **Atomic backstop** — `(Culture, Pattern)` is the only unique index on `CMSRoutes`, so a concurrent
   insert that loses the race to the same pattern surfaces as a `DbUpdateException` on the final
   `SaveChangesAsync`; it is caught and mapped to the same collision result as the pre-check.
4. **Owner-less rows** are treated as their own owner (`OwningContentNodeId == null`), used by
   code-based and reserved routes.
5. **One owner per route item** — a projected row (`RouteNodeId` set) whose route item already has a
   row under a *different* owner fails with `"This route belongs to another content item."`, leaving
   that row alone. The page save refuses the same thing earlier: a `RouteIds` entry that another page's
   current draft owns fails with a field error on `RouteIds`. (The Routes picker still lists every
   route: its list endpoint has no page context.)
6. **Ambient transaction** — the replace joins a transaction the caller already opened (a page
   publish projects all its rows in one), else opens its own. In a caller's transaction a lost insert
   race has aborted that transaction (Postgres), so the caller must roll back, which the page publish does.

An explicit route's save (`RouteModel`) checks its pattern with its **own** projected row excluded
(`IsPatternAvailableAsync(pattern, excludeRouteId: <its row>)`), so editing only the navigation name or
order of a published explicit route is not a collision with itself.

`IsPatternAvailableAsync` excludes rows owned by `excludeNodeId` — using explicit null handling
(`OwningContentNodeId == null || OwningContentNodeId != excludeNodeId`), so a NULL-owner row is
still treated as a conflict rather than silently dropped by SQL three-valued logic.

`NormalizePattern` (applied to both stored patterns and incoming paths): blank ⇒ `/`; trim and
lowercase; ensure a leading `/`; strip a trailing `/` unless the pattern is exactly `/`.

---

## 4. `HttpContext.Items` Contract

The transformer populates these keys for the dispatched controller:

| Key | Type | Description |
|-----|------|-------------|
| `"CMS:PageData"` | `PageDTO` | The owning page record. Absent for code-based routes |
| `"CMS:PageConfig"` | `object` (typed to `TConfig`) | Deserialized from the page record's `ConfigurationJson` column; falls back to `Activator.CreateInstance(ConfigurationType)` on parse failure or when no page data is loaded |
| `"CMS:RouteData"` | `CMSRouteDTO` | The matched route row |
| `"CMS:RefusedPage"` | `bool` | Set (with no match) when the route's page exists but the visitor may not view it; `PublicContentReadMiddleware` then asks an anonymous visitor to sign in ([Area 24](24-permissions.md#9-the-public-site)) |

`CMS:PageData` is also read by `ContentZoneViewComponent` to scope content zones to the current
page. Any controller or view component that needs the current page should read from
`HttpContext.Items`, not the database.

---

## 5. `PageControllerBase<TConfig>`

```csharp
public abstract class PageControllerBase<TConfig> : Controller where TConfig : class, new()
{
    protected PageDTO? CurrentPage => HttpContext.Items["CMS:PageData"] as PageDTO;
    protected TConfig PageConfig => HttpContext.Items["CMS:PageConfig"] as TConfig ?? new TConfig();
    public abstract Task<IActionResult> Index();
}
```

- `CurrentPage` — the resolved `PageDTO`; `null` for code-based routes, or if the controller is
  reached without going through the transformer
- `PageConfig` — the typed configuration; returns a default instance if not set (safe fallback)
- `Index()` — the action the transformer dispatches to unless the route's `DefaultsJson` names a
  different one

`CurrentPage.ViewName`, when set, is the page's view override. **Applying it is the controller's
responsibility** — the CMS stores `ViewName` on `PageDTO` but never selects a view itself. Each page
controller reads `CurrentPage.ViewName` in `Index()` and passes it to `View(...)` (falling back to
`Index` when it is null/empty); the seeded `/wadmin` Dashboard sets it to `Index`, the default view, and is built
from widgets in its `Main` zone. The admin **View Name** dropdown on the page form is a `ViewPicker`
field whose options are populated client-side by `page-upsert.js` from
`GET /wadmin/pages/registry/{name}/properties` — `PageRegistryHandler.GetProperties` returns
`IViewDiscoveryService.GetControllerViews(name)`, i.e. `Views/{ControllerName}/*.cshtml`.

---

## 6. `[PageController]` Attribute Reference

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `DisplayName` | `string` | Controller name (spaces inserted) | Shown in the admin page type dropdown |
| `Description` | `string` | `""` | Help text in admin UI |
| `Category` | `string` | `"General"` | Groups related page types |
| `ConfigurationType` | `Type?` | `null` | Configuration class for per-page settings |
| `IconClass` | `string` | `""` | CSS icon class |
| `Order` | `int` | `0` | Sort order within category |

The attribute is a **seeding** input, not a runtime lookup. At startup,
`CmsPageControllerSeeder.EnsurePageControllerRegistrationsSeeded` scans the Core, Admin, and entry assemblies
for `Controller` subclasses carrying `[PageController]` and inserts a
`PageControllerRegistrationDTO` row for each `ControllerName` not already present. For existing rows
the seeder re-syncs `ConfigurationTypeName` and `PropertyDefinitionsJson` (the only two fields
derived from code analysis) on every version row in place, without minting a version (the shared registry
sync, see [Area 7](07-cms-bootstrap.md)); display metadata (DisplayName, Description, Category, Icon, Order) is
never overwritten after the first run. The database is the source of truth and the admin UI
at `/wadmin/pagetypes` is how you change page-type metadata.

---

## 7. `PageControllerRegistry`

`PageControllerRegistry` is a **singleton** that reads from the database, not from reflection. It
resolves `IPageControllerRegistrationService` through an `IServiceScopeFactory`, calls
`GetActiveAsync()`, and caches the result for **5 minutes**; `Invalidate()` drops the cache
immediately (every mutation in `PageControllerRegistrationModel` calls it). Load failures are
swallowed so a transient database problem cannot take down routing at startup.

Each row is projected into a `PageControllerInfo`:

```csharp
public class PageControllerInfo
{
    public string Name { get; set; }              // e.g. "GenericPage"
    public string DisplayName { get; set; }
    public string Description { get; set; }
    public string Category { get; set; }
    public string IconClass { get; set; }
    public int Order { get; set; }
    public Type ControllerType { get; set; }
    public Type? ConfigurationType { get; set; }
    public List<FormPropertyInfo> Properties { get; set; }
}
```

`ControllerType` and `ConfigurationType` are resolved from the stored type names at load time
(`Type.GetType`, then a sweep of loaded assemblies). `Properties` comes from the row's
`PropertyDefinitionsJson`, which was produced by `FormPropertyBuilder.BuildPropertyInfos`.

**Interface:**
```csharp
Task<PageControllerInfo?> GetByNameAsync(string controllerName, CancellationToken ct = default)
Task<IReadOnlyList<PageControllerInfo>> GetAllControllersAsync(CancellationToken ct = default)
Task<IReadOnlyList<string>> ValidateConfigurationAsync(string controllerName, object configuration, CancellationToken ct = default)
void Invalidate()

// Sync twins over the same snapshot, for callers that cannot await
PageControllerInfo? GetByName(string controllerName)
IReadOnlyList<PageControllerInfo> GetAllControllers()
IReadOnlyList<string> GetCategories()
IReadOnlyList<PageControllerInfo> GetByCategory(string category)
object? CreateDefaultConfiguration(string controllerName)
IReadOnlyList<string> ValidateConfiguration(string controllerName, object configuration)
```

`GetByNameAsync` is used by the transformer at runtime. `GetAllControllers` feeds the admin page-edit
UI's page-type dropdown (`EditorType.PageControllerPicker`). `ValidateConfiguration` applies
`[FormProperty]` required/range/length/pattern checks to a deserialized config object (the shared
`FormPropertyConstraints`; a pattern has HTML `pattern` semantics — empty passes, whole-value match).

---

## 8. `[CmsRoute]` — Code-Based Routes

`[CmsRoute]` declares a route directly on a controller class, for URLs that are part of the
application rather than editor-managed content.

```csharp
[CmsRoute("/lab/routes/product/{id:int}", Order = 30, Action = "ProductId")]
[CmsRoute("/lab/routes/docs/{**path}", Order = 70, Action = "DocsPath")]
public class CodeTestController : Controller { /* ... */ }
```

| Member | Type | Default | Description |
|---|---|---|---|
| `Pattern` | `string` | *(ctor, required)* | The route pattern |
| `Order` | `int` | `0` | Match precedence — lower wins |
| `Action` | `string` | `"Index"` | Action to dispatch to |
| `NavigationName` | `string?` | `null` | Link text for navigation widgets; a route without one is not rendered by `RouteNavigationViewComponent`. On a pattern that already exists the rest of the attribute is not re-applied, but a `NavigationName` added later does backfill a **blank** name on the existing row (never overwriting an admin-set one) |
| `Defaults` | `string?` | `null` | Extra route defaults, as a raw JSON object |
| `Constraints` | `string?` | `null` | Stored verbatim into `ConstraintsJson` |
| `DataTokens` | `string?` | `null` | Extra data tokens, as a raw JSON object |

`AllowMultiple = true`, so one controller can declare many routes.

**Registration.** `CmsRouteSeeder.EnsureCodeBasedRoutesSeeded` runs at startup in *both* bootstrap
modes (skip with `WEBWAYCMS_SKIP_CODEBASEDROUTES=true`). It scans the Core, Admin, Presentation,
and entry assemblies for non-abstract `Controller` types carrying the attribute, normalizes each
pattern, and inserts a row with `OwningContentType = "CodeBased"` and
`DataTokens["RouteSource"] = "CodeBased"`. **Seeding is idempotent by pattern**: a pattern that
already exists is skipped, and the existing row is never updated. Changing a `[CmsRoute]` pattern
in code therefore adds a route rather than editing one — delete the stale row in
`/wadmin/cmsroutes` (or rebuild the database) to retire it.

Once seeded, code-based routes are ordinary rows: they compete with page routes purely on `Order`
then pattern length, and an admin can edit or delete them.

A worked example of every supported pattern form lives in the
[WebWayCMS.TestHost](https://github.com/MrSpicer/WebWayCMS.TestHost)
repo (`Controllers/CodeTestController.cs`).

---

## 9. How a Page Gets Its URL

A page has no route column: its URL is derived from the page's
**Slug** plus its **parent** (a versioned containment, `PageModel.ParentRelation`), and written into `CMSRoutes`
**on publish, never on save**.

`PageModel.DeriveRoutePatternFromSlug(slug, parentRoutePrefix)`:

- with a parent prefix ⇒ `parentPrefix.TrimEnd('/') + "/" + slug`
- no prefix and slug is `"home"` (case-insensitive) ⇒ `"/"`
- otherwise ⇒ `"/" + slug`

**Parentage is a versioned relation, not a route.** `PageUpsertViewModel.ParentNodeId` is
`[ContentRelation("pages", Kind = Containment)]` (optional: a root page has none), shown on the page form
as the **Parent Page** picker (listing every page at every depth as `{ id, title, path }`, parent first, built
from the current drafts and the parent relation by `PageModel.GetApiListAsync`; on an existing page's form the
picker asks for `?excludeSubtreeOf={nodeId}`, so the page and its descendants are left out) and pre-filled
from `?parentRoute=` (route→owner lookup) on create. The mapper
moves it to and from the version's `ParentNodeId` relation row, so a move is an ordinary edit, a draft until
publish (`ContentNode` has no parent column). The relation binder refuses a parent that is the page itself or
one of its descendants. `PageModel` reads the parent with `Version.TargetOf(ParentRelation)`.

**On publish**, `DeriveRoutePatternForPublishAsync` derives the prefix from the parent named by the
version being published (descendants: their **published** version), through the **parent node's**
route (`GetByOwningContentAsync(parentNodeId)`), falling back to the page's own existing route, then
to no prefix — so a first publish of a child under `/docs` lands at `/docs/child`, not `/child`.
A page can own several rows (a Derived route plus Explicit aliases), so the prefix is taken from its
**Derived** row (`PrefixRoute`: projected rows carry a `RouteMode` data token; a row with no route item
is a generated one and counts as Derived), else the first by `Order`, then pattern. A parent at `/about`
with an alias `/company` always gives `/about/team`.

**Slug-collision check.** `PageModel.IsSlugAvailableAsync(slug, parentNodeId, excludeNodeId)` runs on
*both* save and publish. It checks (a) that no sibling *current draft* under the same parent already
claims the slug — via the sibling-scoped `FindCurrentDraftsRelatedAsync(ParentRelation, parentNodeId)` query
(`FindCurrentDraftsWithoutRelationAsync(ParentRelation)` for root pages) rather
than scanning every draft — and (b) `IsPatternAvailableAsync` — catching reserved and code-based
patterns. A collision fails the save (or publish) with
`"A page with this slug already exists at this location."` on the `Slug` field rather than silently
stealing a URL.

`PublishPageAsync` validates the slug (via `IsSlugAvailableAsync`) first. A page with **route items**
(every page the CMS creates has one) then publishes in **one `ICmsTransaction`**: the page's publish, the publish
of each related route item, their projection into `CMSRoutes` (stale owner rows removed), and — when its
Derived pattern changed — the re-projection of every **live** descendant's Derived routes, from the
descendant's **published** page and route versions (a never-published child gets no URL; a live child's
draft slug change stays a draft). Any failure rolls all of it back and the publish reports it: a
collision, a related route item that no longer exists (`"Route '/docs' no longer exists; edit the page's
routes and publish again."` — a revert/discard can restore a relation whose item an earlier publish
deleted), or a descendant whose moved URL collides (`"The publish was rolled back: the child URL '…'
could not be moved. …"`). The route cache is invalidated again after the transaction, since the route
service invalidates before the commit. Zone items are published, and page history captured, only after
it commits. A page with **no** route items (one built outside the page form) takes a simpler path: it publishes, then
replaces its route (`UnregisterContentRoutesAsync` + `RegisterContentRoutesAsync`); if that fails it
reverts the publish (`RevertPublishAsync`) and re-upserts the snapshotted previous route(s). Either way a
page is never left Published with no route. `UnpublishPageAsync` calls `UnregisterContentRoutesAsync` (which hard-deletes the
page's routes). Unpublishing a page therefore removes its URL without deleting the page. A draft slug
change does not touch the route table until published.

When the admin "Add child" link supplies a `parentRoute`, `ResolveParentNodeIdAsync` first matches a
`CMSRoutes` row by pattern; if none exists (an unpublished parent) it falls back to walking the
current drafts through the same path-derivation the admin tree uses, so a child can be created
directly beneath an unpublished parent.

`UnpublishPageAsync` calls `UnregisterContentRoutesAsync` (which hard-deletes the page's routes) and
then sweeps the page-tree zone items' **widget** route rows: their patterns are prefixed from the
page's URL, so keeping them would leave routes to a page that is no longer live. A republish
re-derives widget routes for every live tree item (see below), so the sweep is reversible.

A page publish registers the widget routes of the zone items it published, then:

- **when the page's route changed** — its first route row (the one widget patterns are prefixed from)
  has another pattern or defaults than before the publish, which includes a first publish and a
  republish after an unpublish — it re-derives the routes of **every other live item** in the zone tree.
  A widget's pattern is prefixed from the page's route at registration time, so an already-live Article
  widget would otherwise keep `/old-slug/{slug}` after the page moves to `/new-slug`;
- **otherwise** it re-derives only the live widgets inside a container the publish put live (a removed
  Layout restored: its widgets show again without a version of their own), so a publish that leaves the
  URL alone touches nothing else;
- either way, the rows of every **published item the page does not show** — removed (inactive) items,
  and active widgets nested under a removed container — are swept in one
  `ICMSRouteService.DeleteByOwningContentsAsync` call (a no-op query once they are gone).

`IContentZoneService.GetLiveTreeItemsForPageAsync` splits the tree's published items into `Live` (what
the page shows: active items under active containers) and `Removed` (every other published item in the
tree). A re-derive failure on an unchanged live widget is reported as "some live widgets' routes could
not be updated", apart from the pending items' "some zone changes failed".

The admin page tree is built by joining pages to their `CMSRoutes` patterns and splitting those
patterns into segments. A page with **no active route** (unpublished) derives its path by walking
its parent relation, so unpublished children nest under their parent instead of surfacing at root.
`PageTreeNode` exposes this as `Path`, plus `DescendantCount`: the page's descendant pages
at every depth by the parent relation, which the Pages list's delete confirm states ("Delete 'Docs' and its 2
child pages?").

**Deleting a page deletes its subtree.** `PageModel.DeleteSelfAsync` removes one page (its route projection,
its zones and the page); the relation engine (`ContentDeleteService`) deletes the child pages first, deepest
first, each with its zones, items and owned route items, in one transaction. `DeletedDescendants` (the admin
flash, MCP `delete_content`) counts the child pages.

---

## 10. `IRouteRegistrationService` and Routable Widgets

`RouteRegistrationService` is the single place that turns domain content into route rows. The
registration methods return `(bool Success, string? ErrorMessage)` so a collision surfaced by
`UpsertAsync` propagates up to the caller (`PageModel.PublishPageAsync` returns the error instead of a
bare success).

| Method | Purpose |
|---|---|
| `RegisterContentRoutesAsync(content, routePattern, controllerName, contentNodeId, navigationName, ct)` | Writes the owning content's route with `Defaults = {controller, action}`, `DataTokens = {RouteContentType}`, and the supplied `NavigationName`, truncated to `CMSRouteDTO.NavigationNameMaxLength` (a title allows 500 characters, the column stores 256; an over-long value would fail the insert, which `UpsertAsync` can only report as a route-pattern collision). `PageModel.PublishPageAsync` supplies it: a publish replaces the row wholesale, so when `previousRoutes` is non-empty it carries that row's `NavigationName` forward **as-is**, and only a page with no prior route row at all (its first publish) seeds one from the draft's `Title`. An admin edit therefore survives a republish — and so does a deliberate *clear*, which is what takes the page out of the navigation widgets — at the cost of a later title rename no longer propagating |
| `UnregisterContentRoutesAsync(contentNodeId, ct)` | Hard-deletes all routes owned by that content |
| `RegisterWidgetRoutesAsync(...)` | First sweeps the owner's existing routes (a widget's route set is fully recomputed, so a rename/reparent drops stale patterns), then prefixes a widget's pattern with its parent page route, merges the parent's defaults, and injects `DataTokens["ParentPageNodeId"]`; each generated route is upserted by its own `(owner, pattern)`, so a multi-route widget keeps every route |
| `TryRegisterWidgetRoutesAsync(componentName, contentZoneItemNodeId, parentPageNodeId, isActive, metadataJson, ct)` | Looks the component up among the registered `IRoutableViewComponent`s and registers its routes if it is one, passing the item's effective display mode (`List` only when `metadataJson` selects it and the widget's registration `SupportsList`); returns `(bool Success, string? ErrorMessage)` — the inactive/no-parent/no-widget/no-page-route early-outs are benign no-ops reported as success, and a real `UpsertAsync` collision propagates as failure |

Two interfaces opt content into this:

```csharp
public interface IRoutableContent
{
    string RouteContentType { get; }
    Task<IReadOnlyList<CMSRouteDTO>> GetRoutesAsync(Guid contentNodeId, CancellationToken ct);
}

public interface IRoutableViewComponent
{
    string ComponentName { get; }
    Task<IReadOnlyList<CMSRouteDTO>> GenerateRoutesAsync(
        string parentRoute, Guid contentZoneItemNodeId, WidgetDisplayMode displayMode, CancellationToken ct);
}
```

`PageModel` implements `IRoutableContent` (`RouteContentType => "Page"`). `ArticleViewComponent`
implements `IRoutableViewComponent` — an Article widget on a page (Single or List mode) registers a
`{slug:regex(^[a-z0-9-]+$)}` sub-route beneath that page's URL, which is how article detail URLs work. A
List-mode `Faq` (TestHost) registers none: route generation receives the item's display mode.

---

## 11. `AdminContentTypeConstraint` and `/wadmin` child pages

`AdminContentController`'s routes are `wadmin/{contentType:admincontenttype}…`. `AdminContentTypeConstraint`
(Core, registered as `admincontenttype` by the Admin module) matches an incoming request only when
`IAdminHandlerRegistry` has a handler under that key. It asks the singleton `AdminContentTypeKeys` (the
handler keys, read from the first request's registry and kept), so a `/wadmin/*` request — a CMS page such as
`/wadmin/users` included — never builds the scoped registry and every handler just to answer that. Without it, those attribute routes outrank the
`{**slug}` catch-all, so every CMS page one segment under `/wadmin` (e.g. the seeded `/wadmin/users`) answered
the controller's "No admin handler registered" 404. URL generation is never constrained.

The other direction is guarded too. In admin mode `CMSRouteService.UpsertAsync` refuses a pattern whose first
segment under `/wadmin` is a registered content type (`/wadmin/pages`, `/wadmin/pages/{x}`): such a page
would never be reached. The check goes through the `IAdminRouteReservations` seam (Data):
`NoAdminRouteReservations` by default, `AdminContentRouteReservations` in admin mode. The latter resolves the
registry lazily, because the page handler → route service → reservations → registry chain would otherwise be a
DI cycle.

## 11b. `NotReservedConstraint`

A route constraint that rejects a segment equal to one of the admin controller's literal action segments.
It is registered, but no shipped admin route uses it. The reserved words are:

```
edit, delete, create, registry, api, reorder, versions
```

Registered in the route constraint map by the Admin module via:
```csharp
services.Configure<RouteOptions>(o => o.ConstraintMap["notreserved"] = typeof(NotReservedConstraint));
```

This is unrelated to
`CMSRouteDTO.IsReserved`, which concerns public URL matching.

---

## 12. Built-in Page Types

**`GenericPageController`** — `[PageController(DisplayName = "Generic Page", Order = 0)]`
- `PageControllerBase<GenericPageConfiguration>` (`GenericPageConfiguration : PageConfiguration`, the shared SEO/head
  fields; see [page-system.md → Page Head and SEO](../page-system.md#page-head-and-seo))
- Renders `Views/GenericPage/Index.cshtml` (shipped in `WebWayCMS.Presentation`)
- The controller of the seeded home page at `/`

**`GenericAdminPageController`** — `[PageController(DisplayName = "Generic Admin Page", Order = 1)]`
- Lives in `WebWayCMS.Admin`; carries `[RequirePermission(KernelPermissions.UseAdmin)]` (`admin.use`)
- The controller of the seeded `/wadmin` page, whose `ViewName` is `"Dashboard"`

Both are seeded into `PageControllerRegistrations` on first startup.

---

*See also:* [docs/page-system.md](../page-system.md) for the step-by-step guide to creating a custom page type.
