# Widget System (Content Zones)

Content Zones are named, database-backed regions in a view that an admin can populate with **widgets** at runtime through the CMS admin UI — no code deploys required.

## Table of Contents

- [System Overview](#system-overview)
- [Core Components](#core-components)
- [Placing a Zone in a View](#placing-a-zone-in-a-view)
- [Editing and Publishing a Page's Zones](#editing-and-publishing-a-pages-zones)
- [Render Modes](#render-modes)
- [How to Add a New Widget](#how-to-add-a-new-widget)
- [Widget Context and Inherited Fields](#widget-context-and-inherited-fields)
- [Routable Widgets](#routable-widgets)

---

## System Overview

- A **Content Zone** is a named slot in a Razor view. Each zone stores an ordered list of widget instances in the database.
- The `ContentZone` view component renders all widgets assigned to a zone path. When an admin is viewing the page it also renders an inline "Add Widget" button and edit controls.
- **Themes** can replace or add widget views per site ([25-themes](architecture/25-themes.md)); discovery and rendering use the same active theme. Widgets on a public page use the public theme, those on admin pages the admin theme, and the zone editor's own widget views use the edited page's theme.
- **Widgets** are ViewComponent classes decorated with `[ContentZoneComponent]`. At startup the CMS reflects over the `WebWayCMS.Presentation` assembly, the entry assembly (`MySite`) and every assembly added with `AddApplicationAssembly` (by the host or by a [module](#built-in-widgets)) and **seeds a row per widget** into the `WidgetRegistrations` table. From then on the runtime registry, `IWidgetRegistry`, serves widget metadata from the database — so widgets can be renamed, re-categorised, or deactivated from the admin UI at `/wadmin/widgets` with no code change.
- Each widget can declare a typed **configuration class** deriving from `WidgetConfiguration`. Properties on that class decorated with `[FormProperty]` are rendered as form fields in the admin "Add Widget" modal; the base class contributes the per-mode view pickers.
- Widgets participate in **render modes**: their views are named `{mode}.{variant}.cshtml` (public `view.*`/`list.*`, admin-page `admin.*`/`adminlist.*`, zone-editor `edit.*`); the active mode is derived from where the widget renders and the item's Single/List display mode. See [Render Modes](#render-modes).

## Built-in Widgets

**Layout**, **Rich Text** and **RouteNavigation** (site menus and the admin navbar) are in the kernel (`WebWayCMS.Presentation`). Every
other built-in widget ships with the module it belongs to:

| Widget | Package |
|---|---|
| **Content Block** | `WebWayCMS.ContentBlocks` |
| **Image** | `WebWayCMS.Media` |
| **Article** | `WebWayCMS.Articles` |
| **Log Viewer** | `WebWayCMS.Logging` |
| **Users**, **User Roles** | `WebWayCMS.UserManagement` |
| the five **Dashboard** widgets | `WebWayCMS.Dashboard` |

A package holds the view component, its configuration class, its view models and every render mode's views, and for a
content type also the type itself. It is **self-registering**: the assembly declares
`[assembly: WebWayCmsModule(typeof(…Module))]`, the CMS discovers the module at startup (see
[Host Extensibility → Modules](architecture/14-host-extensibility.md#modules)), and the module adds its assembly (widget
seeding, MVC parts), its routable widgets and its pages' seed. Referencing the package is all it takes; `WebWayCMS` has all
of them, and `WebWayCMS.Widgets` is the first four in one reference for a host that picks its modules.

Layout ships an `admin.{variant}` view for every variant: the `view.*` slots without the public `section`/`container`
wrappers, so a Layout sits flush on an admin page.

### Dashboard widgets

The `/wadmin` Dashboard is a seeded `GenericAdminPage` (default `Index` view) whose `Main` zone holds a Rich Text header,
a `OneThirdTwoThird` Layout with **Quick Actions** (`DashboardQuickActions`), **Recent Changes**
(`DashboardRecentChanges`) and **Awaiting Review** (`DashboardAwaitingReview`), then **Content** (`DashboardContentTypes`),
**Site** (`DashboardSiteSummary`) and **System** (`DashboardSystemTypes`). The six widgets (category "Dashboard") derive from
`DashboardWidgetViewComponent`: each loads one `IDashboardModel` method (the described content types are memoized per
request), ships only `admin.default` and `edit.default` (a description card), and renders nothing on a public page, for
anyone but an Admin, or on a rendering-only host (no `IDashboardModel` there). They can be rearranged, removed or added
to any admin page in the zone editor like any widget. Recent Changes is the one with a configuration
(`DashboardRecentChangesConfiguration`): its `IncludeEveryLanguage` checkbox (default off) widens the list from the
selected culture's changes to every language's, each row named with its language and linking there. Awaiting Review lists
the selected culture's drafts in review that the user may approve (the gate decides, so approving one's own change needs
`content.approve-own`), longest waiting first, and renders nothing when none waits
([Area 24](architecture/24-permissions.md#10-review)).

**Removing a package from a host that used it** leaves its `WidgetRegistrations` rows and zone items in the database.
Public pages skip a widget that is not installed, and the zone editor shows the item with a notice so that it can be
removed. Installing the package again brings the widgets back. See
[Removing a module that has data](architecture/14-host-extensibility.md#removing-a-module-that-has-data).

---

## Core Components

| Class | File | Role |
|---|---|---|
| `ContentZoneViewComponent` | `WebWayCMS.Presentation/ViewComponents/ContentZoneViewComponent.cs` | Renders a zone by name; switches to edit view for admins |
| `IWidgetRegistry` / `WidgetRegistry` | `WebWayCMS.ContentZones/ContentZones/WidgetRegistry.cs` | Runtime widget metadata, loaded from the database with a 5-minute cache |
| `IWidgetRegistrationService` | `WebWayCMS.Data/Data/Services/WidgetRegistrationService.cs` | Queries the `WidgetRegistrations` table |
| `WidgetRegistrationModel` | `WebWayCMS.Core/Models/WidgetRegistration/WidgetRegistrationModel.cs` | The `widgets` admin content type |
| `[ContentZoneComponent]` | `WebWayCMS.Forms/Attributes/ContentZoneComponentAttribute.cs` | Marks a ViewComponent as a widget; read once at startup to seed its registration row |
| `[FormProperty]` / `EditorType` | `WebWayCMS.Forms/Attributes/FormPropertyAttribute.cs` | Drives config form field generation in the admin UI |
| `WidgetViewComponent` | `WebWayCMS.Presentation/ViewComponents/WidgetViewComponent.cs` | Base class for mode-aware widgets; `ModeView(config, model)` resolves the active mode's view, `DisplayModeFor(config)` reports Single/List |
| `WidgetConfiguration` | `WebWayCMS.ContentZones/Models/WidgetConfiguration.cs` | Abstract base for widget configs; carries the per-mode view pickers and the attached `WidgetMetadata` |
| `WidgetMetadata` | `WebWayCMS.ContentZones/Models/WidgetMetadata.cs` | Per-item metadata (display mode, admin label/note, CSS class, anchor) stored in the zone item's `MetadataJson` column |
| `IWidgetViewResolver` / `WidgetViewResolver` | `WebWayCMS.Core/Services/WidgetViewResolver.cs` | Pure per-mode fallback logic (chosen variant → mode default → mode fallback → generic card/nothing) |
| `IViewDiscoveryService` / `ViewDiscoveryService` | `WebWayCMS.Core/Services/ViewDiscoveryService.cs` | Discovers `{mode}.{variant}.cshtml` files across host views and package application parts |

---

## Placing a Zone in a View

```cshtml
@* Page-scoped zone — unique per page *@
@await Component.InvokeAsync("ContentZone", new { zoneName = "Hero" })

@* Layout zone — in a layout file; belongs to the page's Page Layout (footer, nav, etc.) *@
@await Component.InvokeAsync("ContentZone", new { zoneName = "Footer", layout = true })
```

- `zoneName` — slot name for the zone (e.g. `"Main"`, `"Sidebar"`); scoped to the current page or the containing item through the zone's `Owner` relation.
- `layout = true` — the zone belongs to the Page Layout resolved for the layout file it is in (see
  [Page Layouts](page-system.md#page-layouts)); nothing renders when no layout uses the file. A top-level zone outside a
  page view that is not a layout zone renders nothing: there are no global (name-based) zones.

In normal (non-admin) mode the component renders nothing if the zone has no items assigned.

---

## Editing and Publishing a Page's Zones

Clicking a page's title in the admin Pages list (or its **Edit zones** button) opens the page zone editor
(`/wadmin/contentzones/page/{pageNodeId}`): every zone assigned to the page, stacked on one screen in
the normal zone editor (Add Widget, edit, cog settings and permissions, delete, drag to move; nested Layout zones inline). The
header shows the draft status, **Publish** and **Discard changes** when there are changes, and a ⋯ menu with **History**,
**Edit layout** and **Unpublish**; its **Preview** switch shows the draft page in an iframe. Below it are the page's
languages (tabs) and segments (pills).

- **Edits to a page's zones are drafts.** Adding, editing, re-configuring, reordering, or deleting a
  widget in any zone under a page (nested zones included) saves a draft version; the live site is
  unchanged. Removing a widget saves an inactive version (never a delete), so it can be restored from its
  history; removing one that holds widgets asks first and says how many are inside.
  This applies to every write path — this editor, the single-zone editor, the Advanced item pages, MCP.
- **Publishing the page publishes its zones.** Any page publish (this editor, the Pages list, the page
  form, MCP `publish_content`) publishes the page and every pending zone item under it in one change
  set. The Pages list shows **Live · Changes pending** while zone drafts exist.
- **Discard changes** returns the page and its widgets to what is live, as new versions recorded in page
  history (so it can be undone); it is offered only for a published page with changes.
- **Changing a Layout's view keeps its content.** Switching e.g. two columns to three moves each old
  column's widgets into the new view's zones: a zone with the same name keeps its widgets, the rest pair
  up in order, and any left over go to the last zone. The move is one draft change with the save.
- **Unplaced content.** Widgets in zones the page does not render (e.g. a Layout's columns stranded
  when view discovery failed) are listed in an "Unplaced content" panel below the zones, editor only, so they can
  be dragged back or removed.
- **Drag and drop.** Each widget's toolbar has a grip handle: drag it (mouse or touch) to reorder within
  a zone or move the widget to any other zone of the same page, including a Layout's columns. A Layout
  takes its columns' content with it; it can't be dropped into its own columns. With the handle focused,
  ArrowUp/ArrowDown move the widget one step; Escape cancels a drag. Moves are drafts like any other edit.
- **Layout zones** (`layout = true`, e.g. a site footer) are edited in the layout's own editor
  (`/wadmin/contentzones/layout/{id}`), with the same drafts, publish, discard and history as a page.
- A page's slots are created the first time its template renders. The editor handles a brand-new page by
  rendering the preview in the background and reloading once.

---

## Render Modes

A widget's views are split by **render mode**. View files are named `{mode}.{variant}.cshtml`
(mode lowercase, e.g. `view.TwoColumnEqual.cshtml`, `adminlist.default.cshtml`). The modes exist so a
site can be styled independently of the admin while the same content still renders correctly inside
the admin. Exactly one mode is active per render, and it is **derived, never chosen** by the widget or
its caller:

| Mode | Active when |
|---|---|
| `View` | A public page, item display mode `Single` (the default) |
| `List` | A public page, item display mode `List` |
| `Admin` | An admin page (request path under `/wadmin`), display mode `Single` |
| `AdminList` | An admin page, display mode `List` |
| `Edit` | The admin zone editor (`ContentZone` renders it with a light Bulma canvas; the editor is a CMS-owned surface, so edit views are plain Bulma markup). Only the zone being in edit mode selects it |

`WidgetViewComponent.GetContextMode` returns `Edit` when the zone's `ContentZone:RenderMode`
ViewData says so; otherwise admin vs. public comes from `AdminPathPrefix.Matches(Request.Path)` and
single vs. list from the item's display mode. Non-zone callers (e.g. the admin navbar's
`RouteNavigation`) get the right mode automatically from the path.

### Display mode: Single vs. List

A widget opts in to list rendering with `[ContentZoneComponent(SupportsList = true)]`. For such a
widget each zone item stores a **display mode** (`WidgetDisplayMode.Single` or `List`) in its metadata
(`WidgetMetadata.DisplayMode`):

- The zone editor's **Add Widget** modal shows a Single/List toggle; the **settings (cog)** dialog
  shows a Display Mode field. Neither appears for widgets without list support.
- Single and List have **different configurators**: tag each config field with the mode(s) it
  applies to, `[FormProperty(DisplayModes = WidgetDisplayMode.List, …)]` (untagged fields apply to
  both). `POST /wadmin/widgets/registry/{name}/form?displayMode=single|list` renders only that mode's
  fields. The zone editor merges the rendered fields over the stored configuration JSON, so switching
  modes keeps the other mode's values.
- The widget branches on `DisplayModeFor(config)` to load one item or a collection, then calls
  `ModeView(config, model)`; the base picks `view`/`list`/`admin`/`adminlist`/`edit` for it.
- Saving `List` for a widget that does not support it is **rejected** by
  `WidgetMetadataJson.Normalize` on every write path (zone API, MCP child saves, content seeds). A
  stored `List` on a widget that later drops support renders as `Single`, and is grandfathered so the
  item stays editable: an update of an item that already stores `List` keeps it, and restoring a
  historical `List` version (via `restore_child_version`) restores it as `Single`.
- `SupportsList` is stored on the widget registration and synced from the attribute on every boot
  by the registration seeder (it is shown read-only in the admin widget screen).

The TestHost's `Faq` widget is the reference example: Single resolves one FAQ from the URL slug or a
configured FAQ (`view.*`), List renders a sorted, limited list (`list.*`).

### Resolution fallback

`WidgetViewResolver.Resolve` applies a per-mode fallback chain. The admin and edit modes **mirror the
public variant name** — there are no separate admin/edit pickers — so a widget shipping `view.Card`
and `admin.Card` renders the matching admin view automatically:

- **View:** `view.{ViewName}` → `view.default` → nothing (the widget renders an empty string).
- **List:** `list.{ListViewName}` → `list.default` → the View chain.
- **Admin:** `admin.{ViewName}` → `admin.default` → the View chain.
- **AdminList:** `adminlist.{ListViewName}` → `adminlist.default` → `admin.{ViewName}` →
  `admin.default` → the List chain (and so the View chain).
- **Edit:** `edit.{ViewName}` (or `edit.{ListViewName}` when the item is in List mode, so a Layout's
  editor shows the same slots as its public variant) → `edit.default` → the generic CMS edit card
  (`_WidgetEditCard.cshtml`, showing the widget's registration info).

Empty or `"default"` always means the mode's default view. View pickers on the config form only list
the views that exist for that mode (a mode with no views renders no picker), so a stored value for a
renamed or missing view is kept selectable rather than silently dropped.

### Per-item metadata (the cog)

Each zone item has a `MetadataJson` column (4000 chars, normalized to `"{}"`) edited through the
zone editor's settings (cog) button: the display mode (list-capable widgets only) plus admin
presentation fields (label, note, CSS class, anchor id). The metadata is deserialized into
`WidgetMetadata` and attached to the configuration at render time, so views can also read
`Configuration.Metadata`. Saving is `PUT /api/contentzones/items/{id}/metadata` (the dialog always
sends the whole document; an empty payload clears it). A new item's metadata (the Add Widget modal's
display mode) travels on `POST /api/contentzones/items` as `metadataJson`. Through the generic
zone-item child save (MCP `create_child`/`update_child`, content seeds) an empty `metadataJson` means
"not supplied" and keeps the existing value. Every write path validates the JSON as a
`WidgetMetadata` (display mode, CSS-class and anchor-id patterns, lengths) via
`WidgetMetadataJson.Normalize` and stores the CMS's re-serialized canonical form, never the caller's
JSON verbatim.

### View naming rules

- Un-prefixed view files (`Default.cshtml`, `Compact.cshtml`) are ignored by discovery. A host override
  must be named `view.default.cshtml` (etc.), or the CMS view renders instead.
- List rendering reads `ListViewName`, never `ViewName`.
- Metadata keys other than the documented ones (e.g. `EditViewName`, `SummaryViewName`, `AdminViewName`)
  are ignored on parse.

### Built-in list-capable widget: Article

`ArticleViewComponent` (in [`WebWayCMS.Articles`](#built-in-widgets)) is a list-capable, routable
widget (`SupportsList = true`):

- **Single** renders the article named by the URL slug when the request matched the item's own
  `{slug}` route, else the configured `ArticleId`, else nothing. A lookup that was attempted and failed
  renders `_NotFound` (the underscore keeps it out of the view picker); the zone editor always renders
  `edit.default`.
- **List** renders the articles of `ArticleListId`, sorted by `SortOrder` (`newest` — publication date,
  falling back to creation date — `oldest`, or `title`) and capped by `MaxItems`. Its cards link to
  `{page}/{slug}` (`ArticleListViewModel.DetailBaseUrl`, computed by the widget; in a draft preview it
  is the *published* page URL, or null — no links — for a never-published page). The List item **owns
  that `{slug}` route** itself and renders the article there (only an article of its own list, else
  `_NotFound`) through a Single-mode copy of its configuration, so the `view.*` views are used. It yields
  (renders nothing) on another item's widget route. A List and a Single Article widget on one page both
  claim `/{page}/{slug}`, so the page publish reports a route collision — use one per page.
- An article (single or listed) is only visible while its article list is visible in the same read
  context. Views: `view.default`, `list.default`, `_NotFound`, and `edit.default` (one edit view for
  both modes; it receives an `ArticleViewModel` or an `ArticleListViewModel`).

### Built-in Log Viewer widget

**`LogViewerViewComponent`** (category **System**, `SupportsList = true`, routable, read-only, for who holds `logs.view`) shows the
database log through `ILogEntryStore` (see [07 → Database logging](architecture/07-cms-bootstrap.md#database-logging)).
The `WebWayCMS.Logging` package ships it and seeds it in List mode on `/wadmin/logs`. **List** renders the entry table (newest first; `?level=` minimum
level, `?from=`/`?to=` UTC times, `?q=` text over message, exception and category; `?skip=` paging; page size from
`PageSize`, default 50, max 200) and owns `entry/{logId:long}`, where it renders that entry (exception and
properties) with the `admin.*` view; **Single** renders only the entry on its own route. Only `admin.*`,
`adminlist.*` and `edit.*` views ship (Logging `Components/LogViewer/`), so it renders nothing on a public page.

### Built-in user-management widgets: Users and User Roles

Two widgets (category **Users**; Users needs `users.manage`, User Roles `roles.manage`) manage accounts from an admin page. The CMS seeds the Users widget
on `/wadmin/users` and the User Roles widget on `/wadmin/roles`. Only `admin.*`, `adminlist.*` and `edit.*` views ship (in `WebWayCMS.UserManagement`), so on a public page
they render nothing, even for an Admin, and they render nothing anywhere for a user without their permission. A host can add
`view.*` views to opt in. Their forms post to `/wadmin/usermanagement/…` (`AdminUserManagementController`). See
[08 → User Management](architecture/08-identity-auth.md#12-user-management-users--user-roles-widgets).

- **`UsersViewComponent`** (`SupportsList = true`, routable):
  - **List** (`adminlist.default`) is the user table: `?role=` / `?status=` filters, `?skip=` paging, page size
    and visible columns from `UsersWidgetConfiguration`, and the Invite form.
  - It **owns `edit/{userId:guid}`** and renders that user's management screen there (`admin.default`, through
    a Single-mode copy of its configuration). It yields on another item's widget route.
  - **Single** shows the route's user, else the configured `UserId`, else nothing.
  - Like Article, a List and a Single on one page would claim the same route.
- **`UserRolesViewComponent`** (no configuration) lists roles with member counts and creates, renames, copies and
  deletes custom roles. With `?role={name}` it shows that role's permission matrix
  ([Area 24](architecture/24-permissions.md#11-permission-screens)). It steps aside on a widget route (e.g. the Users management screen on the same page).

---

## How to Add a New Widget

All files live in **`MySite`**. No changes to the CMS library are needed.

### Step 1 — (Optional) Create a configuration class

**`MySite/ViewComponents/MyWidgetConfiguration.cs`**

Properties decorated with `[FormProperty]` appear as form fields in the admin "Add Widget" modal.
The class derives from `WidgetConfiguration`, which contributes the per-mode view pickers
(`ViewName`, `ListViewName`) — do not declare your own `ViewPicker` properties. Omit this class
entirely if the widget has no configuration (the component then passes `null` to `ModeView`).

```csharp
using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;

namespace MySite.ViewComponents;

public class MyWidgetConfiguration : WidgetConfiguration
{
    [FormProperty(Label = "Heading", EditorType = EditorType.Text, Order = 1)]
    public string Heading { get; set; } = string.Empty;

    [FormProperty(Label = "Show Border", EditorType = EditorType.Checkbox, Order = 2)]
    public bool ShowBorder { get; set; }
}
```

Available `EditorType` values:

| Value | Editor rendered |
|---|---|
| `Text` | Single-line text input |
| `TextArea` | Multi-line textarea |
| `RichText` | Rich text / HTML editor |
| `Number` | Numeric input |
| `Checkbox` | Boolean checkbox |
| `Guid` | GUID input with optional entity picker |
| `Dropdown` | Select from predefined options |
| `Date` | Date picker |
| `DateTime` | Date + time picker |
| `Color` | Color picker |
| `Url` | URL input with validation |
| `Email` | Email input with validation |
| `ViewPicker` | Dropdown of the component's available views for the field's render mode (`RenderMode` on `[FormProperty]`) |
| `PageControllerPicker` | Dropdown populated client-side from the registered page types |
| `Hidden` | Hidden field (included in config, not shown) |

### Step 2 — Create the ViewComponent

**`MySite/ViewComponents/MyWidgetViewComponent.cs`**

```csharp
using Microsoft.AspNetCore.Mvc;
using WebWayCMS.Attributes;
using WebWayCMS.ViewComponents;

namespace MySite.ViewComponents;

[ContentZoneComponent(
    DisplayName = "My Widget",
    Description = "Displays a custom widget.",
    Category = "General",
    ConfigurationType = typeof(MyWidgetConfiguration),
    IconClass = "fa-star",
    Order = 10
)]
public class MyWidgetViewComponent : WidgetViewComponent
{
    public IViewComponentResult Invoke(MyWidgetConfiguration config)
    {
        config ??= new MyWidgetConfiguration();
        return ModeView(config, config);
    }
}
```

The component **must** derive from `WidgetViewComponent` (not plain `ViewComponent`) and return
`ModeView(config, model)` instead of `View(...)`: `ModeView` resolves the active render mode's view
through the `IWidgetViewResolver` (which the base class pulls from `HttpContext.RequestServices` on
first use — no constructor plumbing needed) and falls back to the generic edit card or empty content
per mode. The derived class name drives the component name (`MyWidgetViewComponent` → `MyWidget`),
which must match the `[ContentZoneComponent]` registration and the view directory name. A widget
that can also render a list sets `SupportsList = true`, tags its config fields with
`DisplayModes`, and branches its data loading on `DisplayModeFor(config)` (see
[Display mode](#display-mode-single-vs-list)).

`[ContentZoneComponent]` properties:

| Property | Description |
|---|---|
| `DisplayName` | Label shown in the admin "Add Widget" dropdown |
| `Description` | Help text shown in the admin UI |
| `Category` | Groups widgets in the dropdown (e.g. `"General"`, `"Content"`, `"Navigation"`) |
| `ConfigurationType` | The config class from Step 1; omit if no config is needed |
| `IconClass` | Font Awesome class for the admin UI icon (e.g. `"fa-star"`) |
| `Order` | Sort order within the category; lower values appear first |
| `SupportsList` | The widget can render a list as well as a single item (enables the zone editor's Single/List choice) |

These values are the **seed defaults** written into the widget's registration row the first time the
CMS starts. After that, the row is authoritative — edit the widget at `/wadmin/widgets` rather than
changing the attribute. The exception is `SupportsList`, a code capability that the seeder re-syncs from the attribute on
every boot.

### Step 3 — Create the Razor views

Views are named **`{mode}.{variant}.cshtml`** (mode lowercase). At minimum a public view:

**`MySite/Views/Shared/Components/MyWidget/view.default.cshtml`**

```cshtml
@model MySite.ViewComponents.MyWidgetConfiguration

<div class="my-widget @(Model.ShowBorder ? "bordered" : "")">
    <h2>@Model.Heading</h2>
</div>
```

Additional variants (e.g. `view.Compact.cshtml`) are picked by the `View` picker on the config form.
Optional per-mode files:

- `edit.default.cshtml` (+ variants) — the admin zone editor's rendering. Plain **Bulma** markup on a
  light canvas; without any `edit.*` file the editor shows the generic widget card instead.
- `list.default.cshtml` (+ variants) — list rendering, for an item in List display mode
  (`SupportsList` widgets).
- `admin.*` / `adminlist.*` — the same content rendered on an admin page (admin styling), mirroring
  the `view.*` / `list.*` variant names; without them the admin falls back to the public views.

Un-prefixed files are ignored by view discovery (they are host-internal or pre-render-mode
leftovers). A mode with no views resolves through the fallback chain in
[Render Modes](#render-modes).

### Step 4 — No registration required

At startup the CMS scans `Assembly.GetEntryAssembly()` (i.e. `MySite`) and seeds a
`WidgetRegistrations` row for your widget. No changes to `ServiceCollectionExtensions.cs` or
`Program.cs` are needed, and the widget appears in the "Add Widget" dropdown on the next request.
Widgets in another assembly (a shared widget library) need that assembly added with
`cms.AddApplicationAssembly(...)`, or a [module](architecture/14-host-extensibility.md#modules) in the library that
adds it, as `WebWayCMS.Articles` does.

Two consequences worth knowing:

- **Only the code-owned columns follow the code.** `SupportsList` and the `ConfigurationType` (its full type
  name, and the property definitions built from it) are rewritten on every boot, so renaming or moving a
  configuration class needs nothing else. The admin-edited columns (`DisplayName`, `Category`, `Order`,
  `Description`, `IconClass`, `IsActive`) are set only when the row is first created: edit them at
  `/wadmin/widgets`. A row whose widget is gone is kept (a warning is logged). `WEBWAYCMS_SKIP_DEFAULTWIDGETS=true`
  suppresses the sync.
- **Widgets can be turned off without a deploy.** Clearing `IsActive` on the registration row
  removes the widget from the picker while leaving existing placements intact.

---

## Widget Context and Inherited Fields

A widget can show the content **related to its parent widget**. A parent (e.g. a single-FAQ widget) only renders
a drop zone in its view (and in its `edit.*` view, so the zone is edited in place; see below). A widget dropped
into that zone shows the parent's related content by default — a FAQ Topic widget dropped under a FAQ shows that
FAQ's topics — and any other relation the parent's content has works the same way (an Author widget would show
the FAQ's author). Neither widget needs inheritance code: every `[ContentRelation]` configuration field can be
**inherited from the parent** instead of naming an item.

- A **List** widget (a many field, `IEnumerable<Guid>`) shows **all** the related items.
- A **Single** widget shows the **first** related item, or one picked in its settings.

### The context

As the page renders, a `WidgetContext` (ContentZones) travels down the render tree in ViewData
(`WidgetContext.ViewDataKey`, `ContentZone:WidgetContext`). It is an immutable chain of frames, outermost first:

- **Page** — pushed by the page's outermost `ContentZone`: the page itself (type `pages`) plus the targets of
  its configuration's relations (the page's `config.*` rows, typed by the page controller's configuration type).
- **Zone** — pushed by every `ContentZone` after it resolved its items' bindings: the zone, its slot and its
  items (each widget's siblings, as their stored configuration).
- **Item** — pushed by `WidgetViewComponent.ModeView`: the item, its component, its configuration and its
  **subjects**, i.e. the content it renders: first its runtime subject, then every non-empty configuration
  relation in declaration order.

**The runtime subject is inferred.** In Single display mode, `ModeView` takes the content item the widget's view
model *is* (a `BaseContentViewModel` with a node id) or *holds* in a property (e.g. `FaqDetailViewModel.Faq`). So a
widget that picks its item from the URL — the FAQ on `/inherit/{slug}` — needs no code for its children to follow
that item; the item's content type is looked up when a binding needs it. `ProvideSubject(nodeId, contentType)`
names a runtime subject explicitly instead, for a model the rule doesn't fit. Each push is onto a copy, so a widget
sees exactly its own ancestors. A widget reads them through the protected `WidgetContext` property.

### Bindings

A binding is stored inside the item's `ComponentPropertiesJson` as a sibling key of the field:

```json
{ "TopicIds@inherit": { "type": "faqs", "relation": "TopicIds" } }
{ "TopicId@inherit": { "type": "faqs", "relation": "TopicIds", "item": "5b1e…" } }
{ "FaqId@inherit": { "type": "faqs", "relation": null } }
```

- `type` is the parent's content type; `relation` is one of that type's own relations (one hop,
  "FAQ › Topics"), or `null` for the parent's item itself ("FAQ").
- `item` (single-valued fields only) picks one of the relation's targets instead of the first.
- Configuration deserialization ignores the key; `ContentZoneModel` attaches the parsed bindings as
  `WidgetConfiguration.InheritBindings` (by property name) beside `Metadata` and `ZoneItemNodeId`.
- While a binding is present the field's own id is not stored, and the field is exempt from the `Required`
  checks (`IWidgetRegistry.ValidateConfiguration`'s exempt overload, `IRelationBinder`'s).

### Resolution

`ContentZoneViewComponent` resolves each item's bindings (`IWidgetInheritanceResolver`, Core, registered in
both deployment modes) before rendering it, and writes the ids into the bound properties:

- walk the item and page frames **nearest first** (zone frames hold no subjects); the first frame with a
  subject of the bound type wins — its runtime subject if it has one, else its first configured one;
- `relation` null → the subject itself; otherwise its relation targets, read from the subject's version at the
  current read context (`IContentRelations.GetTargetsAtReadContextAsync`: published, current draft in a
  preview, the captured version in a history snapshot; cached in Published mode);
- a many field takes every target; a single field takes the picked `item` when it is one of them, else the first;
- a nearest matching frame whose relation is empty resolves the field **empty** and stops; no matching frame
  at all also leaves it empty. The widget's own empty state applies.

Resolution needs only relation names, never the admin relation registry, so a rendering-only host resolves
bindings too. The widget loads the targets through its own store, which applies containment visibility.

### In the zone editor

**A container needs an `edit.*` view.** The zone editor renders a widget through its `edit.*` view; without one
it shows the generic edit card, which renders none of the widget's zones, so its children land in the Unplaced
content panel. A widget with a drop zone therefore ships an `edit.{variant}` view that renders the same
`ContentZone` (Layout does; the TestHost's `Faq/edit.WithRelated.cshtml` is the minimal example).

The configuration form places itself in the zone tree (`POST /wadmin/widgets/registry/{name}/form` with `?itemId=`
when editing, `?zoneId=` when adding). `IWidgetInheritOptionsProvider` lists, per relation field, what the item's
**saved** ancestors (current drafts, `IWidgetAncestry`) offer: the parent's item itself when it is the field's
target type, and each of its type's own (non-`config.*`) relations whose target is the field's type. Options are
ordered the item itself, then relations with **many** targets, then single ones; a relation option also lists the
items it resolves to for the parent's configured content (its current draft), so a single field can pick one.

The Entity Picker shows a **Select item / Inherit from parent** toggle with the options, and for a single field
an **Item** choice ("First related item", then the related items). **A widget being added** into a parent's zone
starts every field that has options in inherit mode on the first option, so it shows the related content without
any configuration: a List widget all of it, a Single widget the first item. A top-level item has no ancestors and
gets no toggle.

Writes check only the **shape** (`WidgetInheritBindingJson.NormalizeAsync`, on every zone-item config write: the
zone editor, the item form, MCP, the content seed): the field must be a `[ContentRelation]` property, `type` a
registered content type, `relation` one of its relations to the field's target, and a `null` relation needs the
type itself to be the target. A valid binding is rewritten canonically (a singular type becomes its key; an `item`
is kept only on a single field with a relation); a `null` binding (the form switched back to Select item) is
dropped. Whether an ancestor provides the binding is not checked: an item can be moved, and a missing parent
renders empty.

### Lists and routes

`IsWidgetRouteRequest()` does not count a route owned by one of the widget's **ancestors**: on the parent's own
`{slug}` route the list widgets in its zone keep rendering (they follow that item), while a route owned by any
other widget still makes them step aside.

**Limits:** one hop only; the nearest matching ancestor always wins; only relation fields inherit. In the zone
editor a parent whose item comes only from the URL has none, so its children show their empty state there.

The TestHost's `/inherit` page is the worked example: a Single `Faq` (`view.WithRelated` / `edit.WithRelated`)
renders a `Related` drop zone holding a List `FaqTopic` (all of the FAQ's Topics) and a Single `FaqTopic` (the first
topic's FAQs).

---

## Routable Widgets

A widget can own **routes**: it implements `IRoutableViewComponent` and declares the route patterns
(`CMSRouteDTO`) it wants registered. When a request matches one of those patterns, the CMS dispatches
to the parent page's controller, which renders the page's zones — so the routing widget renders
in the same zone as everything else.

**Read route values only on your own route.** The host maps the CMS with a `{**slug}` catch-all, so
*every* CMS request carries a `slug` route value — on a plain page request it is the page path itself
(`about` on `/about`). A widget that reads `slug` unconditionally will look up the page path. Use the
`WidgetViewComponent` helpers instead:

- `IsOwnWidgetRoute(config)` — the matched route (`HttpContext.Items["CMS:RouteData"]`) is owned by this
  zone item (`OwningContentNodeId == config.ZoneItemNodeId`), so its route values are addressed to it.
- `IsWidgetRouteRequest()` — the matched route is *some* widget route (it carries the `ParentPageNodeId`
  data token `RouteRegistrationService` stamps on widget routes) rather than the page's own route. A list
  widget returns nothing on such a request so the single-item widget that owns the route takes over. A route
  owned by one of the widget's ancestors does not count (see [Widget Context](#lists-and-routes)).

**Language alternates.** On its own route, a routable widget whose route values differ per culture (a translated
slug) reports them so the page head can emit `hreflang` links:
`WidgetRouteAlternates.Set(HttpContext, values)`, where `values` maps a variant culture (`""` = the default) to that
culture's route values (`{ "slug": "mon-article" }`). `PageHeadBuilder` fills each enabled culture's widget row (else
the default row) with the first values its fallback chain reports. The Article widget reports each culture's
published slug. A widget in a page layout's zone renders after the layout's `<cms-page-head>`, so the head resolves it
before it renders through `IRoutableViewComponent.ResolveRouteAlternatesAsync` (the widget looks up its per-culture
route values from the matched route values), falling back to the matched route values for the current culture. A
widget route whose widget still reports nothing gets no alternates.

### The interface

`WebWayCMS.Interfaces.IRoutableViewComponent`:

```csharp
public interface IRoutableViewComponent
{
    string ComponentName { get; }

    Task<IReadOnlyList<CMSRouteDTO>> GenerateRoutesAsync(
        string parentRoute, Guid contentZoneItemNodeId, WidgetDisplayMode displayMode, CancellationToken ct);

    Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>?> ResolveRouteAlternatesAsync(
        Guid contentZoneItemNodeId, IReadOnlyDictionary<string, string> routeValues, CancellationToken ct);
}
```

- `ComponentName` — the widget's ViewComponent name (without the `ViewComponent` suffix).
- `ResolveRouteAlternatesAsync` — optional (defaults to null): the route values per variant culture for the matched
  widget route, computed before the widget renders so a widget in a page layout's zone still gives the page head its
  `hreflang` alternates. `Article` looks up the article by the matched slug and reports its published slugs.
- `GenerateRoutesAsync` — returns the route(s) the widget wants, given the parent page's route
  pattern, the content-zone item node id and the item's **effective display mode**. Set
  `OwningContentNodeId` to the item node id; `OwningContentType` defaults to `"{ComponentName}Widget"`
  when left null. `Pattern` is a **relative** pattern (e.g. `"{slug:regex(^[a-z0-9-]+$)}"` or
  `topics/{topic}`) — the CMS prefixes it with the parent page's route. Put constraints **inline** in the
  pattern: `CMSRouteService` never reads `ConstraintsJson`.
- `displayMode` is computed by `RouteRegistrationService` from the item's stored `MetadataJson`: `List`
  only when the metadata selects it **and** the widget's registration `SupportsList` (a grandfathered
  List on a widget that dropped list support routes as `Single`). A list-capable widget decides what a
  list owns: the TestHost `Faq` registers nothing for `List` (its detail lives in a separate Single
  item), while `Article` registers the same `{slug}` route so a lone list can open its articles. Owning
  `{slug}` means the page answers any matching unknown sub-URL with the widget's not-found state (200)
  rather than a 404. A widget without list support can ignore the parameter.

### Required DI registration

`RouteRegistrationService` collects widgets through `IEnumerable<IRoutableViewComponent>`, so each
routable widget needs two registrations in `Program.cs`:

```csharp
builder.Services.AddScoped<MyRoutableViewComponent>();
builder.Services.AddScoped<IRoutableViewComponent>(sp => sp.GetRequiredService<MyRoutableViewComponent>());
```

The widget-registration seeder still discovers the component from its `[ContentZoneComponent]`
attribute — this registration is *only* what makes routing work.

### Route lifecycle

Route rows follow what is **live**, so when they change depends on the zone:

- **Page zones** (the usual case — a routable widget's routes are prefixed with its page's route): an
  item is a draft until the page is published, so its routes are (re)registered by the **page publish
  cascade** (`PageModel.PublishPageAsync` → `TryRegisterWidgetRoutesAsync` for each item that went live,
  passing the item's `MetadataJson`, with `isActive = false` for a published removal, which deletes the
  owner's routes). Registration sweeps the owner's existing rows first, so switching an item from Single
  to List and publishing removes its route. Saving or deleting a draft never touches the route table.
- **Layout zones** — a page layout has no URL, so widgets in its zones register no widget routes.

A non-routable component simply isn't found in the collection, so `TryRegisterWidgetRoutesAsync`
early-outs and writes no routes.

### Parent-route prefixing

`RegisterWidgetRoutesAsync` prefixes each widget pattern with the parent page's route pattern, then
normalises the result. A `Faq` widget under a page at `/faq-test` therefore produces
`/faq-test/{slug}`.

### Route constraints must be inline

Put constraints in the pattern itself — `Pattern = "{slug:regex(^[a-z0-9-]+$)}"` — not in
`CMSRouteDTO.ConstraintsJson`. Route matching (`CMSRouteService.TryMatchPattern`) parses constraints
out of the pattern text and **never reads `ConstraintsJson`**, so a constraint declared there is
silently unenforced. Supported inline constraints are `int`, `long`, `guid`, `bool` and `regex(...)`.

### Reserved parameter names

Don't name a route parameter `action`, `area`, `controller`, `handler` or `page`. ASP.NET Core reserves
these for endpoint selection (a `page` value sends MVC looking for a Razor Page, and the request 404s),
so `CMSRouteService.UpsertAsync` refuses the route and the page publish reports the error. The TestHost
`FaqTopic` uses `topics/{topic}/page/{pageNumber:int}` for this reason.

### Lowercasing caveat

`NormalizePattern` lowercases the **entire** pattern, including any inline regex constraint. Keep
every literal segment and every inline regex (`regex(...)`) in a widget pattern lowercase, or the
constraint will silently stop matching after normalisation.

### Configuration properties must tolerate `null`

The admin form serializer writes `null` for any empty field. A non-nullable value-type config
property (e.g. `int PageSize`) therefore fails deserialization on an empty input, and the failure
discards the widget's **entire** stored configuration rather than just that value. Declare numeric
properties as nullable (`int?`) and apply the fallback in the widget.

---

## How Zone Resolution Works

The `ContentZoneViewComponent` resolves zones by their owner and slot rather than path strings (a zone's `Owner` relation; its node id is the deterministic `ZoneNodeIds.For(owner, slot)`):

- **Page-scoped zones** look up by (page, slot). If there is none and the user is an admin, the zone is created automatically with its `Owner` relation.
- **Nested zones** (zones rendered inside a zone item, e.g. a Layout widget's columns) look up by (item, slot) using the rendering item's node ID stored in render context (`ViewData["ContentZone:ParentItemId"]`, set by `WidgetViewComponent` from the item's configuration and by the shipped zone views). They belong to the item, so they move with it. A container widget that renders nested zones should derive from `WidgetViewComponent`; a nested zone with no owning item renders nothing.
- **Container widgets declare nothing.** A container's views simply call `@await Component.InvokeAsync("ContentZone", new { zoneName = "Left" })` with fixed names. When an edit changes which view (or configuration) the container renders, the CMS finds the old and new views' zones by rendering both in a discovery mode (the public `view.*`/`list.*` variant; nothing is loaded or shown) and moves the content across. Keep slot names stable between views where content should stay put (e.g. `Main`), and render each zone by name (not `zoneId`/`IsGlobal`) so discovery sees it.
- **Layout zones** (`layout = true`) are owned by the Page Layout, like a page's top-level zones (`Owner` relation,
  slot = zone name).

The `ContentZoneDTO.Name` field now stores a human-readable slot name (e.g. `"Main"`, `"Sidebar"`) rather than an opaque path. Zone identity is determined by its owner and slot, not the name.

---

*For architectural reference — zone resolution algorithm, lazy zone creation, registry internals, nested zones, and component configuration contract — see [docs/architecture/04-content-zone-framework.md](architecture/04-content-zone-framework.md).*

## The Image widget

`ImageViewComponent` (category "Media", in [`WebWayCMS.Media`](#built-in-widgets)) renders an image content item chosen with an entity picker.
Its configuration declares `[ContentRelation("images")] Guid? ImageNodeId` — the id is stored as a
`config.ImageNodeId` relation on the zone item's version, not in the config JSON. The property is
**nullable on purpose**: a non-nullable value type in a widget configuration silently discards the
entire saved configuration when the field is left empty, because the editor writes `null`,
deserialization throws, and the zone model falls back to an empty configuration object. The other
shipped config pickers (Article, Article List, Content Block) work the same way; see doc 17.

See [architecture/16-media-and-images](architecture/16-media-and-images.md).

## The Rich Text widget

`RichTextViewComponent` (category "Content", in the core, Presentation) renders
formatted text entered in the widget itself. Its configuration (`RichTextContentZoneConfiguration`) is one CKEditor
field, `Content` (`EditorType.RichText`, `FormComponent = "RichText"`), stored inline in the zone item's
configuration JSON — unlike Content Block, which references a reusable `contentblocks` item. Every zone-item write
sanitizes the value (`WidgetConfigurationJson.SanitizeAsync`), so `view.default` and `edit.default` emit it with
`@Html.Raw`. The whole configuration is capped at the 4000-character config column (a longer save gets the friendly
length error); use a Content Block for long or reusable content. Blank content renders nothing on public pages and a
"No content." placeholder in the zone editor.
