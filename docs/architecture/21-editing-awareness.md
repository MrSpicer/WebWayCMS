# Area 21: Concurrent Editing Awareness

**Namespaces:**
- `WebWayCMS.Data.Models`: `EditorPresenceDTO`, `ContentActivityDTO`, `EditorScreen`, `ContentActivitySource`
- `WebWayCMS.Data.Services.Editing`: `EditingAwarenessOptions`, `IEditorPresenceStore` / `EfEditorPresenceStore`,
  `EditorPresenceBeat`, `IContentActivityStore` / `EfContentActivityStore`, `IEditorSessionContext`,
  `IContentRootResolver` / `ContentRootResolver`, `ContentActivityLifecycleHandler`
- `WebWayCMS.Models.Editing`: `IEditingAwarenessModel` / `EditingAwarenessModel`, `EditingScreen`,
  `EditingBeatRequest`, `EditingStatus`, `EditingPresenceEntry`, `EditingChangeEntry`, `EditingSession`
- `WebWayCMS.Controllers.Admin`: `AdminEditingController`, `AdminEditingScreens`, `EditingActiveRequest`;
  `WebWayCMS.Admin.Partials.EditingAwarenessViewModel`
- `WebWayCMS.Admin.Slots`: `EditingScreenObserver`, `EditingAwarenessSlotViewComponent`
- `WebWayCMS.Startup`: `HttpEditorSessionContext`, `CmsEditingRegistration`; `WebWayCMS.Editing`: `EditingAwarenessPruneService`
- `WebWayCMS.Mcp`: `EditingToolset` (`list_active_editors`, needs `admin.use`)

**Depends on:** the [content lifecycle gate](20-content-lifecycle.md) (the change feed is one of its handlers),
`PageZoneTree` (which page or layout an item belongs to), `IUserAdminService` (display names)
All in the `WebWayCMS.EditingAwareness` package.
**Admin mode only.** A rendering-only host registers none of it.

---

## 1. Overview

Two people editing the same content find out about each other before a save fails. Without this, the only signal
was the save-time version check (`expectedVersionNumber` → `StaleVersionMessage` / 409). The feature is **advisory**:
it never blocks a write, and the version check still decides.

- **Presence:** while an editor screen is open, its page sends a heartbeat. Other people on the same item, or on the
  same page or page layout, see "Jane is also editing this". List rows show "Jane editing".
- **Change notices:** every committed content change by a user is recorded in a change feed. An open screen whose
  content is now behind shows "Bob saved this 2 minutes ago. Reload before saving, or your save will be refused."
  with a **Reload** button. A publish or unpublish by someone else shows an info line instead.

The screens are:

| Screen | `EditorScreen` | Item (`NodeId`) | Root (`RootNodeId`) |
|---|---|---|---|
| Generic edit form `/wadmin/{type}/edit/{id}` | `Form` | the item | its page or layout, for a page, layout or zone item; else none |
| Page zone editor `/wadmin/contentzones/page/{id}` | `PageZones` | the page | the page |
| Layout zone editor `/wadmin/contentzones/layout/{id}` | `LayoutZones` | the layout | the layout |
| Single-zone editor `/wadmin/contentzones/zone-edit/{id}` | `Zone` | the zone | its page or layout |

Every `IAdminCrudHandler` is covered with no per-type code, host types included, because the edit form is generic.
The relation picker modal (`?modal=1`) takes no part.

## 2. Storage

Both kinds of row must be visible to every admin host and survive a restart, so both live in the database behind
store interfaces. The EF defaults are registered with `TryAdd`, so a host may register its own store. They use
portable LINQ only: no provider-specific upsert or bulk delete.

**`EditorPresence`** (`EditorPresenceDTO`) has one row per open editor page:

- `SessionId` (the primary key): random per page load.
- `UserId`, `NodeId`, `RootNodeId`, `ContentTypeKey`, `Screen`, `StartedUtc`, `LastSeenUtc`.

A heartbeat is a find-then-update-or-add. An insert that loses a race with the same session's other request is
retried as an update. A session id that belongs to another user is refused. A row counts as present until
`PresenceExpirySeconds` after its last beat.

**`ContentActivity`** (`ContentActivityDTO`) is the change feed:

- `Id` (an identity column): the editors' **cursor**.
- `NodeId`, `RootNodeId`, `ContentTypeKey`.
- `Action`: the user action. A page publish's zone items carry `Publish`.
- `Kind`: the `ContentChangeKind`.
- `UserId`.
- `EditorSessionId`: the editor page that made the change. Null for MCP, the API and other callers.
- `Via`: `Admin`, `Mcp`, `Api` or `Other`.
- `OccurredUtc`.

Neither table is content, and neither bumps the cache generation stamp (`PublicContentChangeDetector` ignores
them). Their personal data contributor (`EditingAwarenessPersonalDataContributor`)
exports and erases a user's presence and activity rows per tenant database. `EditingAwarenessPruneService` (a `BackgroundService`) runs every `PruneInterval`. It removes presence rows
older than 10 expiries and activity rows older than `ActivityRetention`, in batches. A failing pass is logged and
skipped.

## 3. The Change Feed Handler

`ContentActivityLifecycleHandler` is an `IContentLifecycleHandler`. It runs after the outermost commit, on the
request flow (see [20 → Events](20-content-lifecycle.md#6-events)).

- **Who is recorded.** Writes by the system actor are skipped: the seeder, the registration syncs, and a zone
  created on first render. Without that rule, the preview that creates zones lazily would mark the zone editor
  stale. Anonymous writes are skipped too.
- **One row per change and root.** The root comes from `IContentRootResolver` (`ContentRootResolver`, over
  `PageZoneTree`, from current drafts):

  | Change | Root |
  |---|---|
  | A page or page layout | itself |
  | A zone item | the root or roots of its zone, nested zones followed up |
  | A zone | its root or roots |
  | Anything else | none |

  When nothing resolves, the request's `RootNodeId` is the fallback. The root is resolved here, not taken from the
  request, because a nested write joins the outer action's request. For example, the admin item form's zone writes
  carry `RootNodeId = null`.
- **Session and channel.** These come from `IEditorSessionContext`. The host implementation, `HttpEditorSessionContext`,
  reads the request:
  - Session id: the `X-WebWay-Editor-Session` header (every `WebWayAdmin.request`), else the `__wwEditorSession`
    field of a form the request has already read (`admin.js` adds it to native POST forms). It never reads a body.
  - Channel: `Mcp` when the principal was signed in by the MCP token scheme, `Api` by the general token scheme (`ApiToken`, the
    management API), `Admin` for any other signed-in request.

MCP writes therefore need no extra code. They are recorded with `Via = Mcp` and shown as "… via MCP", those of the
management API with `Via = Api` as "… via the API".

## 4. The Model

`EditingAwarenessModel` (Core) holds every rule:

- **`DescribeScreenAsync(type, node, screen)`** is called by the action that renders the screen, *before* it loads its
  data. It reads the cursor first and resolves the root second. A change that races the load can then only show up
  as a change; it is never missed. `AdminEditingScreens.DescribeAsync` stores the result in ViewData as an
  `EditingAwarenessViewModel`. `EditingScreenObserver`, an [`IAdminScreenObserver`](09-cms-presentation.md#admin-slots),
  calls it for `AdminContentController.Edit`, the failed-save re-render of `EditPost`
  (which keeps the cursor the form posted back in `__wwEditingCursor`), and `ZoneEdit` / `PageZones` / `LayoutZones`.
- **`BeatAsync(user, request)`** answers nothing (null) for an item the user may not view
  ([Area 24 §7](24-permissions.md#7-reads)). Otherwise it:
  1. Records presence.
  2. Lists the other live sessions in the screen's **group**: its item, plus its root. A page's form, its zone
     editor, and the single-zone editors of its zones therefore see each other. Entries are grouped per user and
     screen. The user's own other pages are marked `isSelf`.
  3. Lists the feed rows after the cursor:
     - A form follows its own item only.
     - A zone editor follows its root and the root's whole tree.
     - Only the screen's own variant counts: a change in another language or segment (to the same item or its tree)
       is left out, except a delete of the whole item, which removes every variant.
     - Rows carrying the caller's own `EditorSessionId` are left out, but they still advance the cursor.
  4. Returns the new cursor and the server clock.

  **`makesStale`** is true for `Created`, `Edited`, `Restored`, `PublishReverted`, `Deleted` (moved to the recycle
  bin), `RestoredFromBin` and `Purged`. `Published`,
  `Unpublished`, `VersionDeleted`, `Submitted`, `Approved` and `Rejected` are informational (a review action changes no
  content).
- **`ListActiveForNodesAsync(user, ids)`** serves the list rows, at most 200 ids. An editor counts for its item and for
  its root, so a page row shows the people in its zone editor.
- **`ListActiveAsync(node?)`** serves MCP.

Both lists leave out the items the user may not view (`IContentPermissionFilters.AllowedAsync`).

## 5. Endpoints and Client

`AdminEditingController` (`/wadmin/editing`) needs `admin.use` and uses antiforgery. It answers 404 while
`EditingAwareness:Enabled` is false, and on a rendering-only host (whose MVC parts include the controller, but which
registers no editing model):

| Method | Route | Body | Answer |
|---|---|---|---|
| POST | `heartbeat` | JSON `{ sessionId, contentType, nodeId, rootNodeId?, screen, cursor }` (`screen` by name) | `EditingStatus` (400 incomplete, 409 another user's session) |
| POST | `leave` | form: `__RequestVerificationToken`, `sessionId` (a `sendBeacon`) | 204 |
| POST | `active` | JSON `{ nodeIds: [...] }` | `{ "<nodeId>": [ { name, screen, isSelf, sinceUtc } ] }` |

**Client.** `EditingAwarenessSlotViewComponent` fills three [admin slots](09-cms-presentation.md#admin-slots). It renders `<meta name="editing-awareness" content="{heartbeat}">` when the feature is on
(never in a modal) and loads `editing-awareness.js` (Admin `wwwroot/js`). On an editor screen it also renders the
hidden banner region `#editingAwareness`, whose `data-*` attributes carry the described screen.

- **`admin.js`** gives each page load an editor session id (`WebWayAdmin.editorSessionId()`, from
  `crypto.randomUUID`). It is deliberately not kept in `sessionStorage`, because a duplicated tab copies
  `sessionStorage`. `request()` sends the id as a header, and a capture-phase `submit` listener adds it to every
  local POST form.
- **Editor screens.** The script beats immediately, then every heartbeat. While the tab is hidden it beats every
  2× the heartbeat (at least 30 s), and once more when the tab becomes visible again.
  - It keeps the cursor and the latest stale and info changes, and renders them as Bulma notifications using
    `textContent` only.
  - Relative times are corrected by the server clock and refreshed every 30 s.
  - `pagehide` sends the leave beacon. A bfcache restore beats again.
  - A failed request is logged to the console once, then retried on the next tick.
- **Lists.** Every `_RowMenu` carries `data-editing-node="{id}"`, so any list built from the shared partials gets
  the marker, host lists included. While the tab is visible the script posts the ids to `active` every heartbeat and
  adds or removes a `span.tag.admin-editing-tag` in the row's `td.admin-list-main` (tooltip: names and screens).

Styles are in Presentation `Styles/admin/_editing-awareness.scss`.

## 6. Configuration

Section `"EditingAwareness"` (`EditingAwarenessOptions`, `ValidateOnStart`):

| Key | Default | Range |
|---|---|---|
| `Enabled` | `true` | when false: no meta tag, no script, endpoints 404, no prune service, MCP answers empty |
| `HeartbeatSeconds` | 15 | 5–120 |
| `PresenceExpirySeconds` | 45 | above `HeartbeatSeconds`, at most 600 |
| `ActivityRetention` | 7 days | 1 hour – 90 days |
| `PruneInterval` | 10 minutes | 1 minute – 1 day |

## 7. Limits

- **Advisory only.** Nothing is locked, and a stale save is still refused by the version check.
- **Hidden tabs.** Browsers throttle timers in background tabs. Chrome's intensive throttling can run one only once
  a minute, so a long-hidden editor may drop off other people's lists until it is focused again.
- **Writes outside the gate are not seen.** Direct SQL writes are not recorded. Nor are writes by the system actor.
- **Retention.** An editor left open past `ActivityRetention` may miss changes older than the retention. Its next
  save still meets the version check.
- **The single-zone editor has no own root.** A zone that no page or layout owns has no group beyond itself. There
  are no global zones, so this does not happen in practice.
