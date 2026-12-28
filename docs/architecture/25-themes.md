# Area 25: Themes

**Namespaces:**
- `WebWayCMS.Data.Services.Themes` — `ThemeManifest`, `InstalledTheme`, `IThemeCatalog` / `ThemeCatalog`
- `WebWayCMS.Services.Themes` — `IThemeContext` / `ThemeContext`, `IPageThemeResolver`, `IThemeViewDiscovery` / `ThemeViewDiscovery`, `ThemeViewOption`, `PageThemeRequest`, `ThemeSelectionPaths`
- `WebWayCMS.Views` — `ThemeViewLocationExpander`, `ThemeRazorViewEngine`
- `WebWayCMS.Startup` — `ThemeManifestReader`, `PageThemeResolver`, `CmsRenderingRegistration`, `CmsMiddlewarePipeline`
- `WebWayCMS` — `ThemeSelectionMiddleware`, `ThemePreviewMiddleware`, `ThemesOptions`

**Depends on:** the kernel, sites, sites' tenants, the view engine and content zones
**Consumed by:** the public site, admin screens, account pages, the zone editor and MCP

---

## 1. What a theme is

A theme is a compiled Razor class library (an RCL) that ships `.cshtml` views, CSS, JavaScript and fonts, and an embedded
`theme.json` manifest. It is installed by deploying the package and calling `cms.AddTheme(typeof(MyTheme).Assembly)` (a
package can call it from its `IWebWayCmsModule`). Switching between installed themes needs no deployment; adding a theme
does.

A site has two settings: **public theme** and **admin theme**. They change separately, and one theme can support both (a
site may name the same theme twice). A theme's views win over the host's `Views/` and every CMS package's compiled views;
whatever it doesn't replace is still found in the host and the packages, so a theme can restyle without replacing anything.

Themes are isolated: only the active theme's compiled views are ever searched or listed. Parent themes are reserved
(`parent`) and not implemented.

## 2. Package shape

```text
Acme.Theme/                        Razor class library (`Microsoft.NET.Sdk.Razor`, `AddRazorSupportForMvc` true)
  theme.json                       embedded resource
  Themes/Acme/Views/
    _ViewImports.cshtml            required: Razor does not inherit /Views/_ViewImports
    _ViewStart.cshtml              required: a theme without it renders pages with no layout
    GenericPage/Index.cshtml       page view
    Shared/_Layout.cshtml          public layout
    Shared/Components/Article/
      view.default.cshtml          replaces a base view
      list.Cards.cshtml            adds a variant
      admin.default.cshtml         used when this is the admin theme
    Shared/Components/RouteNavigation/admin.Navbar.cshtml
    AdminPage/_ViewStart.cshtml    admin folders name `_LayoutAdmin`, as in the Admin package
    AdminPage/Pages.cshtml         replaces an admin screen (a theme's to maintain across versions)
    Shared/_IdentityLayout.cshtml  replaces the account layout (optional)
  wwwroot/                         served under ~/_content/Acme.Theme/
```

```json
{
  "name": "Acme",
  "title": "Acme",
  "supports": ["public", "admin"],
  "admin": { "styles": ["css/admin.css"] },
  "account": { "styles": ["css/account.css"] },
  "externalOrigins": { "font-src": ["https://fonts.example.com"] },
  "parent": null
}
```

- `name` is the folder under `Themes/` and the value stored on the site; it is a single safe path segment of at most 64
  characters and must never change once released.
- `supports` lists `public` and/or `admin`. A theme can only be selected for a side it supports.
- `admin.styles` are linked after the CMS's admin CSS by `_LayoutAdmin`; `account.styles` are linked after it by
  `_IdentityLayout` (the public theme's account styles). A theme that wants its own account header/footer replaces
  `Shared/_IdentityLayout.cshtml`.
- `externalOrigins` is documentation for the operator only; it never widens the CSP. Add origins to `Csp:Directives`.
- `parent` is reserved for future parent themes.

The project embeds the manifest and takes it out of the content files. The Razor SDK publishes every `.json` file by default, so
a host that references two theme projects would otherwise fail to publish (`NETSDK1152`: two files named `theme.json`):

```xml
<Content Remove="theme.json" />
<EmbeddedResource Include="theme.json" LogicalName="theme.json" />
```

`AddTheme` registers only a `CompiledRazorAssemblyPart`: the theme's controllers and view components are never registered.
Registration fails at startup on a duplicate name, invalid/missing `theme.json`, a compiled item outside
`/Themes/{name}/`, or a missing required `_ViewStart.cshtml` / `_ViewImports.cshtml`.

## 3. Choosing a theme

`Sites.PublicTheme` and `Sites.AdminTheme` are nullable strings (max 64), added by one additive Kernel migration (`Themes`).
`SiteInfo` and `ISiteRegistry.ThemesOf` carry both; `TenantMirror` copies both columns to a tenant's database, and an
isolated host reads them from its tenant copy. A change to either column is a public change, so caches evict on every host
and the mirrored save updates an isolated host's tenant stamp.

`ISiteService.SetThemesAsync(siteId, publicTheme, adminTheme)` validates each name against installed themes and their
supported sides (an empty/null value clears that side; a side that keeps its theme is not checked, so one whose package was
removed doesn't block a change of the other side), saves, mirrors and invalidates the site registry. Its result is
`(bool Success, string? ErrorMessage)`.

A seed `site` block may name `"publicTheme"` and `"adminTheme"`. Each fills only a null stored value; an existing value is
never replaced, so a restart cannot undo an administrator's choice. Clearing a theme while the seed names one lasts only
until the next boot.

A name that is not installed (or does not support the side) renders without a theme; it is never an error page. The first
rendering of that side, a request, a draft preview or the zone editor, logs a warning: once per site and name in each process
(`SiteThemeResolution`). `Themes:Ignore` (`Admin`, `Public` or `All`, read once at startup) turns themes off for
that side: nothing of the theme is rendered, offered in a picker, or counted when a page layout's file is looked up. `Public` or `All` also removes the public theme from account pages, so a broken public theme cannot lock
administrators out of signing in.

### Which theme applies

| Rendering | Theme |
|---|---|
| Public pages, layouts, widgets and error pages | public |
| Login and account pages (Identity) | public: layout, partials and styles; bodies stay the CMS's |
| `/wadmin` screens, admin pages and every widget on them | admin |
| Preview (`/_preview/...`) | that of the page previewed (layout preview: public) |
| Zone editor: the screen around the zones | admin |
| Zone editor: `edit.*` widget views, slots and pickers | that of the page edited (a page layout's zones use public) |

A page is an **admin page** when its URL is under `/wadmin` (`IPageThemeResolver`): its published route's URL, or, for a page
that was never published, the one its draft would get (an explicit route item, else its slug below its nearest published
parent). The default language decides, since every language of a page is on the same side.

The request middleware selects public or admin after site resolution (`/wadmin` and `/api` are admin; Identity is public).
A post-routing middleware switches a draft preview to the previewed page's theme, with the request's own
`IPageThemeResolver` (scoped: it reads the site's tenant's database). The zone editor opens the page's theme
around each `ContentZone` invocation in its view, so the admin layout around it keeps the admin theme. Page forms record
the page theme on the request for pickers rendered after the action; registry form/property endpoints do the same from
`itemId`/`zoneId`. Slot discovery outside a request (`ContentZoneModel`) opens the zone's page theme around discovery.

## 4. View engine

Lookup order is: the active theme (`/Themes/{name}/Views/...`), the host's `Views/`, then CMS packages' compiled views.

1. `ThemeViewLocationExpander` prepends `/Themes/{name}` to every view location, areas included
   (`/Themes/{name}/Areas/{area}/Views/{controller}/{view}.cshtml`, `/Themes/{name}/Areas/{area}/Pages/…`), and
   writes the theme into `ViewLocationExpanderContext.Values`, so MVC's lookup cache is keyed by theme.
2. `ThemeRazorViewEngine` (a `RazorViewEngine` subclass, replaced as `IRazorViewEngine`) re-tries absolute `/Views/...` and
   `~/Views/...` paths under `/Themes/{name}` before the base path. It must be a subclass: `RazorViewEngine` passes itself
   to each view, so a decorator would be skipped when a view loads its layout.
3. `IThemeContext` is ambient (`AsyncLocal`, like `ISiteScope`): `Current` is the theme name, `Use` opens a request/side
   scope, and `UseForPage` marks a page-specific scope. `PageThemeRequest` records the page theme on a request when a
   result's pickers render after an action returns.

A host may turn on Razor runtime compilation (`AddRazorRuntimeCompilation()`, as the TestHost does in Development): a theme's
compiled views are found the same way. Changes to a theme's `.cshtml` files still need a build.

`PageControllerBase.View` falls back to the controller's default view (with a warning) when a stored page `ViewName` is not
found in the active theme or base views. Widgets already fall back between variants and to `default`; a missing page layout
file keeps the page's `_ViewStart` layout (its layout zones stay hidden). The Page Layouts admin list flags a layout file
the site's public theme and base views lack.

## 5. Discovery and pickers

`ViewDiscoveryService` reads `IThemeContext.Current` exactly as the expander does. Its component and layout caches are keyed
by theme; component paths must be exactly `Views/Shared/Components/{name}/{file}` or
`Themes/{active}/Views/Shared/Components/{name}/{file}`, layouts must be `Views/Shared/{file}` or
`Themes/{active}/Views/Shared/{file}`, and controller views must be `Views/{controller}/{file}` or
`Themes/{active}/Views/{controller}/{file}`. No other theme's files and no `Areas/` path are included.

`IThemeViewDiscovery` returns picker options. When a page is known (a page zone/editor scope or a `PageThemeRequest`) only
that page's theme is offered. When no page is known (a new page, the layout picker, widget registration, MCP view lists),
base views are unlabelled and views unique to each active site theme are labelled `Name (Theme)`, with both `PublicTheme`
and `AdminTheme` considered.

## 6. Admin, account and MCP surfaces

`_LayoutAdmin` links the active admin theme's `admin.styles` after the Accounts `admin.css`; `_IdentityLayout` links the
active public theme's `account.styles` after it. Both resolve the `IThemeCatalog` manifest and use
`~/_content/{assemblyName}/{style}` with asset versioning.

MCP `list_themes` (read-only) lists installed themes with name, title, supports and the visible sites that use each side.
`set_site_themes(siteId, publicTheme?, adminTheme?)` requires a system Admin, checks `ICatalogGuard` with
`CatalogOperation("set_site_themes", null, siteId)`, treats an omitted value as keep and an empty string as clear, and
returns the updated site.

## 7. Notes and limits

- **Theme views are server code.** `AddTheme` trusts the assembly like any package; nothing sandboxes it. Never upload a
  theme into a running host.
- **Replacing admin screens or `_LayoutAdmin` ties a theme to one CMS version.** Admin views bind to `Admin.Partials` and
  handler view models that can change between releases, and a replaced `_LayoutAdmin` must keep scripts in files and the
  CKEditor SRI hashes. Prefer `admin.styles` and the `--admin-*` properties.
- **Per-folder `_ViewStart`:** a theme's admin folders need their own `_ViewStart` naming `_LayoutAdmin`; a root `_ViewStart`
  naming `_LayoutAdmin` would put public pages in the admin layout.
- **Rendering-only hosts need the same theme packages.** They share no filesystem; a site whose theme only the admin host
  has renders without it there, with the warning.
- **Output cache:** responses are cached by host and path, not by theme; a theme change evicts through the catalog stamp
  (within the 5-second poll, no window mixes themes for the same request).
- A host with no themes renders exactly as before.
