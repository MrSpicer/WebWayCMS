# Area 6: Admin CRUD Framework

**Namespaces:**
- `WebWayCMS.Controllers.Admin` — `AdminContentController`, `AdminContentZoneController` (in **`WebWayCMS.Admin`**)
- `WebWayCMS.Controllers.Admin.Handlers` — `IAdminCrudHandler`, `RelatedChild`, `IAdminHandlerRegistry`, `IAdminRegistryHandler`, `AdminSaveResult` (contracts, in **`WebWayCMS.Core`**); `AdminHandlerRegistry` (implementation, in **`WebWayCMS.Admin`**)
- `WebWayCMS.Controllers.Api` — `ContentZoneApiController` (in **`WebWayCMS.Admin`**)

**Depends on:** Content Domain Models (resolves handlers), Content Zone Component Framework (zone controller uses `IWidgetRegistry`), Identity and Permissions (`[RequirePermission]`, the lifecycle gate), Form Generation Metadata (tag helper in views)

> **Versioning (Node/Version model):** the version routes are keyed on `nodeId`, and `IAdminCrudHandler`
> exposes `SupportsPublishing`, `PublishAsync`, `UnpublishAsync` and one-step
> `RestoreVersionAsync`, behind the routes `POST publish|unpublish/{nodeId}`,
> `POST versions/{nodeId}/restore/{id}` and `GET preview/{nodeId}`. See [01-data-tier](01-data-tier.md).
**Consumed by:** The MCP toolsets, through `IContentOperations` (§12). Otherwise a leaf layer

> **Where this lives.** The contracts (`IAdminCrudHandler` and friends) and `AdminCrudModel<T>` stay
> in `WebWayCMS.Core`, so the domain models can implement them without depending on the admin
> assembly. The controllers, Razor views, admin CSS/JS, and the `AdminHandlerRegistry`
> implementation live in `WebWayCMS.Admin` and are only registered when a host calls
> `AddWebWayCmsAdmin`. See [Area 11](11-deployment-modes.md).

---

## 1. Framework Overview

The admin CRUD framework handles all content management HTTP routes through a single `AdminContentController`. New content types do not require new controllers — they register an `IAdminCrudHandler` implementation in DI, and the framework routes automatically apply.

`AdminHandlerRegistry` is the dispatch table: a dictionary keyed on `ContentType` string (case-insensitive), built from all `IAdminCrudHandler` instances in the DI container.

Thirteen handlers ship in the box: `pages`, `contentblocks`, `images`, `articlelists`, `articles`, `contentzones`, `contentzoneitems`, `widgets`, `pagetypes`, `contenttypes`, `routes`, `cmsroutes`, `formcomponents`. All but `cmsroutes` and `formcomponents` edit a **content type** (`IsContentType`, default true): a key registered with a content store, which admin boot validation checks.

### The content type registry

`IContentTypeRegistry` (Data, `Services/ContentTypes`) is the one list of content types, in both modes: every
content store registration (`CmsRenderingRegistration.AddContentStore`, which `IWebWayCmsBuilder.AddContentType`
calls) adds a `ContentTypeDescriptor` (key, CLR type, optional starting names); two sharing a key throw. The boot
sync keeps one versioned **`ContentTypeRegistrations`** row per key (`ContentTypeRegistrationDTO`: code-owned
`ContentTypeKey`/`ClrTypeName`, admin-edited `DisplayName`, `PluralDisplayName`, `Description`, `Category`,
`IconClass`, `Order`; no `IsActive` — a registration is metadata only and never changes whether a type works).
`ContentTypeRegistrationModel` (key `contenttypes`, navbar Advanced → Content Types) edits, publishes
and restores them; create is refused (admin and MCP), and a row whose key is no longer registered is flagged "Orphaned".
A delete is permanent, and the next start registers a type again that the code still has. The **published** registration's names (`IContentTypeRegistrationService`, read once per
request; `ContentTypeRegistrationNames.DisplayNameOr/PluralDisplayNameOr` with the caller's fallback) label the
admin navbar's content items, the children panel heading ("Posts") and its New button ("New Post"), the entity
picker's New/Edit buttons and placeholders ("New Article List", "-- Select Article List --"), MCP
`list_content_types`, and the `/wadmin` **Dashboard** (a seeded page built from five Dashboard widgets, each reading
its own `IDashboardModel` method, Core `Models/Dashboard`; see
[widget-system.md → Dashboard widgets](../widget-system.md#dashboard-widgets)): a stat card per
registered type (`IContentTypeRegistry`, so host and store-only types too) with its registration's plural name,
`IconClass` (blank → `fas fa-cube`) and `Order`, counts from `IContentOverviewService` (total / live / draft only /
changes pending, deleted nodes and items the user may not view left out), a **Content** section that matches the navbar's Content dropdown and a
**System** section for the rest (the Advanced set is one list, `AdminNavigationGroups`, shared with the navbar),
recent changes (of items the user may view) and Create New / Manage links of the Content types, and the routes, users and media
summaries.

**The same registry backs the MCP server.** `WebWayCMS.Mcp`'s toolsets resolve
`IAdminHandlerRegistry` and drive the identical handler methods, so any content type reachable in
the admin UI is automatically reachable over MCP with no per-type tool code. See
[Area 12](12-mcp-server.md).

---

## 2. `IAdminCrudHandler` Full Method Reference

`IAdminCrudHandler` extends `IContentWriteHandler`, which holds everything but the admin screens: the type's key and
names, the upsert view model, saving, publishing, restoring, deleting, containment, variants and version history. The
admin part adds the lists, views, pickers, roles and preview. `AdminCrudModel<T>` implements the first by delegating
to the type's write handler (see [05 §3](05-content-domain-models.md#3-write-handlers-admin-handlers-and-readers)).
The listing shows both together.

```csharp
public interface IAdminCrudHandler
{
    string ContentType { get; }      // URL segment, e.g. "contentblocks"
    string DisplayName { get; }      // Human-readable, e.g. "Content Block"
    bool IsContentType => true;      // false for admin surfaces over other tables (cmsroutes, formcomponents)
    string IndexViewPath { get; }    // Absolute Razor view path for the list view
    string UpsertViewPath { get; }   // Absolute Razor view path for create/edit form

    Task<object> GetIndexViewModelAsync(CancellationToken ct = default);
    Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default);
    Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default);
    object CreateEmptyUpsertViewModel();
    Task<AdminSaveResult> SaveUpsertAsync(object model, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);
    Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default);

    bool HasSecondaryApiList { get; }
    Task<IEnumerable<object>> GetSecondaryApiListAsync(string key, CancellationToken ct = default);

    IAdminRegistryHandler? RegistryHandler { get; }

    bool SupportsPublishing => true;
    bool DeleteRemovesItem => false;   // true for zone items: a delete in a translation removes it there
    bool UsesRecycleBin => false;      // ContentWriteHandler: true (a delete moves to the recycle bin); registries: false
    bool SupportsPreview => false;
    Task<AdminSaveResult> PublishAsync(Guid nodeId, CancellationToken ct = default);
    Task<AdminSaveResult> UnpublishAsync(Guid nodeId, CancellationToken ct = default);
    Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, CancellationToken ct = default);
    // the restore, refused when the item moved past the caller's expected version (default: ignores it)
    Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, int? expectedVersionNumber, CancellationToken ct = default);

    // containment (see §3); defaults: no children, reorder/move not supported
    Task<IReadOnlyList<RelatedChild>> GetRelatedChildrenAsync(string relationName, Guid parentNodeId, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> ReorderRelatedAsync(string relationName, Guid parentNodeId, IReadOnlyList<Guid> orderedNodeIds, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> MoveRelatedAsync(string relationName, Guid childNodeId, Guid targetParentNodeId, int? position, int? expectedVersionNumber, CancellationToken ct = default);

    bool SupportsVersionHistory => false;
    Task<VersionHistoryViewModel?> GetVersionHistoryViewModelAsync(Guid nodeId, CancellationToken ct = default);
    Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default);
    Task<bool> DeleteVersionAsync(Guid id, CancellationToken ct = default);

    // DeleteVersionAsync with the reason a delete was refused; default wraps it with VersionNotDeletedMessage
    Task<(bool Success, string? ErrorMessage)> TryDeleteVersionAsync(Guid id, CancellationToken ct = default);
}
```

`TryDeleteVersionAsync` is what the admin `VersionDelete` action and MCP `delete_version` call; the reason
is shown to the user. A page version that a page-history entry captured is refused
(`PageHistoryVersionHook`, see [store hooks](20-content-lifecycle.md#store-hooks)).

**Semantics:**
- `GetIndexViewModelAsync(IQueryCollection)` — default implementation delegates to the parameterless overload; override to support filtering via query string
- `GetUpsertViewModelAsync(null, ...)` — returns an empty create form; non-null `id` returns the edit form, or `null` if not found (triggers 404)
- `CreateEmptyUpsertViewModel()` — returns a fresh ViewModel instance for `TryUpdateModelAsync` binding; must match the type `SaveUpsertAsync` expects
- `SaveUpsertAsync` — receives the model-bound ViewModel; returns `AdminSaveResult(true)` on success or `AdminSaveResult(false, message, field?)` on failure. In `ContentWriteHandler` it sanitizes rich text, runs `ModelValidator`, then the **relation binder** (`IRelationBinder`: every `[ContentRelation]` target must be a current draft of the declared type, and `Required` ones set — a field error on the property otherwise), before `SaveUpsertCoreAsync`
- `DeleteAsync` / `TryDeleteAsync` — `TryDeleteAsync` (default: `DeleteAsync` with no reason and no count) returns `(Success, ErrorMessage, DeletedDescendants)`. `ContentWriteHandler` implements both through `IContentDeleteService` (the relation engine: containment descendants deepest first and owned targets in one transaction; a `Restrict` reference from outside refuses with "'{title}' is used by n item(s): …", a `Detach` one is removed by saving its referrer) and leaves a model only `DeleteSelfAsync` (its own node). The admin `Delete` action shows the refusal as `TempData["Error"]` and a cascade as `TempData["Success"]`; MCP `delete_content` returns `deletedDescendants` and throws the refusal
- `GetApiListAsync` — returns `[ { id, title } ]` used by GUID entity pickers in admin forms (an optional `path` is shown after the title; pages send it)
- `GetApiListExcludingSubtreeAsync(nodeId)` — the list for a **containment** picker on an existing item's form (`ApiList?excludeSubtreeOf={nodeId}`, sent by `form-components.js` when the picker has `data-exclude-subtree`); a handler may leave out the item and its containment descendants. Default (interface and `AdminCrudModel`): the plain list. `PageAdminHandler` overrides it.
- `HasSecondaryApiList` / `GetSecondaryApiListAsync(key)` — extension for handlers needing multiple named lists (none of the built-in handlers uses it; prefer a separate content type with its own `GetApiListAsync`)
- `GetIndexViewModelAsync(IQueryCollection query)` — a default-implemented overload the controller calls with the request query; a handler overrides it to filter its index — e.g. `ArticleAdminHandler` honours `?list={nodeId}`, `ContentZoneAdminHandler` `?pageId=`/`?zoneId=`

---

## 3. Containment — Children, Reorder, Move

There is no separate child-handler contract: a child is ordinary content of its own type, placed under a
parent by a **containment** relation its upsert view model declares
(`[ContentRelation("<parentKey>", Kind = Containment, Ordered?, ShowInParentAdmin?)]`; see
[17 → Containment](17-content-relations.md)). `IContentWriteHandler` carries three containment members, which
`ContentWriteHandler` implements generically for any declared containment:

- `GetRelatedChildrenAsync(relation, parent)` — the current drafts under the parent as
  `RelatedChild(Id, Title, State, Ordinal)`, by position (`IContentStore.FindCurrentDraftsRelatedAsync`).
- `ReorderRelatedAsync(relation, parent, ordered)` — only for an `Ordered` containment; the list must name
  every child once (`ContentWriteHandler.ReorderSetMessage`); each child that moved gets a new draft with its new
  ordinal ("Position changed"), checked against the version it was read at.
- `MoveRelatedAsync(relation, child, newParent, position?, expectedVersionNumber?)` — saves the child's upsert
  view model with the relation pointing at the new parent (so validation, the binder's **cycle guard** and the
  mapper apply; "Moved"), then, for an ordered relation, reorders the new siblings to put it at `position`.

**Admin surface.** The `Edit` GET builds one `RelationChildrenPanelViewModel` per containment targeting the
type (`ContentRelationRegistry.GetContainmentsTargeting`, skipping `ShowInParentAdmin = false`) and puts them in
`ViewData`; `_LayoutAdmin` renders `Views/AdminShared/_RelationChildren.cshtml` under the form (never in the
picker modal). Each panel lists the children (edit link, state), a **New {child}** link
(`/wadmin/{childType}/create?{RelationName}={parentId}`; the `Create` GET runs `RelationPreselect.Apply`,
which fills any relation property named in the query), and, for an ordered relation the viewer may write, Up/Down
buttons (`relation-children.js`, copied by `CopyViewScripts`) that post the whole order to
`POST /wadmin/{childType}/relations/{relationName}/{parentNodeId}/reorder`.

**Content zone items** are the top-level handler `ContentZoneItemModel` (`contentzoneitems`,
`SupportsPublishing = false`: items go live with their page or page layout; screens in `ContentZoneItemAdminHandler`). Its
`ContentZoneNodeId` is the ordered `Zone` containment, hidden on the form and `ShowInParentAdmin = false` (the
zone editor is their editor). Every write delegates to `ContentZoneModel` / `IContentZoneService`, so page-draft
semantics, page history, slot remap and config sanitize/extract all stay: create places the item last in the
named zone, an update never moves it, delete is a **removal** (an inactive version), `MoveRelatedAsync` is
`IContentZoneService.MoveItemAsync` with the expected version, restore is
`IContentZoneService.RestoreItemVersionAsync` (content, metadata, active state, zone and ordinal; see
[04 → History in the Zone Editor](04-content-zone-framework.md#8b-history-in-the-zone-editor)), and a version a
page-history entry captured cannot be deleted. Its index lists one zone (`?ContentZoneNodeId={zone}`).

---

## 4. `IAdminRegistryHandler`

Optional extension point for handlers that need to expose a registry as JSON endpoints. Three handlers use it: `PageModel` (via `PageRegistryHandler`, over `IPageControllerRegistry`) feeds the admin UI's page-type picker; `ContentZoneModel` (via `ContentZoneRegistryHandler`, over `IWidgetRegistry`) feeds the add-widget picker; and `WidgetRegistrationModel` exposes its own registry view.

```csharp
public interface IAdminRegistryHandler
{
    string? ItemContentType => null; // the type whose items use an entry as their component ("contentzoneitems", "pages")
    Task<IActionResult> GetAllAsync(CancellationToken ct = default);                    // GET /wadmin/{contentType}/registry
    Task<IActionResult> GetPropertiesAsync(string name, CancellationToken ct = default); // GET /wadmin/{contentType}/registry/{name}/properties
    // POST /wadmin/{contentType}/registry/{name}/form; the default answers 404 (no form endpoint)
    Task<IActionResult> GetFormAsync(string name, string? valuesJson, WidgetDisplayMode? displayMode = null,
        IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>? inheritOptions = null,
        bool inheritByDefault = false, CancellationToken ct = default);
}
```

When `ItemContentType` is set, the form endpoint takes `?itemId=` (the item being edited) and leaves out the settings the
user may not view and locks those they may not edit ([Area 24 §8](24-permissions.md#8-components)).

The handlers read their registry through its async getters, so a cold or invalidated registry loads
without blocking a request thread (see [Area 18 → In-memory registries](18-caching.md#in-memory-registries)).

---

## 5. `AdminHandlerRegistry`

```csharp
public class AdminHandlerRegistry : IAdminHandlerRegistry
{
    private readonly Dictionary<string, IAdminCrudHandler> _handlers;
    public AdminHandlerRegistry(IEnumerable<IAdminCrudHandler> handlers) { ... }
    public IAdminCrudHandler? GetHandler(string contentType) => ...;
}
```

Constructed from all `IAdminCrudHandler` instances resolved from DI at the start of each request (scoped). The dictionary is case-insensitive on `ContentType`.

---

## 6. `AdminContentController` Route Map

All routes are prefixed with `/wadmin` and require `admin.use` (`[RequirePermission(KernelPermissions.UseAdmin)]`).

**Top-level CRUD:**

| Method | Route | Action |
|--------|-------|--------|
| GET | `/wadmin/{contentType}` | `Index` — list view |
| GET | `/wadmin/{contentType}/create` | `Create` — empty create form |
| GET | `/wadmin/{contentType}/edit/{id:guid}` | `Edit` — populated edit form |
| POST | `/wadmin/{contentType}/edit/{id:guid?}` | `EditPost` — save (create or update); an optional local `returnUrl` form field is where it redirects. `submitAction=publish` (the form's **Save and Publish**, offered for new and live items alike) then publishes, if the gate allows it: a caller who may not keeps the saved draft with an error flash (`PublishDeniedMessage`, or `ApprovalPendingMessage` for a draft that must be approved first). `submitAction=submit` (**Save and Submit**) then sends the draft for approval (`SubmitDeniedMessage` when refused). The footer is the shared `_UpsertPublishActions` partial (Save as Draft, Save and Submit, Save and Publish, Approve, Reject, Unpublish when live; the review actions as `ContentReviewActions` offers them); each view keeps its own Cancel |
| POST | `/wadmin/{contentType}/delete/{id:guid}` | `Delete` — delete (a page takes its subtree) to the recycle bin, or for good for a type whose `UsesRecycleBin` is false; optional local `returnUrl` |
| POST | `/wadmin/{contentType}/relations/{relationName}/{parentNodeId:guid}/reorder` | `ReorderRelated` — the children panel's reorder (JSON body: `List<Guid>`; 400 with the reason) |

**API endpoints:**

| Method | Route | Action |
|--------|-------|--------|
| GET | `/wadmin/{contentType}/api/list` | `ApiList` — entity picker list; `?excludeSubtreeOf={nodeId}` → `GetApiListExcludingSubtreeAsync` |
| GET | `/wadmin/{contentType}/api/{key}` | `SecondaryApiList` — named secondary list |

**Registry endpoints:**

| Method | Route | Action |
|--------|-------|--------|
| GET | `/wadmin/{contentType}/registry` | `RegistryList` |
| GET | `/wadmin/{contentType}/registry/{name}/properties` | `RegistryProperties` |

**Version history:**

| Method | Route | Action |
|--------|-------|--------|
| GET | `/wadmin/{contentType}/versions/{nodeId:guid}` | `VersionHistory` — optional `returnUrl` (local only) replaces the Back link and is carried through the forms |
| GET | `/wadmin/{contentType}/versions/{nodeId:guid}/edit/{id:guid}` | `VersionRestoreEdit` |
| POST | `/wadmin/{contentType}/versions/{nodeId:guid}/restore/{id:guid}` | `RestoreVersion` — one-step restore (`expectedVersionNumber`, `returnUrl` form fields) |
| POST | `/wadmin/{contentType}/versions/{nodeId:guid}/delete/{id:guid}` | `VersionDelete` — a refusal's reason goes to `TempData["Error"]`; optional `returnUrl` |

**Publishing & preview:**

| Method | Route | Action |
|--------|-------|--------|
| POST | `/wadmin/{contentType}/publish/{nodeId:guid}` | `Publish` — optional `returnUrl` form field: redirects back there when it is a local URL, else to the index. A draft that must be approved first is refused with a flash, not a 403 |
| POST | `/wadmin/{contentType}/review/{nodeId:guid}` | `Review` — `reviewAction` = `submit` / `approve` / `reject` (400 otherwise), optional `reason` (kept in the draft's change note on a reject) and `returnUrl`; 403 when the gate refuses ([Area 24](24-permissions.md#10-review)) |
| POST | `/wadmin/{contentType}/unpublish/{nodeId:guid}` | `Unpublish` — same `returnUrl` handling |
| GET | `/wadmin/{contentType}/preview/{nodeId:guid}` | `Preview` — redirects to `/_preview/{nodeId}` (no cookie; the route transformer marks that request as a draft read) (gated on `SupportsPreview`) |

A child is edited under its own content type (e.g. a zone item at `/wadmin/contentzoneitems/edit/{id}`), see §3.

**Concurrent editing awareness.** The `Edit` GET (outside the modal) and a failed save's re-render describe the form
for [Area 21](21-editing-awareness.md) before the form loads (`AdminEditingScreens.DescribeAsync`, into
`EditingAwarenessViewModel`). `_LayoutAdmin` then renders the banner region that `editing-awareness.js` fills with
"Jane is also editing this" and "Bob saved this … reload before saving". `AdminEditingController`
(`POST /wadmin/editing/heartbeat|leave|active`) serves it. The zone editors below do the same.

An item's permission rules live on `AdminContentPermissionsController` (`GET /wadmin/{contentType}/permissions/{nodeId}`, `POST …/add`
and `…/remove`; `roles.manage` and view on the item), see [Area 24](24-permissions.md#11-permission-screens).

The page-history screens live on their own controller, `AdminPageHistoryController`
(`/wadmin/contentzones/page/{pageNodeId}/history…`) — see
[04 → History in the Zone Editor](04-content-zone-framework.md#8b-history-in-the-zone-editor).

---

## 7. Version History Support

Version history is opt-in per handler. `ContentWriteHandler<T>` sets `SupportsVersionHistory = true` by default; the `IContentWriteHandler` default interface implementation sets it to `false`.

Flow:
1. User visits `/wadmin/{contentType}/versions/{nodeId}`
2. Controller checks `handler.SupportsVersionHistory`; returns 404 if false
3. Calls `GetVersionHistoryViewModelAsync` → renders shared `VersionHistory.cshtml`
4. User clicks "Restore" → `RestoreVersion` restores in **one step** (`RestoreVersionAsync(versionId, expectedVersionNumber)`,
   with the current draft's version number — `VersionHistoryViewModel.CurrentVersionNumber`, or the row's own
   `NodeCurrentVersionNumber` on a combined container timeline — so a concurrent edit is refused); the new
   version is a draft. Restore is hidden on the latest version, like Delete
5. `VersionRestoreEdit` (not linked from the history page) still renders the upsert form pre-filled with a
   historical version via `GetRestoreVersionViewModelAsync`; saving it creates a new version
6. User can delete individual versions via `VersionDelete` → `TryDeleteVersionAsync`

**Restore-edit forms stamp the *current* draft's version number.** The centralized
`ContentWriteHandler.LoadRestoreVersionAsync(historicalId)` helper loads both the historical version and
the node's current draft, and every handler's `GetRestoreVersionViewModelAsync` stamps the returned
ViewModel's `ExpectedVersionNumber` with the **current** draft's `VersionNumber` (never the historical
row's). This is what lets a restore-edit of an *older* version save cleanly instead of failing the
concurrency check with "changed by someone else". `MapRestoreAsync(historicalId, map)` wraps it for a handler
whose form is a `BaseContentViewModel`.

**Base defaults and helpers.** `ContentWriteHandler<T>` and (for the lists) `AdminCrudModel<T>` supply what most content types would otherwise copy:
the version-history members (from `Store` and `ContentType`), `DeleteSelfAsync` (delete the node from `Store`),
`GetApiListAsync` (every current draft as `{ id, title }`, titled by the overridable `PickerTitle`; the picker list),
`GetApiListPageAsync(skip, take)` (one page of it, paged in the database: MCP `list_content`), a virtual
`GetIndexViewModelAsync(IQueryCollection)` (the admin list; defaults to the parameterless overload), and the
protected helpers `LoadUpsertAsync(id, map)` (new form for a null/empty id, else the mapped current draft),
`SaveDraftAsync(dto, form, failureMessage)` (save against the form's expected version and write back the node
id) and `MapRestoreAsync`. `AdminSaveResult.FromWrite` maps a store write result. Override a default only where
the type differs (`PageModel` and `RouteModel` delete more than their node; `RouteModel`'s history goes back to
`/wadmin/cmsroutes`; registrations title pickers by display name). Every save goes through
`SaveUpsertAsync(object)`, the sanitize/validate choke point.

**Shared admin markup.** Index and edit views compose `_AdminPageHeader`, `_EmptyState`, `_RowPublishToggle`,
`_RowMenu` and `_UpsertForm` (see the CLAUDE.md conventions); `AdminContentController` starts every action with
one `Guard(contentType, out handler, supports:)` (404 / 404); what the user may do is asked per action (§10).

---

## 8. `AdminContentZoneController`

Handles the admin inline zone editing views. Delegates to `IContentZoneReader` for zone metadata, **`IContentStore<PageDTO>`** for the page, and **`IContentZoneService`** for the page draft lifecycle. This controller is separate from `AdminContentController` because zone editing uses a specialized UI rather than the standard upsert form.

| Method | Route | Action |
|--------|-------|--------|
| GET | `/wadmin/contentzones/zone-edit/{id:guid}` | `ZoneEdit` — one zone (`~/Views/AdminContentZone/ZoneEdit.cshtml`); a draft read (`PreviewConstants.MarkDraftRequest`), so page-owned items render their current draft and version |
| GET | `/wadmin/contentzones/page/{pageNodeId:guid}` | `PageZones` — the **page zone editor** (`PageZonesEdit.cshtml`); 404 for an unknown page |
| POST | `/wadmin/contentzones/page/{pageNodeId:guid}/discard` | `DiscardPageZones` — `IPageSetService.DiscardUnpublishedChangesAsync` (return to what is live, recorded in page history), then back to the editor |

**Page zone editor.** Opened from a page's title (or its **Edit zones** button) on the Pages list. It lists the page's
owned zones (`IContentZoneReader.GetPageZoneSlotsAsync`, ordered by slot name) and renders each in
the unchanged `ContentZone` editor (`editMode: true`), one box per slot; nested zones inside Layout
widgets are editable inline as usual. Widgets can be dragged (grip handle; mouse or touch) within a zone
and between any of the page's zones, nested columns included, or moved with ArrowUp/ArrowDown on a
focused handle — each move is a draft via `POST /api/contentzones/items/{id}/move` (see
[04 → Moving Items](04-content-zone-framework.md#8a-moving-items-drag-and-drop)). The request sets `PreviewConstants.DraftRequestItemKey`, so
`PreviewAwareReadContext` serves drafts for it alone. Above the zones:

- **Header row** (`_PageZonesActions`, in the page header) — the draft status (Not published / Live, unpublished changes /
  Live, up to date), the *Zones* / *Preview* switch, **Discard changes** (only when zone drafts are pending; confirm first),
  **Publish** (only when there is something to publish) and a ⋯ menu: what modules add (`AdminSlot.PageEditorActions`),
  **Edit layout** and **Unpublish**. Publish and Unpublish post to the `AdminContentController` actions with `returnUrl` =
  the editor. The crumbs lead to the page's form and to the list.
- **Versions** — the item's languages as tabs under the header, then its segments as pills, each with its state
  (see [23 §11](23-content-variants.md#11-admin-variant-switcher)). A language tab stays in the editor.
- **Preview** is an iframe of `/wadmin/pages/preview/{id}` (redirects
  to `/_preview/{id}`, which alone reads drafts — the live site is unaffected), reloaded each time it opens. The choice is kept
  in the URL hash (`#preview`) so the reload after every zone edit keeps it.
- **Empty page** — slots are created lazily by the page template, so with none yet the editor loads the
  preview in the background and reloads once (sessionStorage guard) to show the slots it created.

Behaviour lives in `Views/AdminContentZone/PageZonesEdit.js` (copied to `wwwroot/js/page-zones-edit.js`
at build; vanilla JS, no inline script).

---

## 8a. Recycle bin page

`/wadmin/recycle-bin` is a seeded `GenericAdminPage` (Admin's `admin-pages.contentseed.json`, under the Dashboard) holding
the **Recycle Bin** widget (`RecycleBinViewComponent`, `adminlist.default.cshtml`; `PageSize` 25, at most 200). It lists
the site's entries the user may restore or purge ([24 §7](24-permissions.md#7-reads)), newest first: title, type, items,
deleted when and by whom, with a type filter and paging. Its actions post to `AdminRecycleBinController`
(`/wadmin/recyclebin`):

| Method | Route | Action |
|---|---|---|
| POST | `/wadmin/recyclebin/{entryId:guid}/restore` | `Restore` — the flash says what came back, or the slug notice. When the parent is gone it returns to the list with `?restore={entryId}`, which shows a parent picker (`IRecycleBinService.GetRestoreOptionsAsync`) and, when the containment is not `Required`, **Top level**; posted again with `parentNodeId` or `toTopLevel` |
| POST | `/wadmin/recyclebin/{entryId:guid}/purge` | `Purge` — delete for good (the shared delete modal confirms) |
| POST | `/wadmin/recyclebin/empty` | `Empty` — needs `recyclebin.empty`; the flash says how many went and how many stayed |

Every action takes an optional local `returnUrl`; the gate decides restore and purge ([17 §5](17-content-relations.md#recycle-bin)).

## 9. Inline Edit API (`ContentZoneApiController`)

JSON-only API for the inline zone edit mode. Authenticated but not form-POST (no antiforgery on JSON endpoints, relies on `[Authorize]` and CORS).

| Method | Route | Description |
|--------|-------|-------------|
| GET | `/api/contentzones/items/{itemId}` | Get a single zone item by ID |
| POST | `/api/contentzones/items` | Add a new zone item (JSON body: `{ zoneId, componentName, componentPropertiesJson }`) |
| DELETE | `/api/contentzones/items/{itemId}` | Remove a zone item |

This differs from admin CRUD routes: it accepts and returns JSON, no model binding to ViewModels, and no redirect-after-post.

Adding or removing an item also calls `IRouteRegistrationService.TryRegisterWidgetRoutesAsync`, so a routable widget (one implementing `IRoutableViewComponent`, e.g. `Article`) keeps its routes in step; items in a page layout's zones register none, items in a page's zones register their sub-routes beneath the page's URL when the page is published. See [Area 3](03-page-routing.md#10-irouteregistrationservice-and-routable-widgets).

---

## 10. Authorization

- Every admin controller requires the named permission `admin.use` (`[RequirePermission(KernelPermissions.UseAdmin)]`); a
  screen for one module's data requires that module's permission instead (`users.manage` for user management)
- Every write action asks the content lifecycle gate (`IContentLifecycle.AuthorizeAsync`) whether the user may do that
  action on the item, which the permission rules decide ([Area 24](24-permissions.md) §5); a refusal is `Forbid()` (403).
  Without a gate (unit tests) every write is refused
- "New …" on a children panel, in the reference picker, in a list's page header (`AdminPageHeaderModel.NewContentType`) and
  empty state (`EmptyStateModel.CreateContentType`) shows only to who may create the target type (`ContentCreateAccess`);
  the create form itself answers 403 to anyone else
- Reads ([Area 24](24-permissions.md) §6–7): a signed-in user's GET requests list, page and count only the items they may
  view (`ContentReadFilterMiddleware`); an item's form, version history and historical version answer 404 for an item they
  may not view; a type that is not content (CMS routes, form components) needs `content.view` on the type (403). A row's
  Publish/Unpublish toggle and Delete show only to who holds that permission on the item (`AdminRowRights`)
- Fields (`IContentFieldAccess`): a field the user may not view is left out of the form and keeps its stored value when the
  form is saved; one they may view but not edit renders locked

---

## Variants

Handlers are variant-aware through `ContentWriteHandler`; a type needs no code for translations.

- **Culture-neutral screens.** `IAdminCrudHandler.IsCultureNeutral` (default `false`) is `true` for registry screens
  (`widgets`, `pagetypes`, `contenttypes`, `formcomponents`, `cmsroutes`, `contentzones`): they ignore the selected
  culture and show no per-item language UI (the navbar and its language dropdown still follow the selection).
- **Variant operations.** `CreateVariantAsync`, `DeleteVariantAsync` and `GetVariantsAsync` back the variant switcher,
  the status strip and MCP `create_variant`/`delete_variant`/`get_content_state`.
- **Lists fall back.** In a non-default language a list shows each item's best draft in the culture's fallback chain.
  A row with no version there is dimmed, tagged "Not translated" and offers **Translate** (the edit form with its
  Start-from picker), with no publish toggle or delete. Reordering children is offered only in the default language.
- **Shared fields.** In a translation, the edit form shows `[Invariant]` fields read-only, with a link to edit them
  in the default language (`FormFieldsTagHelper.LockedPropertiesViewDataKey`).

See [23-content-variants](23-content-variants.md#11-admin-variant-switcher).

## 11. Registering a New Content Type

1. Create the write handler extending `ContentWriteHandler<TDto>` (see [Area 5](05-content-domain-models.md)).
   Its constructor takes one `ContentWriteServices` and passes it to the base (`: base(services)`), and it
   implements `DeleteSelfAsync` (delete this one node; the base `DeleteAsync` adds the relation cascade).
   The base's public writes run through the [content lifecycle gate](20-content-lifecycle.md); customize one
   through its protected `…CoreAsync` hook.
   A link to other content is a `[ContentRelation]` property on the upsert view model, not a column. Then create the admin handler extending `AdminCrudModel<TDto>`, built from that write handler.
2. Register in DI — in `Program.cs` or a custom extension method:
   ```csharp
   services.AddContentWriteHandler<MyThingModel>();     // both modes
   services.AddAdminCrudHandler<MyThingAdminHandler>(); // admin mode only
   ```
3. Create Razor views at the paths returned by `IndexViewPath` and `UpsertViewPath` (follow the
   list page pattern below for the index view)
4. Register its content store with the same key (`cms.AddContentType<TDto>("mythings")` in a host); admin
   boot refuses a content-type handler whose key has no store or no write handler. The type then gets a content type registration.
5. The routes appear automatically; no controller changes required

### List page pattern

**Paging.** The content lists (Pages, Articles, Article Lists, Content Blocks, Images, Zones, Zone Items, Page
Layouts, Routes) show one page at a time: the handler reads `?skip=`/`?take=` with `ListPaging.FromQuery` (Core
`Models/Shared`; 50 by default, at most 200), loads that page from the store's paged reads
(`GetCurrentDraftsPageAsync`, …), and puts a `ListPaging` on its index view model. The view renders
`<partial name="_ListPager" model="Model.Paging" />` under the table (Admin `Views/Shared`: "Showing a–b of N",
Previous/Next links that keep the other query values such as `?list=`; nothing when one page holds everything) and
shows its empty state only when `Paging.Total` is 0. The Pages list pages its **root pages**, each with its whole
subtree of child pages (`PageModel.GetAdminPageIndexAsync`); `GetPageIndexAsync` stays the whole tree for site
navigation. Zone Items is newest first (by position when filtered to a zone), grouped by owner within the page. The
registries (widgets, page types, content types, form components) and `cmsroutes` are not paged.

Every admin list (Pages, Content Blocks, Images, Zones, Articles, Routes, the registries) uses one row layout,
styled by `WebWayCMS.Accounts/Styles/admin/_admin-list.scss` (compiled into `admin.css`):

- **Title cell** (`td.admin-list-main`): the title is an `a.admin-list-title` linking to the item's main editing
  screen (a page → its zone editor, a zone → the zone editor, an article list → the Articles page filtered to it, everything else → Edit).
  Secondary text goes in `span.admin-list-sub` (add `admin-list-path` for monospace paths).
- **Status**: `<partial name="_StatusBadge" model="(isPublished, hasPendingChanges)" />` renders
  Draft / Live / Live · Changes pending.
- **Actions** (`div.admin-row-actions` in the last cell, header `th.admin-actions-col`): the frequent actions stay
  visible — **View ↗** where the item has a public URL (live pages, literal non-reserved routes), exactly one of
  **Publish** (draft or pending changes) / **Unpublish** (live, nothing pending) for publishable types, and the type's
  primary button (**Edit zones** for pages, **Edit zone** for zones, **Articles** for article lists, **Edit** otherwise).
  `_RowMenu` carries `data-editing-node="{id}"`, which `editing-awareness.js` uses to add a "Jane editing" tag to the
  title cell while someone has the item (or, for a page, its zone editor) open ([Area 21](21-editing-awareness.md)).
  Then a `⋯` Bulma `dropdown is-right admin-row-menu` with a `[data-row-menu-trigger]` button holds the rest (Preview,
  Settings, Version history, Permissions for a user holding `roles.manage`, …), with Delete (`data-delete-trigger`) — and, for a page with pending changes, Unpublish —
  after a `dropdown-divider`. For a handler whose `UsesRecycleBin` is true, Delete reads **Move to recycle bin** and
  carries `data-delete-bin`, so the shared delete modal says the item can be restored from the recycle bin. `admin.js` wires every row menu: one open at
  a time, outside click / Escape to close, arrow keys between items, and an upward flip near the viewport bottom.
- Wrap the table in `div.table-container.admin-list-container` (overflow visible so menus aren't clipped) with
  `table.admin-list-table`; mark secondary columns `is-hidden-mobile`. Below 769px rows stack (title, then
  status + actions).

## 12. Content Operations

`IContentOperations` (Core, `Services/ContentOperations/`; registered with the admin) is what a caller without the admin's
screens does with content: list, read, create, change, publish, translate, move, restore, delete, and the recycle bin. The MCP
content tools are thin calls to it. It is generic over the content type, drives the same `IAdminCrudHandler`s as the
admin screens, and knows neither HTTP nor MCP. It adds what the handlers leave to their caller:

- **The variant is always explicit.** A `ContentOperationCaller` names the user, culture and segment, and every operation opens
  that variant's scope, the default one included. The admin's language cookie never decides where a write goes.
- **Reads are narrowed** to what the caller may view (`IContentPermissionFilters.Use()`), whatever middleware ran. An item or
  version they may not view is "not found", and form fields they may not view are emptied and named in `HiddenFields`.
- **The early permission check asks the write's own question.** A zone item's names its zone and component
  (`IContentWriteHandler.CreateTargetOf`), so a rule on a zone decides who adds widgets there; a page's names its page type.
- **A write stays on the item it names.** Fields that name another item (`nodeId`, or `id` on a form without one) are `Invalid`, on a
  create any item. `ContentWriteHandler` answers "not found" to a delete, publish, unpublish or review of an item of another content type.
- **A refusal is a result, not an exception.** `ContentOperationResult<T>` holds a value or a `ContentOperationError` with a
  message, the field it is about, and a kind:

| `ContentFailureKind` | When |
|---|---|
| `NotFound` | an unknown type, item or version, or one the caller may not view |
| `Forbidden` | the lifecycle gate or a field rule refuses |
| `Invalid` | an unknown field, a validation or relation error, an unknown culture or segment |
| `Stale` | the item changed since the version the caller expected |
| `Refused` | the item's state does not allow it: still referenced, needs approval, in the recycle bin, the latest version |
| `NotSupported` | the type has no publishing, versions, registry or such a relation |

`AdminSaveResult.FailureKind` carries the reason from the write handler that knows it, so nothing is worked out from a message. A
handler of your own returns `AdminSaveResult.Denied`, `NotFound`, `NotSupported` or `FieldDenied` where one fits; a failure without
a kind counts as `Invalid`.

---

*See also:* [docs/content-system.md](../content-system.md) for the full walkthrough.
