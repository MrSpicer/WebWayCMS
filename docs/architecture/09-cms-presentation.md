# Area 9: CMS View Components & Presentation

**Namespaces:**
- `WebWayCMS.ViewComponents` (excluding `ContentZoneViewComponent`, covered in [Area 4](04-content-zone-framework.md)) — in `WebWayCMS.Presentation`, `WebWayCMS.Admin` (form controls), `WebWayCMS.Dashboard` and `WebWayCMS.UserManagement`
- `WebWayCMS.Views.*`
- `WebWayCMS.Services` — `IViewDiscoveryService`, `ViewDiscoveryService` (in `WebWayCMS.Core`)

**Depends on:** Content Domain Models (ViewModels), Content Zone Component Framework (admin zone edit views), Identity (admin views gated by `[Authorize]`)
**Consumed by:** Web project layout files via `CompiledRazorAssemblyPart`

---

## 1. Embedded Razor Views — and Which Assembly Ships Them

Every CMS assembly with views ships them pre-compiled. The kernel adds `WebWayCMS.Presentation`, and each module adds itself
with `AddApplicationAssembly`, as two application parts:

```csharp
apm.ApplicationParts.Add(new AssemblyPart(asm));              // controllers, ViewComponents
apm.ApplicationParts.Add(new CompiledRazorAssemblyPart(asm)); // pre-compiled .cshtml views
```

| Assembly | Contains |
|---|---|
| `WebWayCMS.Presentation` (kernel) | ContentZone, Layout, RichText and RouteNavigation with their public views, the fallback `_Layout` (its head is `<cms-page-head>`, see [page-system.md → Page Head and SEO](../page-system.md#page-head-and-seo)), a `_ViewStart` that names it, and the error view |
| `WebWayCMS.Accounts` | The Identity Razor Pages area, `_IdentityLayout`, `_LoginNavPartial`, and the styles the admin shares |
| `WebWayCMS.Admin` | The `/wadmin` views of the kernel's content types, the admin layout and partials, the form controls, the zone editor, and the admin scripts |
| Each other module | Its widgets with every render mode's views, its admin screens and its scripts |

A module that does not apply to a kind of host (see [Area 11](11-deployment-modes.md)) is not a part there, so its views can't
be found. An `[AdminHostOnly]` controller in a shared module is left out of a rendering-only host the same way.

`WebWayCMS.Core` and `WebWayCMS.Forms` are added as plain `AssemblyPart`s (controllers,
ViewComponents, and the `FormFieldsTagHelper`) — they ship no views.

The Web project uses runtime Razor compilation in development (`AddRazorRuntimeCompilation()`) so changes to `.cshtml` files in the Web project are picked up without rebuild. The CMS libraries' views are pre-compiled and are not affected by runtime compilation.

**View resolution precedence:** ASP.NET Core searches the Web project's `Views/` folder before falling back to the CMS libraries' compiled views. To override any CMS view, create a file at the same relative path in the Web project.

**Static assets** are served from each library's `wwwroot` via the RCL convention:
`~/_content/WebWayCMS.Accounts/css/admin.css`, `~/_content/WebWayCMS.Admin/js/admin.js`,
`~/_content/WebWayCMS.Media/js/media-picker.js` and so on. Every local `<link>`/`<script>` carries `asp-append-version="true"`, which renders the build-time
fingerprinted URL (`admin.{hash}.css`, served `immutable`; see [07-cms-bootstrap](07-cms-bootstrap.md)).

---

## 2. Admin Layout Structure

`WebWayCMS.Admin` provides the shared admin layout:

| File | Purpose |
|------|---------|
| `Views/Shared/_LayoutAdmin.cshtml` | Root admin layout (also the file of the seeded **Admin** Page Layout, whose `Footer` layout zone it renders outside modal frames): navbar, local Bulma and Font Awesome (Accounts' `bulma.min.css` and `lib/font-awesome`), the CSRF and CKEditor-license meta tags, and the CKEditor 5 CDN stylesheet + bundle (every admin page) |
| `Views/Shared/_AdminNavbar.cshtml` | Top navigation bar (partial, included by `_LayoutAdmin`). A **Content** dropdown lists every published content type registration (`IContentTypeRegistrationService`) that has an admin handler (`IAdminHandlerRegistry`), except the types the hand-written **Advanced** dropdown links to (`AdminNavigationGroups.AdvancedContentTypeKeys`, shared with the Dashboard: widgets, page types, content zones, content zone items, routes, content types, plus Form Components, CMS Routes and API Tokens), ordered by the registration's `Order` then its plural name and labelled with that plural name; each links to `/wadmin/{key}`; ahead of them it renders `RouteNavigation` with `AdminRoutes = true`, so any published `/wadmin`-prefixed route with a `NavigationName` appears automatically |
| `Views/Shared/_DeleteConfirmModal.cshtml` | Reusable delete confirmation modal, rendered once by the layout |
| `Views/AdminShared/VersionHistory.cshtml` | Shared version history list view used by all content types |

Assets referenced by the layout: `~/_content/WebWayCMS.Accounts/css/admin.css` (shared with
`_IdentityLayout`) and `~/_content/WebWayCMS.Admin/js/admin.js`. The Accounts `.csproj` compiles
`WebWayCMS.Accounts/Styles/admin.scss` (an entry file over the per-section partials in `Styles/admin/`) into its
`wwwroot/css/admin.css`; the Admin `.csproj` compiles `WebWayCMS.Admin/Styles/content-zone-edit.scss` (the zone editor,
loaded by `ContentZone/edit.cshtml`) into its `wwwroot/css/content-zone-edit.css`, and copies
the view-adjacent `edit.js` / `PageUpsert.js` / `PageZonesEdit.js` into `wwwroot/js/` as part of the build.

Each admin view folder carries its own `_ViewStart.cshtml` pointing at `_LayoutAdmin`, so individual
views do not set `Layout` themselves.

---

## 3. Built-in View Components

| Package | Components |
|---|---|
| `WebWayCMS.Presentation` (kernel) | `ContentZone`, `RouteNavigation`, `LayoutViewComponent`, `RichTextViewComponent` (configurations in `WebWayCMS.ContentZones.Configuration`) |
| `WebWayCMS.ContentBlocks` | `ContentBlockViewComponent` |
| `WebWayCMS.Articles` | `ArticleViewComponent` |
| `WebWayCMS.Media` | `ImageViewComponent` |
| `WebWayCMS.Logging` | `LogViewerViewComponent` |
| `WebWayCMS.UserManagement` | `UsersViewComponent`, `UserRolesViewComponent` |
| `WebWayCMS.Dashboard` | the five Dashboard widgets |

The widgets of ContentBlocks, Articles, Media and Logging are in the namespace
`WebWayCMS.Widgets.ViewComponents`, their configurations in `WebWayCMS.Widgets.Configuration`.

### `RouteNavigationViewComponent`

**Invocation:**
```razor
@await Component.InvokeAsync("RouteNavigation", new { config = new RouteNavigationConfiguration() })
```

**Purpose:** Renders a navigation tree of links for every active CMS route.
It reads `ICMSRouteRegistry.GetActiveRoutesAsync()` (the 60s-cached route registry),
so it surfaces routes owned by non-Page content (routable widgets, `[CmsRoute]` controllers) as well as
pages. It renders bare `<a class="navbar-item">` links with a nested `<ul>` for children and no wrapping
element, so it drops straight into a navbar.

**Link text is the route's `NavigationName`**, and a route without one is **not rendered at all** — the
widget is an opt-in menu, not a dump of every route. Page routes get theirs from the page title on their
*first* publish (see `RegisterContentRoutesAsync` in [03-page-routing.md](03-page-routing.md)); code-based
routes declare theirs on `[CmsRoute(..., NavigationName = "…")]`; anything else is named by an admin at
`/wadmin/cmsroutes`. Clearing the name there is the supported way to pull a page out of the menu — a
republish carries the blank forward rather than re-seeding it from the title.

**Filters**, applied in order: patterns containing a `{` placeholder are always excluded (they cannot be
linked without values); routes with no `NavigationName` are excluded; reserved routes are excluded unless
`IncludeReserved` (a reserved row never dispatches — `CMSRouteService.MatchRouteAsync` skips it — so it is
an unroutable placeholder); then the `/wadmin` prefix partition. That last one matches on a **segment
boundary** (`AdminPathPrefix`), so a public route at `/wadmin-guide`
stays in the public nav instead of being swept into the admin navbar. Last, unless `AdminRoutes` is set, the routes of a page
the user may not view (`content.view`), and of the widgets on that page, are left out ([24 §7](24-permissions.md#7-reads));
code-based and manual routes always stay.

When an `ICmsLinkBuilder` is present (both deployment modes), one row per route item is kept for the
request's **culture chain** — its best-ranked culture, falling back to the default row — and a row from a
culture **outside** the chain is dropped before grouping: its pattern is not a URL in the request's language,
so linking it under the current prefix would 404. Widget rows share a `RouteNodeId`; manual rows have no
cross-culture identity, so each culture's manual row is its own item.

**Nesting** happens *after* filtering: each surviving pattern is attached to its nearest surviving
ancestor pattern (`/blog/news` under `/blog`), or stays at the root when it has none. A filtered-out
parent therefore lets its children rise a level — so a named child of an **unnamed** parent appears at the
top level. The site root (`/`, or `/fr` under a culture prefix) is
never treated as a parent, so it does not swallow every other link.

**Order:** every level (root items and each item's children) is sorted by `NavigationName`, case-insensitive, then by
pattern. Route rows carry no position, and the registry returns them in match order, so a publish that rewrites route
rows can't reshuffle the menu.

**Hidden pages:** a page marked Hidden, the pages below it and the routes of the widgets on them are left out. The menu of the admin
(`AdminRoutes`) shows them.

**Parameter:** `RouteNavigationConfiguration? config` — `AdminRoutes`, `IncludeReserved`, plus the
inherited `WidgetConfiguration` view picker (`ViewName`, over the `view.*` files in
`Views/Shared/Components/RouteNavigation/`).

**In-CMS consumer:** `WebWayCMS.Admin/Views/Shared/_AdminNavbar.cshtml` invokes it with
`AdminRoutes = true` and `ViewName = "Navbar"`. The navbar renders on `/wadmin` pages, so
the widget resolves admin render mode automatically and renders `admin.Navbar.cshtml`, so a host
re-skinning `view.default.cshtml` cannot break the admin navbar. It is a named variant rather than
`admin.default` so that a `RouteNavigation` widget placed in a zone on an admin page still falls back
to its own `view.{ViewName}` instead of rendering as bare navbar links;
see the warning in §6. The integration host drives its whole public navbar from it; see §6
for how that host re-skins the view for Bootstrap.

---

### `ContentBlockViewComponent`

**Invocation:**
```razor
@await Component.InvokeAsync("ContentBlock", new { config = myConfig })
```

**Purpose:** Renders a reusable content block by ID. Fetches the latest published version from `IContentBlockReader` and renders it. Used as a widget within content zones.

**Parameter:** `ContentBlockContentZoneConfiguration config` — contains the content block identifier and rendering options.

---

### `ArticleViewComponent`

**Invocation:**
```razor
@await Component.InvokeAsync("Article", new { config = myConfig })
```

**Purpose:** List-capable, routable `WidgetViewComponent`. **Single** renders the article named by the URL slug (on the item's own `{slug}` route) or the configured article; **List** renders the articles of a list (sorted, capped), owns the same `{slug}` route and renders its own list's article there, and yields on another item's widget route. Reads through `IArticleReader`, which hides an article whose list is not visible. See [widget-system.md](../widget-system.md) → *Built-in list-capable widget: Article*.

**Parameter:** `ArticleContentZoneConfiguration config` — `ArticleId` (Single); `ArticleListId`, `MaxItems`, `SortOrder` (List); plus the inherited `ViewName`/`ListViewName` pickers. Views: `view.default`, `list.default`, `_NotFound`, `edit.default`.

---

### `LayoutViewComponent`

**Invocation:**
```razor
@await Component.InvokeAsync("Layout", new { config = new LayoutContentZoneConfiguration() })
```

**Purpose:** Renders a multi-column layout by composing multiple `ContentZone` components. The layout variant determines how columns are arranged.

**Parameter:** `LayoutContentZoneConfiguration config` — specifies the layout variant.

Every variant has `view.*` (public: `section`/`container`-wrapped Bulma columns), `admin.*` (the same slots, flush in
an admin page body) and `edit.*` (the zone editor) views.

**Available layout variants:**

| Variant | Description |
|---------|-------------|
| `Default` | Single column (full width) |
| `SingleColumn` | Explicit single column |
| `TwoColumnEqual` | Two equal 50/50 columns |
| `TwoColumnSidebar` | Main content + narrow sidebar |
| `ThreeColumn` | Three equal columns |
| `FourColumn` | Four equal columns |
| `OneThirdTwoThird` | 1/3 + 2/3 split |
| `AsymmetricRightHeavy` | Narrow left + wide right |
| `CenteredNarrow` | Centered, constrained-width single column |
| `HeaderContentFooter` | Three stacked rows (header/body/footer) |
| `HeroWithColumns` | Full-width hero row + columned body |

Each variant renders named zone slots (`Column1`, `Column2`, `Header`, `Footer`, etc.) that editors populate with widgets.

---

## 4. Shared Admin Partials

Located in `WebWayCMS.Admin`:

| File | Description |
|---------|-------------|
| `Views/Shared/_DeleteConfirmModal.cshtml` | Bulma modal for delete confirmation; renders a form POST to the delete route |
| `Views/AdminShared/VersionHistory.cshtml` | Full version list view with restore and delete-version actions |
| `Views/Shared/Components/ContentZone/edit.cshtml` | The inline zone editor, with its own `edit.js` (styles: Presentation `Styles/content-zone-edit.scss`) |

### Admin slots

A module adds markup to the shared admin screens without those screens naming it (`WebWayCMS.Admin.Slots`):

```csharp
services.AddAdminSlot<MyNoticeViewComponent>(AdminSlot.ScreenNotice);
services.AddScoped<IAdminScreenObserver, MyScreenObserver>();
```

| `AdminSlot` | Where | `context` |
|---|---|---|
| `Head` | end of every admin page's `<head>` | none |
| `ScreenNotice` | top of every admin page's content, above the flash messages | none |
| `Scripts` | after the admin's own scripts | none |
| `PageEditorActions` | the ⋯ menu of the page and page layout zone editor: render `a` or `button` elements with class `dropdown-item` | `PageZonesEditViewModel` |

`_AdminSlot` invokes each registered view component, in registration order, with `slot` and `context`; a component with
nothing to show returns empty content. The layout's slots do not render in a modal frame. An `IAdminScreenObserver` is
told when an editing screen opens, before the screen loads its data, and leaves what it found in ViewData for its slot
component. Editing awareness uses the first three slots, and page history's **History** link the last.

The public components directory (`WebWayCMS.Presentation/Views/Shared/Components/`) contains the default views for the core ViewComponents (e.g. `ContentZone/Default.cshtml`, `RouteNavigation/view.default.cshtml`). Their edit-mode views (`edit.*.cshtml`, rendered only by the admin zone editor) and the generic edit card (`Views/Shared/_WidgetEditCard.cshtml`) ship in `WebWayCMS.Admin`. A module carries both kinds for its widgets in its own `Views/Shared/Components/{Name}/` (e.g. `ContentBlock/view.default.cshtml`, `ContentBlock/edit.default.cshtml`). Widget view files are named `{mode}.{variant}.cshtml`; see [widget-system.md → Render Modes](../widget-system.md).

---

## 5. `IViewDiscoveryService`

`ViewDiscoveryService` discovers available view names (excluding partials prefixed with `_`) from **two combined sources**, so the result is correct in both debug and Release/Docker builds. It is a **scoped** service, and caches each component's scan for the request — widget rendering (`WidgetViewResolver`) resolves views on every render.

1. **Compiled views from application parts** — enumerates `ApplicationPartManager` → `ViewsFeature` and inspects each `CompiledViewDescriptor.RelativePath`. This is the only source available in Release/Docker, where views are compiled into assemblies (e.g. `CompiledRazorAssemblyPart` for `WebWayCMS.Presentation`) and no `.cshtml` files exist on disk.
2. **Filesystem scan** — scans standard ASP.NET view locations on disk, so freshly-added `.cshtml` files appear in development without a rebuild.

The two result sets are unioned (case-insensitive).

```csharp
public interface IViewDiscoveryService
{
    IReadOnlyList<string> GetAvailableViews(string componentName, WidgetRenderMode mode);
    bool TryResolveView(string componentName, WidgetRenderMode mode, string? variant, out string? viewName);
    bool TryResolveView(string componentName, FormFieldRenderMode mode, string? variant, out string? viewName);
    IReadOnlyList<string> GetControllerViews(string controllerName);
}
```

**`GetAvailableViews(componentName, mode)`** — returns the **variant names** of the views at exactly `/Views/Shared/Components/{componentName}/{mode}.{variant}.cshtml`, with the mode prefix stripped (`view.TwoColumnEqual.cshtml` → `TwoColumnEqual`). Un-prefixed files are ignored. Sources:
- Compiled descriptors at that path (e.g. `/Views/Shared/Components/{componentName}/view.default.cshtml`)
- `{contentRoot}/Views/Shared/Components/{componentName}/` (development, runtime compilation)

Only the locations the Razor view engine searches for a non-area view component are scanned. Widget
rendering trusts a discovery hit and renders it without further fallback, so a view under `Areas/*`
or in a sibling folder would be reported but then fail to load (a 500 instead of falling back to
`view.default`).

Each component's scan is cached for the service instance's lifetime. Outside Development the host
registers one shared instance (views are compiled, so the set is fixed and public renders do no
per-request IO); in Development it creates one per request, so a freshly-added `.cshtml` shows up
without a restart.

Used by the `ViewPicker` `EditorType` — `FormViewPicker` calls this server-side with the field's
`RenderMode` to populate the dropdown (a stored value not among the discovered views is retained as an
option so an edit load keeps the selection; a mode with no views renders no picker).

**`TryResolveView(componentName, mode, variant, out viewName)`** — maps an empty/`default` or named
variant to the real file name (`view.TwoColumnEqual`), matching case-insensitively. `WidgetViewResolver`
builds the per-mode fallback chain on top of it. The `FormFieldRenderMode` overload does the same for
form controls (`adminwrite.default`), and `FormFieldViewResolver` builds their chain.

**`GetControllerViews(controllerName)`** — returns views whose path tail is `Views/{controllerName}/{view}.cshtml` (optionally under an `Areas/{area}/` prefix). Sources:
- Compiled descriptors matching that tail (e.g. `/Views/{controllerName}/Index.cshtml`)
- `{contentRoot}/Views/{controllerName}/`
- Sibling directories

Used by `PageRegistryHandler.GetProperties` to return the list of available views for a page controller
type. The page form's **View Name** dropdown is populated client-side from this: `page-upsert.js`
calls `GET /wadmin/pages/registry/{name}/properties` and rebuilds the `<select>` from `availableViews`
(the selected page type's `Views/{ControllerName}/*.cshtml`), preserving the current selection when it
is still offered.

---

## 6. Overriding CMS Views in the Web Project

To replace any CMS view with a custom version:

1. Create a file at the same relative path in `MySite/Views/`
2. ASP.NET Core's view resolution searches the Web project first

For example, to replace the admin navbar (from `WebWayCMS.Admin`):
- Create `MySite/Views/Shared/_AdminNavbar.cshtml`

For ViewComponent default views:
- Create `MySite/Views/Shared/Components/ContentBlock/view.default.cshtml`

No configuration changes are needed; view resolution precedence handles the override automatically.

**Worked example — re-skinning a component for a different CSS framework.** The CMS ships Bulma markup,
but the integration host is a Bootstrap site. It overrides
`Views/Shared/Components/RouteNavigation/view.default.cshtml` to emit a self-contained
`<ul class="navbar-nav flex-grow-1">` of `<li class="nav-item"><a class="nav-link">` instead of the
shipped bare `<a class="navbar-item">`, and turns any item with children into a Bootstrap
`dropdown-toggle` + `.dropdown-menu`. Its `_Layout.cshtml` then just calls
`@await Component.InvokeAsync("RouteNavigation")`. The same host uses this technique for all eleven
`Components/Layout/view.*.cshtml` views.

Things worth copying from that view:

- **Emit your own wrapper element**, so the component stays valid whether it lands in a navbar or a
  content zone.
- **Use the target framework's real submenu idiom — a nested list is not one.** The obvious translation
  of the Bulma view is a nested `<ul class="navbar-nav">`, and it does not work:
  `.navbar-expand-* .navbar-nav` is a **descendant** selector, so the inner list also inherits
  `flex-direction:row` and renders as a second tier *inside* its parent `<li>`, leaving a ragged
  two-tier block instead of a bar. Bootstrap supports exactly one navbar submenu — the dropdown.
- **When the toggle stops being a link, repeat the item's own link inside the menu.** A
  `dropdown-toggle` is `href="#"`, so without a first `.dropdown-item` pointing at the parent's own
  path, that page becomes unreachable from the nav.
- **Match the framework's depth limit.** Bootstrap has no true multi-level menu, so the host flattens
  grandchildren into the same `.dropdown-menu` with a `ps-*` indent rather than dropping them. Where the
  framework *does* nest (the shipped Bulma view), recurse rather than looping one level deep, so deep
  trees are not silently truncated.

> ⚠️ **An override is app-wide, not host-page-only.** View resolution is per *application*, and the
> admin UI renders in the same application — so shadowing a file also changes what the **admin** sees
> wherever the admin renders that same file. Render modes are what keep the two apart: a host overrides
> the public `view.*` files, while the admin renders different files — the zone editor renders
> `edit.*` views (or the generic edit card), and the admin navbar renders `RouteNavigation` in
> `Admin` mode (`WebWayCMS.Admin/Views/Shared/Components/RouteNavigation/admin.Navbar.cshtml`). A host
> is therefore free to re-skin `view.*` for its own CSS framework without touching the admin UI. A CMS
> view rendered on both sides gets its own mode-prefixed admin/edit file the same way.
> **Name overrides** with the `{mode}.{variant}.cshtml` scheme: an un-prefixed
> `Default.cshtml` is ignored by discovery and silently stops overriding the CMS's `view.default`.

### ImageViewComponent

Renders an image from the CMS media library inside a content zone.

```cshtml
@await Component.InvokeAsync("Image", new ImageContentZoneConfiguration { ImageNodeId = id })
```

Configured by `ImageContentZoneConfiguration` (`ImageNodeId`, `CssClass`, `ShowCaption`,
`ViewName`). It references an image *content node* rather than a blob hash, so alt text and caption
are defined once on the content item and the reference can be seeded with `@seed:{guid}`.

`ImageNodeId` is `Guid?` on purpose — a non-nullable value type in a widget configuration silently
discards the entire saved configuration when the admin leaves the field empty. `InvokeAsync` takes
exactly one nullable parameter of the configuration type, which is what the zone renderer's
single-parameter argument binding requires.

The view emits explicit `width`/`height` from the media catalog to avoid layout shift, and the
component renders empty content when no image is selected — it also runs live inside the admin
inline editor, where a freshly dropped widget has no configuration yet.

See [16-media-and-images](16-media-and-images.md).

## 6b. Themes and view lookup

A site may select a public and an admin theme (see [25-themes](25-themes.md)). `cms.AddTheme(assembly)` registers a compiled
Razor class library's views only (never its controllers or view components). The active theme (`IThemeContext`) is
placed before host and package views by `ThemeViewLocationExpander` and `ThemeRazorViewEngine`; the theme's views win
over a host's own `Views/`. Base views stay available when the theme does not replace them.

`ViewDiscoveryService` keys its component and layout caches by theme and deliberately includes only the active theme's
files (plus base views), so a view discovery hit always matches the view the engine will render. Pickers use
`IThemeViewDiscovery`: a page's theme when a page is known, else base views plus the views unique to both of the site's
active themes, labelled with the theme. A missing stored page `ViewName` falls back to the controller's default view with a
warning; a missing page layout file keeps `_ViewStart` (its layout zones stay hidden), and the Page Layouts list flags a
layout missing from the public theme and base views.

`_LayoutAdmin` links the active admin theme's manifest `admin.styles` after the Accounts admin CSS; `_IdentityLayout` links
the public theme's `account.styles` after it. `Themes:Ignore` (`Admin`, `Public`, `All`) is the safety switch.

## 7. Localization

The admin, the Identity pages and the built-in widgets' admin views ship in English, French, Spanish and Simplified
Chinese. The UI culture is the admin's selected culture ([23-content-variants](23-content-variants.md#10-the-admins-selected-culture));
the neutral culture is English and looks nothing up. Terms and tone: [translation glossary](../translation-glossary.md).

**Package resources.** Each package that shows text marks its assembly with `[assembly: CmsStrings("{Package}.Resources.{X}Resources")]`
and ships `Resources/{X}Resources.{fr,es,zh-Hans}.resx`, keyed by the English text (an empty neutral `.resx` holds the
build item). The resource manager walks culture parents, so `fr-CA` uses `fr` and `zh-hans` uses `zh-Hans`. Keys
ignore case (the resource compiler keeps only one of two keys that differ in case), and a text that starts in lowercase
gets its translation in lowercase, so `password` and `Password` share one entry.
`ICmsTextLocalizer` (`CmsTextLocalizer.Shared`, registered in both modes) reads them:

| Lookup | Finds |
|---|---|
| `Find(assembly, text)` | `text` in one assembly's resource |
| `FindName(name)` | a name (type, widget, page type, form component, category) in any package's resource |
| `FindMessage(message)` | a built message: an exact key, else a `{0}` placeholder key matching the whole message, its values filled in (each translated when it is a known name) |

**Views.** The packages' `_ViewImports` inject `CmsViewLocalizer<TPackage>` as `Localizer`: the host's per-view
resource first, then the package's resource, then the English text.

- `Localizer["Text"]` is for static view text. It always formats, so literal braces are doubled (`{{userId}}`), and the
  value is trusted HTML.
- `Localizer.GetString(value)` is for anything dynamic (a flash, a change note, a stored state). It HTML-encodes and
  falls back to `FindMessage`. Never pass dynamic text to the indexer.
- `Localizer.Name(name)` translates a registry or type name.

**Form fields.** `FormFieldsTagHelper` translates labels, help, placeholders, group headings, pattern messages and
dropdown labels when it renders (`FormPropertyLocalizer`): the declaring assembly's resource, then any package's
names. The registries, the database registrations and MCP `describe_content_type` stay English.

**Messages.** Services and models build English messages (MCP and the logs read them unchanged) and the admin
translates them where it shows them:

- `MessageLocalizationFilter` (an admin MVC filter) translates ModelState errors and the `error` of a JSON reply.
- `_LayoutAdmin` shows flashes and the views show change notes through `Localizer.GetString`.
- A message with values needs a placeholder key, e.g. `Component '{0}' not found.`
- DataAnnotations go through `CmsStringLocalizer`. `CmsValidationMessageProvider` gives the common attributes their
  English text as an explicit message, because MVC (and the client `data-val-*` attributes) only localizes explicit messages.

**Scripts.** `cms-text.js` (Accounts, loaded first) defines `window.WebWayText(key, …args)` (`WebWayAdmin.text`
in the admin). `_LayoutAdmin` and `_IdentityLayout` render the translations of every registered
`CmsScriptTexts` (one per package with scripts: `AdminScriptTexts.Keys`, `MediaScriptTexts.Keys`, …) as JSON in `<html data-cms-text>` (`CmsScriptText.Build`): a data attribute, not an
inline script. A new script text is added to the list and to the resources.

**Rich text.** `_LayoutAdmin` loads the pinned CKEditor release's `translations/{fr,es,zh-cn}.umd.js` with SRI
(`CkEditorLanguage`: `zh-hans` → `zh-cn`, regional tags use their language; English loads nothing) and `admin.js`
passes it as the editor's UI language. The content language is the culture being edited (`content-variant-culture`).
The files are under `CspPolicyBuilder.CkEditorScriptSource`, so the CSP needs no new source. A CKEditor upgrade needs
new hashes for these files too.

**Completeness.** `TranslationCompletenessTests` (Host.Tests) reads the sources and fails when a view key, a
`[FormProperty]` text, a shown code message (flashes, model errors, JSON errors, `…Message` constants,
`(false, "…")` results) or a script text is missing in any of the three languages, or when placeholders differ.

**Stays English:** log messages, MCP, and the account pages Microsoft's Identity UI package still serves (e.g.
Manage/Email, LoginWith2fa).

**A host's own types** add the same: `[assembly: CmsStrings(...)]` on the host assembly and its own
`Resources/*.{culture}.resx` with the English texts of its `[FormProperty]` attributes, type and widget names and
messages; its views can use its own per-view resources through the same `Localizer`.
