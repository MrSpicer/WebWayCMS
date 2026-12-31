# Page System

The page system drives dynamic URL routing — every database-managed page is dispatched to a custom controller type that you define in the Web project (or the CMS library).

> **Routes:** a page's live URLs are **plain, unversioned** rows written by **Publish** (never Save),
> and the route transformer resolves pages through `IContentStore<PageDTO>.GetAsync(nodeId)`. A page's
> `ControllerName` is persisted on `PageDTO` so Publish can write its route. See
> [architecture/01-data-tier.md](architecture/01-data-tier.md) and
> [architecture/03-page-routing.md](architecture/03-page-routing.md).

## Table of Contents

- [System Overview](#system-overview)
- [Core Components](#core-components)
- [Creating a Custom Page Type](#creating-a-custom-page-type)
- [Accessing Page Data in Your Controller](#accessing-page-data-in-your-controller)
- [Placing Content Zones in Your View](#placing-content-zones-in-your-view)
- [Page Head and SEO](#page-head-and-seo)
- [\[PageController\] Attribute Reference](#pagecontroller-attribute-reference)

---

## System Overview

Routing is database-backed. A page's URL is a row in the `CMSRoutes` table, derived from the page's
**Slug** (plus its parent page, a versioned containment relation) and written when the page is **published** — never on save.

On every request, `CMSRouteTransformer` (a `DynamicRouteValueTransformer`) intercepts the catch-all
route `{**slug}` registered by the CMS inside `UseWebWayCms()`. It:

1. Normalises the request path (lowercase, strips a trailing slash).
2. Matches the path against the active `CMSRoutes` patterns via `ICMSRouteService.MatchRouteAsync`: the request culture chain is matched in one pass — a literal pattern before a parameterized one, then culture rank, then `Order`. First match wins; reserved routes are skipped.
3. Reads `controller` (required) and `action` (default `"Index"`) from the matched route's `DefaultsJson`, and resolves the controller against `IPageControllerRegistry`.
4. Loads the owning page (via the route's `OwningContentNodeId`) and deserialises the config from the page record's `ConfigurationJson` column into the controller's declared config type, storing both the `PageDTO` and the config object in `HttpContext.Items`.
5. Returns `{ controller, action }` plus any route values captured by the pattern — ASP.NET Core dispatches to `{ControllerName}Controller.Index()`.

The controller extends `PageControllerBase<TConfig>`, which exposes `CurrentPage` (the `PageDTO`) and `PageConfig` (the typed config) as read-only properties backed by `HttpContext.Items`. The `Index()` action typically renders a Razor view with `PageConfig` as the model, and the view places one or more **ContentZones** for admin-managed widget regions.

`[PageController]`-decorated controllers are discovered by reflection **once at startup** and seeded into the `PageControllerRegistrations` table; `IPageControllerRegistry` then serves them from the database with a 5-minute cache. So a new page type still needs no manual registration — but after the first run the database is the source of truth, and you edit page-type metadata at `/wadmin/pagetypes`.

---

## Core Components

| Class | File | Role |
|---|---|---|
| `CMSRouteTransformer` | `WebWayCMS.Routing/Routing/CMSRouteTransformer.cs` | Matches the request path to a `CMSRoutes` row and populates `HttpContext.Items` |
| `ICMSRouteService` | `WebWayCMS.Data/Data/Services/CMSRouteService.cs` | Stores and matches route patterns |
| `PageControllerBase<TConfig>` | `WebWayCMS.Core/Controllers/PageControllerBase.cs` | Abstract base class; exposes `CurrentPage` and `PageConfig` |
| `[PageController]` | `WebWayCMS.Forms/Attributes/PageControllerAttribute.cs` | Marks a controller as a page type; drives admin UI metadata |
| `PageControllerRegistry` | `WebWayCMS.Routing/Pages/PageControllerRegistry.cs` | Caches page-type metadata loaded from the database |
| `IRouteRegistrationService` | `WebWayCMS.Core/Services/RouteRegistrationService.cs` | Writes a page's route row on publish; hard-deletes it on unpublish |
| `GenericPageController` | `WebWayCMS.Core/Controllers/GenericPageController.cs` | Built-in default page type; canonical implementation example |

---

## Creating a Custom Page Type

### Step 1 — (Optional) Create a configuration class

Configuration properties appear as form fields in the admin page-edit UI. Omit this class entirely if the page type needs no configuration.

**`MySite/Pages/MyPageConfiguration.cs`**

```csharp
using WebWayCMS.Attributes;
using WebWayCMS.Controllers;

namespace MySite.Pages;

public class MyPageConfiguration : PageConfiguration
{
    [FormProperty(Label = "Heading", EditorType = EditorType.Text, Order = 1)]
    public string Heading { get; set; } = string.Empty;

    [FormProperty(Label = "Show Sidebar", EditorType = EditorType.Checkbox, Order = 2)]
    public bool ShowSidebar { get; set; }
}
```

Properties without `[FormProperty]` are ignored by both the admin form generator and the JSON deserialiser.

Deriving from `PageConfiguration` (optional) adds the shared search, social and head-markup fields to the page's form
(see [Page Head and SEO](#page-head-and-seo)). A configuration that doesn't derive from it still gets the default head
tags. Give your own fields orders below 1000, so they come before the shared ones.

### Step 2 — Create the controller

**`MySite/Pages/MyPageController.cs`**

```csharp
using WebWayCMS.Attributes;
using WebWayCMS.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace MySite.Pages;

[PageController(
    DisplayName = "My Page",
    Description = "A custom page with a sidebar option.",
    Category = "General",
    ConfigurationType = typeof(MyPageConfiguration),
    Order = 10)]
public class MyPageController : PageControllerBase<MyPageConfiguration>
{
    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<MyPageController>();

    public override Task<IActionResult> Index()
    {
        _logger.Information("Rendering MyPage: {PageId} - {Title}",
            CurrentPage?.Id,
            CurrentPage?.Title);

        return Task.FromResult<IActionResult>(View(PageConfig));
    }
}
```

- `ConfigurationType` in `[PageController]` must match the generic type parameter on `PageControllerBase<T>`. When only one of the two is specified the seeder resolves the effective type from the other; a warning is logged when both are present and differ. The configuration type tells the route transformer which type to deserialise the stored configuration JSON into, and tells the admin UI which properties to render as form fields.
- Constructor injection works normally — add parameters and they will be resolved from DI.

### Step 3 — Create the Razor view

**`MySite/Views/MyPage/Index.cshtml`**

```cshtml
@model MySite.Pages.MyPageConfiguration

<h1>@Model.Heading</h1>

@await Component.InvokeAsync("ContentZone", new { zoneName = "Main" })

@if (Model.ShowSidebar)
{
    @await Component.InvokeAsync("ContentZone", new { zoneName = "Sidebar" })
}
```

The view needs no head code: the layout's `<cms-page-head>` emits the title (the page's title unless the view sets
`ViewData["Title"]` or an SEO title is configured) and the SEO tags. The view name must be `Index.cshtml` and the folder name must match the controller name without the `Controller` suffix (i.e. `MyPage` for `MyPageController`).

### Multiple views per page type

A page type may ship several views, not just `Index`. Place each additional view in the same folder —
`Views/{ControllerName}/TwoColumn.cshtml`, `Views/{ControllerName}/Landing.cshtml`, and so on — and the
admin **View Name** dropdown on the page form lists them (populated client-side from the registry
endpoint `GET /wadmin/pages/registry/{name}/properties`, which discovers `Views/{ControllerName}/*.cshtml`
via `IViewDiscoveryService.GetControllerViews`).

**The controller is responsible for applying the override** — the CMS stores `ViewName` on `PageDTO`
but does not switch views itself:

```csharp
public override Task<IActionResult> Index()
{
    var viewName = CurrentPage?.ViewName;
    var effective = string.IsNullOrWhiteSpace(viewName) ? "Index" : viewName;
    return Task.FromResult<IActionResult>(View(effective, PageConfig));
}
```

An empty `ViewName` falls back to the default `Index` view. The built-in `GenericPageController`
additionally special-cases `"Default"`, but that is its own choice, not a framework requirement.

### Step 4 — No registration required

At startup the CMS scans `Assembly.GetEntryAssembly()` (the Web project) along with its own
assemblies and seeds a `PageControllerRegistrations` row for each `[PageController]` it has not
seen before. The new page type then appears in the admin page-creation UI under the `Category`
specified in the attribute, for the users who may create pages of it; its settings can carry permission rules too
([Area 24 §8](architecture/24-permissions.md#8-components)).

> Seeding adds new page types and re-syncs `ConfigurationTypeName` and `PropertyDefinitionsJson` on
> existing rows. Display metadata (DisplayName, Description, Category, Icon, Order) is never
> overwritten after the initial insert — edit it at `/wadmin/pagetypes` instead.
> Set `WEBWAYCMS_SKIP_DEFAULTPAGECONTROLLERS=true` to suppress seeding entirely.

### Step 5 — Give the page a URL

Page types are not URLs. Create a page in the admin UI at `/wadmin/pages`, pick your page type from
the **Controller** dropdown, and set its **Slug**. The CMS derives the route pattern from the slug
and writes it to `CMSRoutes`:

- slug `about` at the root ⇒ `/about`
- slug `team` created under `/about` ⇒ `/about/team`
- the slug `home` is special-cased to the site root, `/`

Unpublishing a page unpublishes its route, which removes the URL without deleting the page. For
URLs that belong to the application rather than to editor-managed content, use `[CmsRoute]` on the
controller instead — see [architecture/03-page-routing.md](architecture/03-page-routing.md#8-cmsroute--code-based-routes).

### Page history

Every change to a page or its widgets records a **page history entry** — the page and every widget in
its zones (nested zones included) as they were right after that change, with a note such as "Added
ContentBlock to Main" — and every publish records a **Published** entry (what went live). Every save of a
widget is also its own version, so a single widget's history shows each edit, move and removal. In the page zone editor
(`/wadmin/contentzones/page/{nodeId}`), **History** in the ⋯ menu lists the entries. Each one can
be viewed (what changed against the previous entry), compared with the current draft, previewed (the
page and its widgets as they were; everything else as published now), deleted, or **reverted to**. A
revert restores the page and all of its widgets as drafts; widgets added since are removed (as inactive
drafts, never deleted), and nothing goes live until you publish. **Discard changes** in the editor returns
the page to what is live the same way, and is recorded too, so it can be undone from the history. Each widget's toolbar also has a
History link to that widget's own versions, with a one-step Restore. See
[architecture/04-content-zone-framework.md](architecture/04-content-zone-framework.md#8b-history-in-the-zone-editor).

---

## Accessing Page Data in Your Controller

`PageControllerBase<TConfig>` exposes two read-only properties backed by `HttpContext.Items`:

```csharp
// The full database record for the current page
protected PageDTO? CurrentPage => HttpContext.Items["CMS:PageData"] as PageDTO;

// The deserialised configuration; falls back to new TConfig() if absent
protected TConfig PageConfig => HttpContext.Items["CMS:PageConfig"] as TConfig ?? new TConfig();
```

`PageDTO` is deliberately small — it carries only page-specific fields, plus the shared
`ContentVersion` (via `IVersionedContent`):

| Property | Type | Description |
|---|---|---|
| `VersionId` | `Guid` | Shared primary key / FK into `ContentVersions`; equals `Version.Id` |
| `Version` | `ContentVersion` | All shared fields (see below) |
| `ViewName` | `string?` | Optional view override; when set, the controller renders this view instead of `Index` |
| `ConfigurationJson` | `string` | Raw JSON for the page's controller configuration |

Shared fields are read through `CurrentPage.Version` (or `CurrentPage.Version.Node`):

| Property | Type | Description |
|---|---|---|
| `Node.Id` | `Guid` | Stable identifier across all versions of the page |
| `Title` | `string` | Page title |
| `Slug` | `string` | URL segment; the page's route pattern is derived from this (plus the parent page, `ParentNodeId` on the form: a containment relation, so a move is a draft until publish) |
| `State` | `ContentVersionState` | `Published`/`Draft`/`Archived`/…; the page's route is written on publish |
| `Node.IsHidden` | `bool` | Left out of the menu, with the pages below it, and of lists; still opens by its URL. Applies on save, without a publish |
| `VersionNumber` | `int` | Monotonically increasing version number |

There is **no `Route` on `PageDTO`** — the URL lives on the page's `CMSRoutes` row (`Pattern`), and
`ControllerName` selects the page type. Read the matched row from `HttpContext.Items["CMS:RouteData"]`
if a page type needs its own URL at runtime. For the full set of shared fields, see `ContentVersion`
in [`docs/content-system.md`](content-system.md) and [architecture/01-data-tier.md](architecture/01-data-tier.md).

**Route value access:** values captured by the route pattern are available as ordinary route values
through `RouteData.Values`:

```csharp
var id = RouteData.Values["id"] as string;
```

---

## Placing Content Zones in Your View

ContentZones are admin-managed widget regions. Invoke them from your view with:

```cshtml
@await Component.InvokeAsync("ContentZone", new { zoneName = "Main" })
```

Each zone name is scoped to the current page's `NodeId` automatically. Content shared across pages (e.g. a footer)
lives in a **layout zone**, placed in the layout file with `layout = true`; it belongs to the page's
[Page Layout](#page-layouts):

```cshtml
@await Component.InvokeAsync("ContentZone", new { zoneName = "Footer", layout = true })
```

See [`docs/widget-system.md`](widget-system.md) for full ContentZone documentation including how to create new widget types.

---

## Page Layouts

MVC layouts are content too. A **Page Layout** (`pagelayouts`, admin **Content → Page Layouts**) is a title plus a
layout file: any `Views/Shared/_Layout*.cshtml` in the host or its packages (`IViewDiscoveryService.GetLayouts()`, a
host file shadows a package file of the same name). It owns the zones its file declares with `layout = true` and has a
page's lifecycle: edits to those zones are drafts until the layout is published, it can discard changes, it has a
page-set history (list, compare, preview, revert), and it previews at `/_preview/{layoutNodeId}` (a placeholder body in
the layout). Its zone editor is `/wadmin/contentzones/layout/{layoutNodeId}`; a page's editor links to its layout's
(**Edit layout**).

**Choosing a layout.** `PageConfiguration` has a **Page Layout** field (`PageLayoutNodeId`, a `pagelayouts` reference).
A page controller (`PageControllerBase`) resolves, per request:

1. the page's own choice, when that layout is readable (published; the draft in a preview);
2. else the site's default page layout (`SiteDTO.DefaultPageLayoutNodeId`, set by the content seed's site block,
   `"defaultPageLayout": "@seed:…"`);
3. else nothing: the view keeps its `_ViewStart` layout.

The resolved layout is applied to the page's view by `CmsLayoutPageActivator` before the view body runs, so a view that
sets `Layout` itself still wins. Views that aren't page-controller views (admin screens, code routes, Razor Pages) keep
their `_ViewStart` layout. When a stored page `ViewName` no longer exists, `PageControllerBase` logs a warning and renders
the controller's default view. A theme can supply the view or layout file ([25-themes](architecture/25-themes.md)); the
Page Layouts list flags a layout whose file the public theme and base views lack.

**Which layout a layout zone belongs to.** A `layout = true` zone resolves the Page Layout from the file it is rendered
in: the request's own layout if it names that file, else the site default if it does, else the oldest readable layout
naming the file. When none does, the zone renders nothing. So an admin screen (which uses `_LayoutAdmin` from its
`_ViewStart`) still shows the Admin layout's zones, and a code route shows the site default's.

Widgets in layout zones register no widget routes. A layout that is a site's default can't be deleted, nor can one a
page picks. The Admin layout (`_LayoutAdmin`) is in the admin package: on a host without the admin, a page set to it keeps its
`_ViewStart` layout. The CMS seed ships **Default** (`_Layout`) and **Admin** (`_LayoutAdmin`); the seeded admin pages pick Admin.

---

## Languages

On a site with several cultures a page has one variant per culture, each with its own title, slug, zones, versions and
publish state. The default culture's URLs are bare (`/about`); every other public culture's are prefixed (`/fr-ca/a-propos`).
An untranslated page serves the default content under the prefix, and the page head lists an `hreflang` alternate for
every public culture. See [03-page-routing](architecture/03-page-routing.md) (per-culture routes) and
[23-content-variants](architecture/23-content-variants.md).

## [PageController] Attribute Reference

| Property | Type | Default | Description |
|---|---|---|---|
| `DisplayName` | `string` | Controller name (spaced) | Label shown in the admin page-type dropdown |
| `Description` | `string` | `""` | Help text shown in the admin UI |
| `Category` | `string` | `"General"` | Groups related page types in the dropdown |
| `ConfigurationType` | `Type?` | `null` | Config class whose `[FormProperty]` properties are rendered as form fields; must match the `TConfig` generic parameter |
| `IconClass` | `string` | `""` | CSS class for the icon shown in the admin UI (e.g. `"fa-file"`) |
| `Order` | `int` | `0` | Sort order within the category; lower values appear first |

---

*For architectural reference — the matching algorithm and pattern syntax, `[CmsRoute]`, reserved routes, registry internals, the `HttpContext.Items` contract, `NotReservedConstraint`, and built-in page types — see [docs/architecture/03-page-routing.md](architecture/03-page-routing.md).*

---

## Page Head and SEO

A page's `<head>` tags come from the layout, not from the page's view. The layout calls the
`<cms-page-head>` tag helper (`PageHeadTagHelper`, `WebWayCMS.Core/TagHelpers`) in place of its `<title>`:

```cshtml
@addTagHelper *, WebWayCMS.Core   @* in _ViewImports.cshtml *@

<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    @await RenderSectionAsync("Meta", required: false)
    <cms-page-head title-suffix=" - My Site" />
    @await RenderSectionAsync("Styles", required: false)
</head>
```

The shipped fallback `_Layout` (Presentation) and the TestHost layout do this; a host that overrides `_Layout` adds the
same line. The admin and Identity layouts don't use it.

`IPageHeadBuilder` (`PageHeadBuilder`, `WebWayCMS.Core/Pages`, scoped, both modes) builds the tags from the page and
configuration the route transformer stored in `HttpContext.Items`. The fields come from the optional base class
`PageConfiguration` (`WebWayCMS.Core/Controllers`, which `GenericPageConfiguration` derives from):

| Group | Field | Tag(s) | When empty |
|-------|-------|--------|------------|
| Search | `SeoTitle` | `<title>` (+ the layout's `title-suffix`) | the view's `ViewData["Title"]`, then the page title |
| Search | `MetaDescription` | `<meta name="description">` | no tag |
| Search | `Keywords` | `<meta name="keywords">` | no tag |
| Search | `CanonicalUrl` | `<link rel="canonical">`, `og:url` | the request path on `PublicUrl:BaseUrl` (an entry must be an absolute http(s) URL) |
| Search | `NoIndex`, `NoFollow` | `<meta name="robots">` | no tag |
| Social | `SocialTitle` | `og:title` | the resolved title (without the suffix) |
| Social | `SocialDescription` | `og:description` | the meta description |
| Social | `SocialImageNodeId` | `og:image` (absolute media URL), `og:image:alt`, `twitter:card=summary_large_image` | no image, `twitter:card=summary` |
| Advanced | `Meta` | the page's additional `<meta>`/`<link>` tags, sanitized (`HeadMarkupSanitizer.SanitizeMeta`) | — |
| Advanced | `Style` | `<style>` with the page's custom CSS, sanitized (`HeadMarkupSanitizer.SanitizeCss`) | — |

**robots.txt.** `/robots.txt` is served by `RobotsController` (Core, both modes; its pattern is reserved in the
route table, so no page can claim it): `User-agent: *` with `Disallow` lines for `/wadmin`, `/_preview`, `/Identity`
and `/api`, `text/plain`, cacheable for an hour. A host replaces it by shipping its own `wwwroot/robots.txt` (the static
file middleware answers before routing). There is no sitemap yet.

`og:type` is always `website` on a CMS page. Every value is attribute-encoded; only the two sanitized fields are emitted
raw. A draft or page-history preview (`/_preview/...`) gets `noindex, nofollow` and no canonical/`og:url`. Off a CMS
page (a code route, a non-CMS view) the tag helper emits only the title from `ViewData["Title"]`.

`SocialImageNodeId` is a `[ContentRelation("images", TargetOptional = true)]` config relation (stored as a `config.SocialImageNodeId` row on the
page's version, Restrict on delete: an image used as a page's social image can't be deleted). Every page configuration
type that inherits it shares that one relation: `ContentRelationRegistry` declares an inherited relation once, on its
declaring type, so several page types can derive from `PageConfiguration` without a name collision.

Page configuration is JSON, so all of this needs no migration. Note that the whole configuration (the SEO fields
included) shares the 4000-character `ConfigurationJson` limit.

