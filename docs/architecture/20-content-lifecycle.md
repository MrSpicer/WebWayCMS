# Area 20: Content Lifecycle Gate (Guards and Events)

**Namespaces:**
- `WebWayCMS.Data.Services.Lifecycle` — `IContentLifecycle` / `ContentLifecycle` / `PassThroughContentLifecycle`,
  `ContentOperation`, `ContentLifecycleAction`, `ContentLifecycleRequest`, `ContentActor`, `IContentActorContext` /
  `DefaultContentActorContext`, `SystemActorScope`, `IContentLifecycleGuard`, `ContentGuardDecision`,
  `IContentLifecycleHandler`, `ContentLifecycleEvent`, `ContentChange`, `ContentChangeKind`, `IContentChangeRecorder`,
  `ContentLifecycleTransactionInterceptor`
- `WebWayCMS.Services.Permissions` — `PermissionLifecycleGuard` (the CMS's own guard, [Area 24](24-permissions.md))
- `WebWayCMS.Services.ContentWriting` — `ContentWriteServices` (how a `ContentWriteHandler` receives the gate)
- `WebWayCMS.Startup` — `HttpContentActorContext`

**Depends on:** Data (`CmsDbContext`, `ContentStore<T>`), Core (`PermissionLifecycleGuard`)
**Consumed by:** every content write: the admin UI, the zone editor API, MCP, the JSON content seeder, the
registration syncs and zone auto-creation

---

## 1. Overview

Every change to content passes through **one gate**. Before the change, the gate asks every registered
**guard** whether it may happen. After the change has committed, it hands one **event** describing what was
written to every registered **handler**.

```
caller ──► IContentLifecycle.RunAsync(operation, work, denied)
              │
              ├─ guards: IContentLifecycleGuard.CheckAsync(request) — first deny wins → denied(reason)
              │
              ├─ work(ct) — ContentStore writes report each change (IContentChangeRecorder)
              │
              └─ after the outermost commit: IContentLifecycleHandler.HandleAsync(event)
```

The gate is the seam for features that need to refuse or observe content changes: granular permissions,
workflow, scheduled publishing, webhooks, audit logs, search indexing. The CMS ships two guards (the
permission rules and the recycle bin, §4) and one handler, `ContentActivityLifecycleHandler` (admin mode), which records each user's committed
changes for the open editors ([Area 21](21-editing-awareness.md)). The handler changes nothing about a write.

The `InReview` and `Approved` version states are the review actions' (`Submit`, `Approve`, `Reject`): who may take them,
and which types are published only once approved, is [Area 24](24-permissions.md#10-review).

## 2. Actions and Operations

A caller names an action as a `ContentOperation(Action, ContentTypeKey, NodeId?, RootNodeId?)`. The gate adds
the **actor** to it, which makes it a `ContentLifecycleRequest`. `ParentNodeId` names the containment parent the item is put under:
on a create (an article's list, a page's parent, a widget's zone), and on a save, move or restore only when that parent is a new one.

| `ContentLifecycleAction` | Used for |
|---|---|
| `Save` | create or edit (`NodeId` null on a create); a zone item's add, update and remove |
| `Publish` / `Unpublish` | publish or take down; a page's publish also covers its zone items |
| `Restore` | restore a historical version (`NodeId` null when the version is unknown) |
| `Delete` / `DeleteVersion` | delete an item (with its containment cascade) to the recycle bin, or one version for good |
| `RestoreDeleted` / `Purge` | bring a recycle bin entry back, or delete it for good ([17](17-content-relations.md#recycle-bin)); `ContentOperation.RecycleBinEntryId` names the entry |
| `Move` | move a child under another parent, or a zone item to another zone |
| `Reorder` | reorder children: `ContentTypeKey` is the children's type, `NodeId` is the **parent** (e.g. the zone) |
| `Revert` / `Discard` | page-history revert to an entry, or discard unpublished changes (on the page or page layout) |
| `Submit` / `Approve` / `Reject` | review: send the current draft for approval, approve it, or send it back to Draft |

`RootNodeId` names the page or page layout whose zone tree holds a zone item or zone, so a guard can decide
on the page as well as the item.

## 3. Runs: One Check per User Action

`IContentLifecycle.RunAsync<T>(operation, work, denied, ct)` is the only way a write runs:

- If no run is active on the current async flow, the gate asks the guards. A denial returns `denied(reason)`
  without running `work`. A guard that denies without a reason gets `ContentLifecycle.DeniedMessage(action)`
  ("You are not allowed to publish this content.").
- If a run **is** active, the nested call **joins** it, and its writes become part of the outer event. For a user, a
  nested call on another item (or another action) asks the guards **for that item**. A cascade that writes straight to a
  store asks with `CheckItemAsync(operation)` (`ContentLifecycleExtensions`) before each item: the zone items of a page or
  layout publish, everything that goes with a delete, and each zone item a revert or discard changes. **Zones and page route
  items are not asked**: they are part of their page and follow its rights. A refusal throws
  `ContentLifecycleDeniedException`, and the outermost run refuses the whole action with that reason.
  A caller that must tell a refusal from another failure opens a `LifecycleRefusalScope` around the write: the gate reports the reason
  there, whatever the write itself returns (the zone editor's API answers 403 with it). The system's nested
  calls, and a nested call repeating the run's own action on its own item, are not asked again.
- **A user's action is all or nothing.** The outermost run of a user's action opens a transaction (unless one is open
  already) and rolls it back when the work throws or an item was refused, even if the work swallowed the exception. In
  a caller's transaction the refusal is returned, and the caller's failed result rolls it back. A store write that
  needs a transaction of its own joins an open one.
- `RunAsSystemAsync` does the same as the system actor (§5).
- `AuthorizeAsync(operation)` asks the guards without running anything. The admin controller uses it for its
  403s, and MCP uses it for its tool errors.

Every entry point is gated:

- the public writes of `ContentWriteHandler<T>` (an admin handler's delegate to them): save, publish, unpublish, restore, delete, delete version,
  reorder and move;
- `PageModel.PublishPageAsync` / `UnpublishPageAsync` / `PublishZoneItemsAsync`, and
  `PageLayoutModel.PublishLayoutAsync` / `PublishZoneItemsAsync`;
- every write of `ContentZoneService`;
- `PageHistoryService.RevertAsync` / `PageSetService.DiscardUnpublishedChangesAsync`;
- the registration syncs' inserts.

The `ContentWriteHandler` entry points are non-virtual. A model customizes the protected `…CoreAsync` hook behind
each one (`PublishCoreAsync`, `UnpublishCoreAsync`, `RestoreVersionCoreAsync`, `TryDeleteCoreAsync`,
`TryDeleteVersionCoreAsync`, `ReorderRelatedCoreAsync`, `MoveRelatedCoreAsync`, `SaveUpsertCoreAsync`), so
an override can never skip the gate. A model with write entry points of its own wraps them in
`Lifecycle.RunAsync` or `RunGatedAsync`.

### Store hooks

Guards decide who may write. Two narrower contracts (`WebWayCMS.Data.Services.Hooks`) let a feature take part in what
the store does to a version, without the store knowing the feature:

- **`IContentPublishRule.CheckAsync(draft)`** may refuse a publish because of the version itself. A *deferred* refusal
  means it goes live later by itself; the content type's publish reports that as a success with the message.
- **`IContentVersionDeletionHook`**: `RefuseAsync` may refuse a user's delete of one version; `DeletingAsync` stages the
  removal of whatever refers to the versions, committed with the store's own save.

Register an implementation with DI (scoped). They are asked in registration order and the first refusal wins
(`ContentStoreHooks`). The CMS's own are `ScheduledPublishRule` and `PageHistoryVersionHook`.

## 4. Guards

```csharp
public interface IContentLifecycleGuard
{
    Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct = default);
}
```

Guards are scoped. They are resolved from the request's scope when they are asked, so a guard may depend on
services that themselves depend on the gate. They run in registration order, and the first
`ContentGuardDecision.Deny(reason)` wins. The caller shows the reason:

| Caller | How a denial shows |
|---|---|
| Admin UI | 403 |
| "Save and Publish" | keeps the saved draft with `PublishDeniedMessage` |
| MCP tool | a tool error |
| Zone API | `false`, or the reason |
| Seeder | the item is skipped and retried |

**Authorization fails closed.** `AuthorizationLifecycleGuard` is registered in every host. It asks each
`IContentAuthorizationGuard` (same method as a guard, first denial wins). A host that registers none, such as a
rendering-only one, refuses every write whose actor is not the system. A host without the admin that lets users write
registers its own with `cms.AddAuthorizationGuard<T>()`.

**`PermissionLifecycleGuard`** is the admin's authorization guard (admin mode only). It allows the system actor. For everyone
else it asks the permission rules ([Area 24](24-permissions.md#5-writes)) for the content permissions the action needs, on the
item with its creator, draft state and containment parents. A controller or toolset built without the gate (unit tests)
refuses every write.

**`RecycleBinLifecycleGuard`** (every host) refuses every action but `Delete`, `RestoreDeleted` and `Purge` on an item in the
recycle bin, with `InBinMessage`: a binned item cannot be saved, published, moved or have a version restored.

## 5. Actors and System Writes

`IContentActorContext.Current` is a `ContentActor(UserId, Principal, IsSystem)`:

- `HttpContentActorContext` (registered with `TryAdd`) answers with the request's signed-in user. For a
  cookie session or an MCP token's principal, that includes its roles.
- Anonymous when nobody is signed in, e.g. at boot.
- `ContentActor.System` inside `UseSystem()` (`SystemActorScope`, an async-local flag).

The CMS's own writes run as the system. These writes go through the guards and the events like any other:

- the JSON content seeder (`SeedAsync` runs in a system scope);
- the registration syncs' new rows (save, then publish);
- a zone created on first render (`GetOrCreate…SlotAsync`).

Scheduled publishing ([Area 22](22-scheduled-publishing.md)) acts **as the user who set the date**:
`UserActorScope.Begin(principal)` makes `HttpContentActorContext` and `HttpContentUserContext` answer with that
principal outside a request (the system scope still wins), so the guards decide on that user's current roles.

A guard decides whether to allow the system; `PermissionLifecycleGuard` always does.

## 6. Events

```csharp
public interface IContentLifecycleHandler
{
    Task HandleAsync(ContentLifecycleEvent lifecycleEvent, CancellationToken ct = default);
}
```

A `ContentLifecycleEvent(Request, Changes, OccurredUtc, IsGated)` carries the action's request and the
`ContentChange`s it committed. Each change records `NodeId`, `ContentTypeKey`, `VersionId`, `ChangeSetId` and
`Kind`. The kinds are `Created`, `Edited`, `Published`, `Unpublished`, `PublishReverted`, `Restored`,
`Deleted` (moved to the recycle bin), `VersionDeleted`, `Submitted`, `Approved`, `Rejected`, `RestoredFromBin` and
`Purged` (deleted for good). `ContentStore<T>` reports every successful write through
`IContentChangeRecorder`, which is the scope's `ContentLifecycle`.

- **After the commit, never before.** A write inside a transaction counts once the outermost transaction
  commits. `ContentLifecycleTransactionInterceptor` drops it on a rollback or failure. Npgsql has no
  nested transactions. A write outside a transaction counts at once.
- **One event per action**, dispatched when the run ends and only if it wrote something. If a run's
  transaction outlives the run, its writes are reported in a separate event, with the same request, when
  that transaction commits.
- **Handlers run in-process on a fresh DI scope**, in registration order, with `CancellationToken.None`. A
  handler's writes therefore go through the gate as actions of their own. A handler that throws is logged
  (Error) and skipped; it never fails the write that raised the event. Nothing is persisted or retried. A
  handler that must not lose events keeps its own outbox.
- **A write outside any run** still raises an event, with `IsGated: false` and an action derived from the
  change's kind. It also logs a Warning once per content type and kind per process: "Content write outside
  the lifecycle gate: {ContentChangeKind} of {ContentTypeKey} {NodeId}". A new entry point that forgets the
  gate shows up in the log (`/wadmin/logs`, MCP `list_logs`) rather than silently.

## Variants

Every operation names the variant it writes: `ContentOperation.Variant` is the caller's, else the ambient write scope's
(`IContentVariantScope`), so a guard can refuse, and an event handler react to, one language or segment only. Deleting
or unpublishing a translation is its own operation on that variant; deleting the item's last variant is the ordinary
node delete. See [23-content-variants](23-content-variants.md#4-writes).

## 7. Registration

| Registration | Where |
|---|---|
| `ContentLifecycle` (scoped), forwarded as `IContentLifecycle` and `IContentChangeRecorder`; `HttpContentActorContext`; `ContentWriteServices` | `CmsRenderingRegistration` (both modes) |
| `ContentLifecycleTransactionInterceptor` (singleton, an EF interceptor on `CmsDbContext`) | `CmsDatabaseRegistration` |
| `AuthorizationLifecycleGuard` | `CmsRenderingRegistration` (both modes) |
| `PermissionLifecycleGuard`, as an `IContentAuthorizationGuard` | `AdminModule` (admin mode) |
| `ContentActivityLifecycleHandler` (the editors' change feed, [Area 21](21-editing-awareness.md)) | `EditingAwarenessModule` (admin mode) |
| a host's guard / authorization guard / handler | `IWebWayCmsBuilder.AddLifecycleGuard<T>()` / `AddAuthorizationGuard<T>()` / `AddLifecycleHandler<T>()` (scoped, once per type) |

A service built without the gate (unit tests, design time) falls back to
`PassThroughContentLifecycle.Instance`. It allows everything and raises nothing.

`ContentWriteHandler<T>` receives the gate through its one constructor parameter, `ContentWriteServices`. That
parameter holds the change-set scope, the relation binder, the delete service and the lifecycle gate, so a
host model is written `: base(services)`.
