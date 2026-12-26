# Area 1: Data Tier

**Namespaces:**
- `WebWayCMS.Data.Models`
- `WebWayCMS.Data.DbContexts`
- `WebWayCMS.Data.EntityConfiguration` (one `IEntityTypeConfiguration<T>` per entity)
- `WebWayCMS.Data.Services`
- `WebWayCMS.Data.DesignTime` (an `IDesignTimeDbContextFactory<T>` per context with migrations, for the EF tooling)
- `WebWayCMS.Data.Migrations` (auto-generated, do not edit)

**Depends on:** PostgreSQL/Npgsql, EF Core 10, ASP.NET Identity (`AccountsDbContext`)
**Consumed by:** Content Domain Models, Admin CRUD Framework, CMS Bootstrap, Routing, Tests

---

## 1. The Contexts

All tables live in one PostgreSQL database connected via `DefaultConnection`. At runtime three contexts use it:

| Context | Tables |
|---|---|
| `CmsDbContext` (content) | nodes, versions, relations, sites, routes, registrations, the key ring, and the tables of every installed content module and the host |
| `AccountsDbContext` (an `IdentityDbContext`; users are `IdentityUser`, roles `IdentityRole`) | the ASP.NET Identity tables, `UserProfiles`, and what modules hang off a user (`ApiTokens`) |
| `LoggingDbContext` | `LogEntries` |

**Content is one context on purpose.** `ContentStore<T>` writes a node, its version, its relations and its type's row in
one save and one transaction, and reads join them. A module or host adds its tables to that model with an
`ICmsModelExtension`. **Accounts and the log are separate** because no content table refers to them: content names a user
by id only. `UserManager` and `UserAdminService` share the scoped `AccountsDbContext`, so a user and their profile are
created in one transaction.

`CmsDbContext` declares **no `DbSet<>` properties for content**.

Entities are discovered through `IEntityTypeConfiguration<T>` classes in
`WebWayCMS.Data/Data/EntityConfiguration/` and reached at runtime through `context.Set<T>()`. Adding a
content type means adding a configuration class, not editing the context.

The shared helper in `ContentModelConfiguration` is `ConfigureContentLink<T>()`, an
`EntityTypeBuilder<T>` extension that wires the 1:1 shared-primary-key relationship every
`IVersionedContent` type needs:

```csharp
entity.HasKey(e => e.VersionId);
entity.HasOne(e => e.Version)
      .WithOne()
      .HasForeignKey<T>(e => e.VersionId)
      .OnDelete(DeleteBehavior.Cascade);
entity.Navigation(e => e.Version).AutoInclude();
```

---

## 2. `ContentNode` / `ContentVersion` / `ChangeSet` — identity split from version

Identity and version are **split**. A logical content item is one `ContentNode`; its mutable,
per-version data lives on one or more `ContentVersion` rows. Content types **compose** a
`ContentVersion` rather than inheriting — each implements `IVersionedContent` and is linked to its
version row by a shared-primary-key 1:1 relationship (`VersionId` is both PK and FK, and equals
`Version.Id`).

```csharp
public interface IVersionedContent
{
    Guid VersionId { get; set; }
    ContentVersion Version { get; set; }
}
```

### `ContentNode` — one row per logical item, never versioned

```csharp
public record ContentNode
{
    public Guid Id { get; set; }              // stable identity
    public string ContentTypeKey { get; set; } // "pages", "articles", "contentzones", ...
    // no parent column: parentage is a containment relation on the version (a page's parent page, an
    // article's list, a zone item's zone), so it is versioned like any other field
    public Guid SiteId { get; set; }           // the node's site (FK → Sites); set at create, never by a save
    public DateTime CreatedUtc { get; set; }
    public Guid? CreatedBy { get; set; }
    public bool IsDeleted { get; set; }        // in the recycle bin (see below); every read skips it
    public bool IsArchived { get; set; }
    public bool IsHidden { get; set; }
}
```

Every cross-entity foreign key points at `ContentNode.Id` (never at a version row). `SiteId` and
`IsArchived` are fixed when the node is created (a save carries only `IsHidden`). Reads of nodes,
versions and content rows are scoped to the current site by the `Site` query filter (see
[Area 19: Sites](19-sites.md)).

### `ContentVersion` — one row per version, per variant

```csharp
public enum ContentVersionState { Draft = 0, InReview = 1, Approved = 2, Published = 3, Archived = 4 }

public record ContentVersion
{
    public Guid Id { get; set; }
    public Guid NodeId { get; set; }
    public ContentNode Node { get; set; } = null!;
    public int VersionNumber { get; set; }

    // Variant axes — NON-NULLABLE with "" sentinels (see PostgreSQL note below)
    public string Culture { get; set; } = string.Empty;   // "" = invariant
    public string Segment { get; set; } = string.Empty;   // "" = default

    public ContentVersionState State { get; set; }
    public bool IsCurrentDraft { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;

    public Guid? CreatedBy { get; set; }
    public DateTime CreatedUtc { get; set; }
    public Guid? PublishedBy { get; set; }
    public DateTime? PublishedUtc { get; set; }
    public DateTime? PublishStartUtc { get; set; }   // scheduled publish (see 22-scheduled-publishing)
    public DateTime? PublishEndUtc { get; set; }

    public string? ChangeNote { get; set; }
    public Guid ChangeSetId { get; set; }
    public List<CustomField> CustomFields { get; set; } = new();  // JSONB
    public Guid? RecycleBinEntryId { get; set; }   // a binned translation's versions (FK → RecycleBinEntries, SetNull)
}
```

**Why `Culture`/`Segment` are non-nullable `""` sentinels:** PostgreSQL treats NULLs as distinct in a
unique index (`NULLS DISTINCT` is the default), so two invariant rows with `Culture = NULL` would not
collide and the invariant indexes below would silently fail to enforce anything.

### `ChangeSet` — groups versions written by one operation

```csharp
public enum ChangeSetKind { Save = 0, Publish = 1, Unpublish = 2, Restore = 3, Delete = 4, Discard = 5 }

public record ChangeSet
{
    public Guid Id { get; set; }
    public DateTime CreatedUtc { get; set; }
    public Guid? CreatedBy { get; set; }
    public ChangeSetKind Kind { get; set; }
    public Guid? RootNodeId { get; set; }
    public string? Note { get; set; }
}
```

`IChangeSetScope` provides ambient scoping: `ContentWriteHandler.SaveUpsertAsync` (and publish/restore)
opens a scope; every `IContentStore<T>` write inside stamps `ChangeSetId = scope.Current`. A version's
`ChangeSetId` records only the **last** operation that wrote it (a publish restamps it), so it is not a
history of a page set: that is recorded explicitly as page-set snapshots (below).

**Change notes.** Every version carries a `ChangeNote` saying what wrote it. The note is the ambient
`IChangeSetScope.UseChangeNote(note)` when one is open (it nests and restores the previous note, and opens
no change set), else the store's default — "Created", "Edited", or "Restored from version n". It is never
copied from the version the save started from.

### `PageSetSnapshot` — page-set history

One row per change to a page set: a page version plus every **active** zone item version in the page's
zone tree (nested zones included), as `PageSetSnapshotItem` rows (`ItemNodeId`, `ItemVersionId`,
denormalized `ZoneNodeId`/`Ordinal`), with `Kind`, `Note` and `StateHash` (a content hash, no version ids).
Tables `PageSetSnapshots` / `PageSetSnapshotItems` (items cascade with their snapshot; there are no foreign keys to
`ContentNodes`/`ContentVersions`, see [Migrations](#migrations)). Written by `PageHistoryRecorder`, one of the
`IPageSetChangeHandler`s: page, page layout and zone writes report to `IPageSetRecorder`, which tells every handler and
knows none of them. With no handler registered, nothing is recorded and the writes are unchanged.

- **Draft** entries (`DraftChangedAsync`: the page's current draft + the active current drafts, descending
  only through active containers) after every page save/restore (`PageModel`), every zone item
  add/edit/settings/remove/move/reorder/restore (`ContentZoneService`, once per write after it committed,
  for every page or page layout whose tree holds the zone — `PageZoneTree.GetPagesForZoneAsync`),
  and every revert/discard.
- **Published** entries (`PublishedAsync`: the published page
  + the active published items) after `PageModel.PublishPageAsync` and `PublishZoneItemsAsync`.
- An entry whose `StateHash` equals the latest one (Draft: latest of either kind; Published: latest
  Published) is skipped. A failed write is logged and never fails the change.

The zone-tree queries (walk up, walk down, live/draft tree items, content-aware pending) live in
`PageZoneTree`, shared by `ContentZoneService`, `PageSetService` and the recorder so none depends on
another.

- **Versions are immutable** (every save mints one), so an entry always shows exactly what it captured.
- **Deletes.** A user deleting a single captured page or item version is refused by the handlers
  (`TryDeleteVersionAsync`, asking `PageHistoryVersionHook`, an [`IContentVersionDeletionHook`](20-content-lifecycle.md#store-hooks)) — with an entry
  per change that covers most versions. Any hard delete inside the store (`DeleteAsync`,
  `DeleteVersionAsync` — page delete, zone delete) removes **whole** snapshots that reference the deleted
  versions first.
- **Revert** (`IPageHistoryService.RevertAsync`, over `IPageSetService.RestoreAsync`): one transaction, one `Restore` change set rooted at the
  page. The page and each captured item get the captured content and placement as **new drafts** (items
  already content-equal are skipped); every other item in the tree becomes an inactive draft (never
  deleted), moved past the zone's last ordinal if it would share a captured one. Guarded by a draft
  **state token** (`PageSetEquality.StateToken` over the current drafts' version numbers and content) and
  refused with `StaleStateMessage` when the page changed since. Metadata is normalized through a
  Core-supplied `RestorableMetadata` delegate (List→Single grandfathering). The revert is recorded as a
  Draft entry.
- **Discard** (`IPageSetService.DiscardUnpublishedChangesAsync`, which needs no history, the page editor's "Discard changes"):
  the revert mechanics with what is live as the target — edited items get their live content and placement
  back, never-live items (or live as removed) become inactive drafts, the page returns to its published
  fields. In a translation, a widget whose own draft has no counterpart in the target (it was live there only
  through its fallback, e.g. a default widget edited in `fr`) gets the fallback's live content, placement and
  active state instead of being taken off the page; a revert to an entry from before it was translated does the
  same. Nothing is deleted, it is recorded, so it can be undone; refused (`NotPublishedMessage`) when the
  page is not published.
- **Pending changes** (`GetPagesWithUnpublishedChangesAsync`) compare by content: the page draft vs. the
  live page, plus `PageZoneTree.GetPagesWithPendingZoneChangesAsync` (a current draft that differs from its
  published row, or an active one never live). Drafts equal to what is live are not pending.
- **Comparison** is by content (`PageSetEquality`), never by version id, so a restored identical copy
  reads as unchanged.

### The two state invariants

- **Exactly one `IsCurrentDraft = true` per (NodeId, Culture, Segment), always.**
- **At most one `State = Published` per (NodeId, Culture, Segment).**

A version can be both — that is the steady state for published content with no pending edit, and it
makes both reads a single-row index seek:

| Operation | Effect |
|---|---|
| Create | v0: `Draft`, `IsCurrentDraft = true` |
| Publish (no separate draft) | v0: `Published`, `IsCurrentDraft = true` |
| Edit a published item | v1: `Draft`, `IsCurrentDraft = true`; v0: `Published`, `IsCurrentDraft = false` |
| Publish v1 | v1: `Published`, `IsCurrentDraft = true`; v0: `Archived`, `IsCurrentDraft = false` |
| Unpublish (no separate draft) | published row → `Draft` (stays `IsCurrentDraft`) |
| Unpublish (separate draft exists) | published row → `Archived`; draft untouched |

These are enforced **in code** by `ContentStore<T>` as the primary mechanism (so the unit-test suite,
which runs on the EF InMemory provider, still validates them) and **by filtered unique indexes** as the
DB backstop:

- `UX_ContentVersion_PublishedVariant` — unique on `(NodeId, Culture, Segment)` where `"State" = 3`
- `UX_ContentVersion_DraftVariant` — unique on `(NodeId, Culture, Segment)` where `"IsCurrentDraft"`
- `UX_ContentVersion_Number` — unique on `(NodeId, Culture, Segment, VersionNumber)`

> **Testing caveat:** the InMemory provider enforces neither filtered unique indexes nor check
> constraints and ignores transactions, so the indexes themselves can only be verified against real
> PostgreSQL (via `./scripts/StartIntegrationHost.sh`), not unit tests. See the note in
> `tests/WebWayCMS.Data.Tests/TestContexts.cs`.

### `RecycleBinEntryDTO` / `RecycleBinEntryNodeDTO` — the recycle bin

One `RecycleBinEntries` row per delete (site, the item's node, content type and title, `Culture`/`Segment` for a binned
translation, `DeletedUtc`, `DeletedBy`), with one `RecycleBinEntryNodes` row per member node and its depth below the item
(the purge order). The members' nodes carry `IsDeleted`; a translation's versions carry `RecycleBinEntryId`. The entry
names nodes without a foreign key (a version's `RecycleBinEntryId` has one), so a member purged on its own (a module's purge) leaves no broken key. Both tables
are site-scoped by the `Site` query filter. `IRecycleBinStore` (`RecycleBinStore`) moves, lists, restores and removes
entries; `IRecycleBinWriter` (implemented by `ContentStore<T>`) is the per-type part (restore a binned item's versions as
drafts, purge a translation's versions). Semantics: [17 §5](17-content-relations.md#recycle-bin).

### `CustomField`

```csharp
public record CustomField
{
    public string FieldName { get; set; }
    public string TypeName { get; set; }
    public string Value { get; set; }
}
```

### `ContentRelation` — content-to-content links, owned by the source version

```csharp
public enum RelationKind { Containment = 0, Reference = 1, Owned = 2 }

public record ContentRelation
{
    public Guid Id { get; set; }
    public Guid SourceVersionId { get; set; }   // FK → ContentVersions (Cascade)
    public Guid TargetNodeId { get; set; }      // a node, never a version; deliberately no DB FK
    public RelationKind Kind { get; set; }
    public string Name { get; set; }            // the declaring property, e.g. "ArticleListId" (max 128)
    public int Ordinal { get; set; }            // position within (SourceVersionId, Name)
    public string Qualifier { get; set; }       // "" unless the relation needs one (max 256)
}
```

Table `ContentRelations`, indexed on `(SourceVersionId, Name)` and `(TargetNodeId, Name)`. Rows hang off
`ContentVersion.Relations` (auto-included), so a relation change mints a version and is a draft until
publish, and restore / page revert / discard / snapshot reads cover relations with no extra code. `Kind` is
stored on the row so containment visibility works on a rendering-only host (no declarations there).
`TargetNodeId` has no FK: a historical version may keep pointing at a deleted node, and resolves to nothing.

**Writing.** A caller never edits `Relations` directly. It records `ContentVersion.RelationWrites` (not
mapped) through `ContentVersionRelations` — `SetRelation(name, target, kind, qualifier)`,
`SetRelations(name, targets, kind)`, `ReplaceAllRelationsFrom(rows)` — which replace the dictionary rather
than mutate it, so a `with` copy never shares writes with its original. Reads use `TargetOf(name)`,
`TargetsOf(name)` and `EffectiveRelations()` (stored rows with pending writes laid over them by name).
`ContentStore` builds each new version's rows from a **baseline** (edit: the current draft's rows; restore:
the historical version's rows; create: none) and replaces only the written names, so a save that never
mentions a relation (e.g. a mapper-built DTO of a type without that property) keeps it.

**Cross-type queries** (`IContentRelations`, registered in both modes): `GetLiveReferrersAsync(target, kind?)`,
`GetLiveChildrenAsync(parent)`, `GetLiveOwnedTargetsAsync(source)`, `GetNodesAsync(ids)` and
`GetCurrentDraftTargetAsync(source, name)` (the current draft's first target of a relation; the relation
binder walks it for the containment cycle guard; in a translation it reads the first variant of the write
variant's fallback chain that has a draft, with the default-owned rows from the default draft). "Live" means a
source's current draft or published version; historical rows are ignored (they are what the delete policy
must not trip over).

**Containment visibility** (`ContainmentVisibility`, scoped, shared by every store in a request): in
Published mode a row is dropped when any node up its containment chain has no published version (a cycle
fails closed); Draft skips the filter; a Snapshot read treats governed nodes as visible. Each node's answer
is memoized for the request, one query per level.

---

## 3. Built-in DTOs

Each implements `IVersionedContent` (`VersionId` + `Version`). Type-specific fields:

### `PageDTO`
- `ControllerName` — the selected page controller (page type), persisted here so Publish can write the route
- `ViewName` — optional Razor view override
- `ConfigurationJson` — JSON page config (type determined by the controller's `ConfigurationType`)

A page's URL lives on its `CMSRouteDTO`; routes are written on **Publish** (never Save).

### `ArticleListDTO`
Parent container for articles. No type-specific fields.

### `ArticleDTO`
`Body`, `AuthorName`, `Summary`. Its article list is the `ArticleListId` **containment relation** on the
version (`ContentRelations`), not a column.

### `ContentBlockDTO`
`Content` (the reusable block body).

### `CMSRouteDTO` — **not versioned**
Plain entity, no `IVersionedContent`, no version history (matching `CMSRouteModel.SupportsVersionHistory => false` and the hard-delete-replace behaviour):
- `Id` — plain `Guid`
- `Pattern` — normalized URL pattern (unique index)
- `NavigationName` — human-readable link text for navigation widgets (nullable, max
  `CMSRouteDTO.NavigationNameMaxLength` = 256, which the EF configuration and the upsert view model both
  read). Seeded from the page title on the **first** publish only; after that whatever is on the existing
  row is carried forward verbatim — including a blank, which is how an admin takes a page out of the
  widgets. `RouteNavigationViewComponent` omits routes that have none, and drops rows whose culture is outside
  the request's chain
- `DefaultsJson`, `ConstraintsJson`, `DataTokensJson` — route metadata (`DataTokens` stores a widget route's `ParentPageNodeId`)
- `Order`, `OwningContentNodeId`, `OwningContentType`, `IsReserved`

Routes are written by Publish, never by Save, so a draft slug change does not touch the route table
until published.

### `WidgetRegistrationDTO` / `PageControllerRegistrationDTO`
Registration records (seeded at startup), each `IVersionedContent` with an `IsActive` type field and a
published/draft `Version.State`.

### `FormComponentRegistrationDTO`
Registration records (seeded at startup). **Not versioned** — a plain row keyed by `Id` with an
`IsActive` type field. Seeded and re-synced in place by `CmsFormComponentSeeder`, and edited in place
via `/wadmin/formcomponents`.

### `ContentSeedRecordDTO` — **not versioned**
The JSON content-seed ledger. **Not versioned** — a plain row keyed by `SiteId` and `SeedId` (the stable Guid a
JSON item carries) mapping it to the CMS-generated `NodeId` it produced, plus the `ContentHash`
applied last time. Written by `JsonContentSeeder` and read back on every boot to decide whether an
item is unchanged (skip) or must be re-applied. See [Area 15](15-content-seeding.md).

### `ContentZoneDTO`
`Name`, `Description`. **There is no `Items` collection** — which item *versions* belong to a zone
depends on the read context, so items are resolved through `IContentZoneService.GetItemsAsync(zoneNodeId)`.

### `ContentZoneItemDTO`
- `ComponentName`, `ComponentPropertiesJson`, `MetadataJson`, `IsActive`
- `ContentZoneNodeId` / `Ordinal` — **in-memory accessors** (ignored by EF) over the version's `Zone`
  relation: the item sits in a zone through an ordered containment owned by its version, with its position
  in the row's `Ordinal`. Queries use `ZoneRelations.InZone` / `InZones` / `ZoneOf` / `ZoneOrdinal`; writes use
  `ZoneRelations.Place` / `Placed`.

### Zone ownership
A page's or a container item's zone names its owner through an **`Owner` containment** on the zone's own
version (`Qualifier` = slot); every zone has one (an ownerless zone from an older database takes no new items and is counted in a boot warning). `PageZoneTree.ZoneOwners()` reads the current drafts'
rows as `OwnedZone` records (`ZoneNodeId`, `SlotName`, `ParentPageNodeId` XOR `ParentItemNodeId`; an owner
whose node is a `contentzoneitems` node is an item, any other — a page, a page layout, or a vanished one — the root). A nested
zone is owned by the zone *item* that renders it (e.g. a Layout widget), so it moves with the item. An owned
zone's node id is `ZoneNodeIds.For(ownerNodeId, slot)` (RFC 4122 v5, the slot hashed as given), so the
`ContentNodes` primary key enforces one zone per (owner, slot). A zone has
exactly one owner.

---

## 4. Tables and Entity Configurations

`CmsDbContext` covers the Identity tables plus the content tables. Each CMS entity has exactly one
sealed configuration class in `WebWayCMS.Data/Data/EntityConfiguration/`:

| Configuration class | Table |
|---|---|
| *(inherited from `IdentityDbContext`)* | `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetRoleClaims`, `AspNetUserLogins`, `AspNetUserTokens` |
| `ContentNodeEntityConfiguration` | `ContentNodes` |
| `ContentVersionEntityConfiguration` | `ContentVersions` |
| `ContentRelationEntityConfiguration` | `ContentRelations` |
| `ChangeSetEntityConfiguration` | `ChangeSets` |
| `PageSetSnapshotEntityConfiguration` / `PageSetSnapshotItemEntityConfiguration` | `PageSetSnapshots` / `PageSetSnapshotItems` |
| `ArticleDTOEntityConfiguration` | `Articles` |
| `ArticleListDTOEntityConfiguration` | `ArticleLists` |
| `ContentBlockDTOEntityConfiguration` | `ContentBlocks` |
| `ContentZoneDTOEntityConfiguration` | `ContentZones` |
| `ContentZoneItemDTOEntityConfiguration` | `ContentZoneItems` |
| `PageDTOEntityConfiguration` | `Pages` |
| `CMSRouteDTOEntityConfiguration` | `CMSRoutes` |
| `WidgetRegistrationDTOEntityConfiguration` | `WidgetRegistrations` |
| `PageControllerRegistrationDTOEntityConfiguration` | `PageControllerRegistrations` |
| `FormComponentRegistrationDTOEntityConfiguration` | `FormComponentRegistrations` |
| `ContentSeedRecordDTOEntityConfiguration` | `ContentSeedRecords` |
| `CacheGenerationDTOEntityConfiguration` | `CacheGenerations` |

### Migrations

Each module migrates its own tables, with its own migrations, context and history table. `CmsDbContext` has none: a
**migrations-only** context per module (`CmsExtensionDbContext<TSelf>`, or `AccountsExtensionDbContext<TSelf>` for tables
with a foreign key to a user) sees the whole model and migrates only the tables it owns.

| Context | History table | Tables |
|---|---|---|
| `KernelMigrationsDbContext` | `__EFMigrationsHistory_Kernel` | everything below that no other row names |
| `AccountsDbContext` | `__EFMigrationsHistory_Accounts` | `AspNet*`, `UserProfiles` |
| `ApiTokensMigrationsDbContext` | `__EFMigrationsHistory_Mcp` | `ApiTokens` |
| `MediaMigrationsDbContext` | `__EFMigrationsHistory_Media` | `Images`, `MediaBlobs`, `MediaBlobBytes` |
| `ArticlesMigrationsDbContext` | `__EFMigrationsHistory_Articles` | `Articles`, `ArticleLists` |
| `ContentBlocksMigrationsDbContext` | `__EFMigrationsHistory_ContentBlocks` | `ContentBlocks` |
| `PageHistoryMigrationsDbContext` | `__EFMigrationsHistory_PageHistory` | `PageSetSnapshots`, `PageSetSnapshotItems` |
| `EditingAwarenessMigrationsDbContext` | `__EFMigrationsHistory_EditingAwareness` | `EditorPresence`, `ContentActivity` |
| `LoggingDbContext` | `__EFMigrationsHistory_Logging` | `LogEntries` |

A schema change is a new, additive migration on the context that owns the table:

```bash
dotnet ef migrations add <Name> -p WebWayCMS.Data/WebWayCMS.Data.csproj -s WebWayCMS.Data/WebWayCMS.Data.csproj -c KernelMigrationsDbContext -o Migrations/Kernel
```

It preserves existing data and bumps `<Version>` in `Directory.Build.props` by 0.0.1. Existing migrations are never edited
or regenerated. `MigrationContextTests` fails when a context's model and its migrations differ, and when a table has no
owner or two.

A module's table may have a foreign key to a kernel table, never the other way round. A foreign key that would block
deleting content (`Restrict`) is not allowed either: on a host that no longer installs the module its rows stay, and the
key would keep the content they name from being deleted. Guard it in code instead
([store hooks](20-content-lifecycle.md#store-hooks)).

---

## 5. `IContentStore<T>` — the single write/read engine

`ContentStore<T>` is the single generic engine for every content type's reads and writes, zones
included. It is registered once per content type with its `contentTypeKey`,
and is read-context aware.

**Reads (read-context aware — the public rendering path):**

| Method | Behaviour |
|---|---|
| `GetAsync(nodeId)` | The single row selected by the read context for that node |
| `GetAllAsync()` | One row per node, at the read context |
| `GetBySlugAsync(slug)` | Row at the read context matching the slug |
| `FindAsync(predicate)` | Rows matching an arbitrary predicate, newest first |
| `FindRelatedAsync(name, targetNodeId)` | Rows whose read-context version has relation `name` to the target, by that relation's `Ordinal`, then newest first |

Every read in this table also applies **containment visibility** (an item whose containment parent is not
visible in the read context is dropped; a single-row read returns null). Published-mode reads run
read-through under `IContentReadCache` (a generation-prefixed, tag-evicted `HybridCache` — see
[18-caching](18-caching.md)); draft/admin/snapshot reads never do.

Read-context version selection lives in exactly one place, `ContentQueryExtensions.AtReadContext(ctx)`. The
admin-side filters (the default variant, its current drafts, its published versions) are
`VersionQueryExtensions.DefaultVariant()` / `CurrentDrafts()` / `Published()`, for content rows and for
`ContentVersion` rows alike; services compose them instead of spelling out the culture/segment conditions:

```csharp
q.Where(e => e.Version.Culture == ctx.Culture
          && e.Version.Segment == ctx.Segment
          && !e.Version.Node.IsDeleted
          && (ctx.Mode == ContentReadMode.Draft
                 ? e.Version.IsCurrentDraft
                 : e.Version.State == ContentVersionState.Published));
```

Both branches are single-row index seeks against the filtered unique indexes. Reads never filter on
`PublishStartUtc`/`PublishEndUtc`: scheduled publishing changes the version states at those times instead (see
[22-scheduled-publishing](22-scheduled-publishing.md)), and a publish whose end has already passed is refused
(`ScheduledPublishRule.ExpiredEndDateMessage`).

A third mode, `ContentReadMode.Snapshot`, renders a page-history entry: when the context carries a
`ContentReadSnapshot(GovernedNodeIds, VersionIds)` (the `IContentReadContext.Snapshot` default member;
null everywhere but an admin page-history preview), a governed node reads only a version in
`VersionIds` — or nothing, which is how an item added after the entry is hidden — and every other node
reads `Published` **along the request's variant chain** (an entry captured in a translation renders its
untranslated layout, widgets and related content through their fallback's published version, exactly as the
live culture-prefixed URL does). `IPageSetSnapshotSource.GetReadSnapshotAsync` governs the page plus every
item that has sat in its zone tree. Snapshot mode without a snapshot falls back to `Published`.

**Reads (version-explicit / admin):**

| Method | Behaviour |
|---|---|
| `GetVersionAsync(versionId)` | Exact version row; null for one in the recycle bin |
| `GetAllVersionsAsync(nodeId)` | All versions newest-first, none for an item in the recycle bin |
| `GetCurrentDraftAsync(nodeId)` | The `IsCurrentDraft` row (invariant variant) — **excludes `Node.IsDeleted`** (matching `AtReadContext`), so soft-deleted items never leak into admin lists |
| `GetCurrentDraftBySlugAsync(slug)` | The `IsCurrentDraft` row by slug (invariant variant, `IsDeleted` excluded); returns null for blank slugs |
| `GetAllCurrentDraftsAsync()` | Every current-draft row (pickers) — **excludes `Node.IsDeleted`** |
| `GetCurrentDraftsPageAsync(skip, take)` | One page of the current drafts, newest first, as a `ContentPage<T>` (`Items`, `Total`, `Skip`, `Take`): counted and paged in the database. The admin lists and MCP `list_content` use it. `ContentPaging.Normalize` clamps the page (skip ≥ 0; take 1–200, default 50). Like every list, chain and count of the store, it holds only the items the user may view while reads are filtered ([Area 24 §7](24-permissions.md#7-reads)); a read by id is never filtered |
| `FindCurrentDraftsRelatedPageAsync(name, target, skip, take)` / `FindCurrentDraftsWithoutRelationPageAsync(name, skip, take)` | The paged forms of the two reads below (an article list's articles; root pages) |
| `FindCurrentDraftsRelatedToAnyAsync(name, targets)` | Current drafts related by `name` to any of `targets`, newest first (one tree level: the admin Pages list loads a page of root pages' subtrees with it) |
| `FindCurrentDraftsAsync(predicate)` / `FindCurrentDraftsRelatedAsync(name, targetNodeId)` | Current drafts by predicate / by relation (ordinal, then newest) — the relation form is the sibling query behind the page slug-collision check (`PageModel.ParentRelation`) |
| `FindCurrentDraftsWithoutRelationAsync(name)` | Current drafts with no relation `name`, newest first (root pages: no parent) |
| `CountCurrentDraftsByAsync(keySelector)` / `CountCurrentDraftsByRelationAsync(name)` | Current-draft counts by key / by relation target |
| `GetPublishedNodeIdsAsync()` | The set of node ids that have a `Published` version at the default variant — **excludes `Node.IsDeleted`** — the "has a published version" signal used by the page nav |

**Writes** (return `ContentWriteResult(bool Success, string? ErrorMessage, Guid VersionId)`):

| Method | Behaviour |
|---|---|
| `SaveDraftAsync(entity, expectedVersionNumber)` | New node ⇒ v0 draft. Existing ⇒ **always** mints `VersionNumber+1` as the new current draft and clears the previous one's `IsCurrentDraft` (published or not) — no version is ever rewritten, so every save is restorable. A tracked incoming entity is detached before it is re-keyed. `VersionNumber` comes from `MAX` on the DB, never the client. `expectedVersionNumber` (a hidden form field) is compared against the current draft's number; mismatch returns the friendly stale-version message. The new version's change note is the ambient one, else "Created"/"Edited". |
| `PublishAsync(nodeId)` | Promotes the current draft to `Published`; archives any prior published version. |
| `UnpublishAsync(nodeId)` | Published current → `Draft`; or, with a separate draft, archives the published row and leaves the draft. |
| `RestoreAsync(versionId)` | Clones the historical type-table row + `ContentVersion` (and its relations) into a new draft at the DTO level (no ViewModel round-trip, so no field is dropped). |
| `DeleteAsync(nodeId, softDelete)` | Soft ⇒ `Node.IsDeleted = true` (the recycle bin marks its members through `IRecycleBinStore` instead); hard ⇒ removes type rows, versions (their relation rows cascade), and node, and every page-history snapshot that captured one of those versions. This deletes one node only; the relation cascade (children, owned targets, references) is `ContentDeleteService`'s job, one layer up. |
| `DeleteVersionAsync(versionId)` | Removes a single version row + its type row — **but refuses a version in the recycle bin, the highest-numbered version** for the node (matching the admin UI, which hides Delete on the latest version; a node's single version is its max) **and any version whose `State` is `Published`** — that version is what is live, and deleting it would silently unpublish content while route projections keep resolving; unpublish first, then the row deletes as an ordinary Archived version. Snapshots that captured the version go with it (user-initiated deletes of captured versions are refused earlier, by the handlers). |

**Concurrency:** the unique index `UX_ContentVersion_Number` is the backstop; `ContentStore<T>` catches
`DbUpdateException` and maps it to the same stale-version message, so a true race degrades to the
friendly error rather than corruption. On a failed `SaveDraftAsync`/`RestoreAsync`, the abandoned
demotion (the old version row, captured before the swap) and insert are detached from the scoped context (after the transaction's rollback) so no
later `SaveChanges` in the same request replays them. In both, the demotion and the minted version are written
as two `SaveChanges` calls inside one transaction — the filtered `UX_ContentVersion_DraftVariant`
index is checked per-statement and EF Core does not order INSERTs before UPDATEs within one
`SaveChanges` — and the transaction is skipped when the caller already opened one (Npgsql has no
nested transactions). `PublishAsync` works the same way: archiving the prior published version and
promoting the draft are two `SaveChanges` calls (the filtered `UX_ContentVersion_PublishedVariant` index is
checked per-statement) inside one transaction, joining a caller's, so a failure between them never leaves the
node with nothing live; a `DbUpdateException` (e.g. a concurrent publish) rolls back, detaches the state flips
and returns the stale-version message. `UnpublishAsync` writes each case in a single `SaveChanges`.

`ICmsTransaction` (`CmsTransaction`) is the shared helper for other multi-save writes: `RunAsync` commits when the
work returns `true`, `RunWithResultAsync` when it returns `(Success: true, …)`; otherwise (or on an exception) it
rolls back and clears the scoped change tracker. Both join a transaction a caller already opened (the caller then
commits or rolls back). `ContentZoneService` runs its reorder/move/remap and global-zone creation through it.

**Slug generation:** `SlugNormalizer.Normalize` (in `WebWayCMS.Data/Slugs/`) is the single source of truth
for slug shape, called from both `ContentStore<T>.NormalizeSlug` (the write path) and `PageModel`'s
slug-collision checks (the comparison path), so the two always agree on what a slug looks like. It
**slugifies** rather than URL-encodes — lowercase, whitespace/punctuation collapsed to single hyphens,
nothing outside `[a-z0-9-]` — whether the slug is supplied explicitly or derived from the title.
Accented Latin is folded to ASCII via `NormalizationForm.FormD` (`Café Ünïcode` → `cafe-unicode`);
characters with no decomposition (`ø`, `ł`, `ß`) fall through to a hyphen. When slugification yields
nothing but the source was not blank (a purely non-Latin or punctuation-only title), it falls back to
`Uri.EscapeDataString(source)`, so a `日本語ページ` page keeps a routable percent-encoded slug instead of an
unpublishable empty one. `Normalize` is idempotent — normalizing an already-clean slug returns it
unchanged — which is the property that lets the same call sit safely on both the write and comparison
paths.

Because the output is already URL-safe, the encode-on-write / `WebUtility.UrlDecode`-on-read round-trip
is a no-op for newly written slugs. The route pattern is derived on publish by `UrlDecode`ing the stored
slug (so a non-Latin slug stored percent-encoded resolves to a raw route that matches ASP.NET's decoded
incoming path — `日本語ページ` serves at `/日本語ページ`, which is what the server sees for either the raw or
percent-encoded request).

---

## 6. `ICMSRouteService` and the registration services

`CMSRouteService` wraps plain `CMSRouteDTO` rows and `ICMSRouteRegistry` (a 60s cached list of active
routes, invalidated on every write and on every cross-host generation bump — see
[18-caching](18-caching.md)).

| Method | Behaviour |
|---|---|
| `MatchRouteAsync(path)` | Normalizes the path, matches the request culture chain in one pass (literal pattern first, then culture rank, then `Order`; rows outside the chain ignored), skips `IsReserved`, returns the first pattern match + route values |
| `GetActiveRoutesAsync()` / `GetAllRoutesAsync()` | All routes ordered by `Order` then `Pattern.Length` |
| `GetByOwningContentAsync(nodeId)` | Routes owned by a content node |
| `GetByIdAsync(id)` | Exact row |
| `IsPatternAvailableAsync(pattern, excludeNodeId?, excludeRouteId?, ct?, excludeRouteNodeId?)` | `true` if no route occupies that pattern in the write culture or an overlapping fallback culture (optional exclusions for edit-in-place and same route item; NULL-owner rows are handled explicitly, not dropped by SQL three-valued logic) |
| `UpsertAsync(route)` | Keys the replace on `(OwningContentNodeId, Pattern)`; returns `(bool Success, string? ErrorMessage, CMSRouteDTO? Route)` — a foreign owner on the same pattern is a collision (failure), never a silent steal |
| `DeleteAsync(id)` / `DeleteByOwningContentAsync(nodeId)` | Hard-delete route(s) |
| `DeleteByNodesAsync(nodeIds)` | Hard-deletes every route a node owns or a route item names, for a move to the recycle bin (a restore leaves the item unpublished; its publish adds them again) |

Three registration services back the registries (form components are unversioned and expose a full
CRUD surface — `UpsertAsync`/`DeleteAsync` — alongside the reads):

| Service | Filter |
|---|---|
| `IWidgetRegistrationService` / `IPageControllerRegistrationService` | `IsActive && Version.State == Published && !Version.Node.IsDeleted`, ordered by Category → Order → DisplayName |
| `IFormComponentRegistrationService` | `IsActive` (unversioned row), ordered by Category → Order → DisplayName |

---

## 7. `IContentZoneService`

`ContentZoneService` handles owned zones (slots), item resolution, and item writes (zones and items are
versioned through `IContentStore<T>`). Zone and item **reads** are read-context aware.

**Draft rule.** Items in a zone that belongs to a page — directly, or through nested zones
(`GetParentPageNodeForZoneAsync` resolves to a page) — are **drafts until the page is published**:
`AddItemAsync`, `UpdateItemAsync` and `ReorderItemsAsync` save drafts without publishing, and
`RemoveItemAsync` saves an `IsActive=false` version — never a delete, published or not, so the item's
history stays and a restore or page revert brings it back (a removed container keeps its nested items,
hidden). A page layout is a root like a page (its zones' items are drafts until it publishes); `AddItemAsync`
refuses an ownerless zone (`OwnerlessZoneMessage`). Each write sets the versions' change notes and records one page
history entry for every page whose tree holds the zone (see `PageSetSnapshot`). The rule lives in the service, so it applies to every caller (zone editor API,
admin child CRUD, MCP).

**Page draft lifecycle:**

| Method | Behaviour |
|---|---|
| `GetZoneTreeNodeIdsForPageAsync(pageNodeId)` | Every zone under a page: its assigned zones, then the zones owned by their items (matched on any item version, so a moved item's draft and published zones both count), breadth-first (visited set guards cycles). Each level queries only the current frontier's zones, so the cost follows the page's tree, not the whole zone table |
| `GetPendingItemNodeIdsAsync(zoneNodeIds)` | Item nodes in those zones whose current draft is not `Published` (never published, or edited since) |
| `GetPagesWithPendingZoneChangesAsync(pageNodeIds)` | Batched: which of the pages have a change anywhere in their zone tree, **by content** (`PageZoneTree`): a current draft differing from its published row, or an active item never live — a draft equal to what is live is not a change. One breadth-first walk covers all the pages at once |
| `PublishPageZonesAsync(pageNodeId)` | Publishes every pending item under the page; returns `PageZonePublishResult(Published, Errors)` so the caller (`PageModel`) can register widget routes for what went live. Joins the caller's ambient change set |
| `PublishPageZoneItemsAsync(pageNodeId, itemNodeIds)` | Publishes only the listed items among the page's pending drafts (others stay pending; a listed item that isn't pending is ignored). Same result shape, plus `FailedItemNodeIds`. Backs `IPageModel.PublishZoneItemsAsync`, which the content seeder uses on an already-live page instead of republishing it |

| Method | Behaviour |
|---|---|
| `GetItemsAsync(zoneNodeId)` | The zone's active items at the read context, ordered by `Ordinal` |
| `GetZoneByNodeAsync(nodeId)` | Zone at the read context |
| `GetByPageSlotAsync` / `GetOrCreateByPageSlotAsync` | The page slot's `OwnedZone` / the zone plus its owner, created (published) on its deterministic node id via `IContentStore.CreateWithNodeIdAsync`; a concurrent create loses on the primary key (`AlreadyExistsMessage`) and reads the winner's zone. Joins a caller's open transaction |
| `GetByItemSlotAsync` / `GetOrCreateByItemSlotAsync` | The same for a nested zone, keyed by the owning item's node id + slot |
| `CountOwnerlessZonesAsync()` | Zones with no `Owner` relation, for the boot warning |
| `GetOwnedZonesForPageAsync` / `GetAllByPageAsync` / `GetAllByParentZoneAsync` | Ownership queries (a nested zone's parent zone is the zone its owning item's current draft sits in) |
| `GetZoneNodeIdsWithChildrenAsync` / `GetAssignmentCountsByNodeIdAsync` | Admin indicators (the count is the zone's owners: 1, or 0 for an ownerless zone) |
| `GetParentPageNodeForZoneAsync(zoneNodeId)` | Walks zone → owner → page, or → owning item → that item's zone …, to the owning page node (null for ownerless, orphaned, or cyclic zones; a page layout counts as the root) |
| `GetItemByNodeIdAsync` / `AddItemAsync` / `UpdateItemAsync` / `RemoveItemAsync` | Item CRUD (node-keyed). `UpdateItemAsync(item, expectedVersionNumber)` and the removal save reject the write with the shared stale-version message when the item changed since the caller read it; a null/whitespace `MetadataJson` never reaches the column as NULL (an omitted update keeps the stored document, a blank one stores `"{}"`). The metadata API normalizes a blank body as `{}` against the stored document, so clearing keeps a grandfathered List. |
| `ReorderItemsAsync(zoneNodeId, itemNodeIdsInOrder)` | Validates up front that every id resolves and belongs to `zoneNodeId`, then writes new versions of the reordered items in one ChangeSet (no in-place `Ordinal` mutation). The client sends only the active items: every other current draft in the zone (removed items above all) keeps its place and the requested items fill the positions they held, so the whole zone is renumbered and no two items share an ordinal. A repeated id fails the reorder. Each save carries the version the item was read with, so a concurrent edit to a sibling fails the whole reorder instead of being silently reverted. The saves run in one DB transaction (a failure rolls back and clears the change tracker), so a missing/foreign id or a failed save returns `false` with no partial reorder. |
| `MoveItemAsync(itemNodeId, targetZoneNodeId, position, expectedVersionNumber)` | Moves an item to a 0-based (clamped) position among the target's active items, in one ChangeSet. Removed (inactive) items in the target are renumbered in place too, so no two items share an ordinal if a removal is later discarded, and a cross-zone move renumbers the source zone's remaining items. `expectedVersionNumber` (the moved item's version as the client rendered it) rejects the move with `StaleVersionMessage` when the widget changed since the page loaded; sibling saves carry their read versions, so a concurrent edit fails the move (also `StaleVersionMessage`; the API maps it to 409). Both zones' renumbering commits in one DB transaction, so a failed source renumber never leaves the widget half-moved. A missing or inactive item returns `IContentZoneService.ItemNotFoundMessage` (the API maps it to 404). Same zone = reorder; another zone only within the same page's zone tree, never into the item's own nested zones. Returns `(Success, ErrorMessage)`. A draft until the page is published (global zones auto-publish). See [04 → Moving Items](04-content-zone-framework.md#8a-moving-items-drag-and-drop). |
| `RestoreItemVersionAsync(versionId, metadataJson, expectedVersionNumber)` | One-step restore of an item version: its content, metadata (`metadataJson` when the caller normalized it, else the version's own), active state, **zone and ordinal**. It is inserted back into its old zone before the first sibling at or past its old ordinal, siblings renumbered (and the source zone too on a cross-zone restore), sharing `MoveItemAsync`'s placement code, in one transaction under a `Restore` change set. Refused with `RestoreZoneMissingMessage` when the old zone no longer exists, now belongs to another page (or is not the current zone of a global item), or sits inside the item itself; `StaleVersionMessage` on an expected-version mismatch. A draft until the page publishes (a global zone's item publishes now). |
| `UpdateItemAsync(item, SlotRemapPlan, expected)` / `RestoreItemVersionAsync(versionId, metadataJson, expected, SlotRemapPlan)` | The same writes for a container whose view changed, all in one transaction: the version-checked container save (or the restore's placement) first, then each `SlotMove`'s target zone is got or created (`GetOrCreateByItemSlotAsync`, which joins the open transaction; a missing source or one that is its own target is skipped), so a stale or failed save creates no zones; then each target zone's new order (existing items, then the sources' current drafts — removed ones too — noted "Moved to {slot} (layout changed)") commit in one transaction, published at once in a global zone. One page-history entry with the plan's `HistoryNote` (prefixed "Restored X from version N; " for a restore). The plan comes from Core (`SlotRemapPlanner`, see [04 → Changing a container's view](04-content-zone-framework.md#changing-a-containers-view)). `ContentZoneService.MergeUpdate` is the shared "what an update saves" rule. |
| `GetOwnedSlotsWithItemsAsync(itemNodeId)` | Slot names of the item's own zones holding any current draft (removed ones count) — the remap's fast-path check |
| `GetDescendantItemNodeIdsAsync(containerItemNodeId)` | Every item with any version in a zone nested under the container, at any depth (breadth-first, cycle-guarded, deleted nodes excluded) — the combined history timeline |
| `GetItemOwnedZonesForPageAsync(pageNodeId)` | `ItemOwnedZone`s (zone, slot, owner draft) owned by the page's active widgets and holding an active current draft — the Unplaced panel's candidates |
| `DeleteZoneAsync(zoneNodeId)` | Removes the zone (its ownership goes with its versions), its items (each item's nested zone tree first, then its widget routes — `CMSRouteDTO` rows keyed to the item node — so nothing dangles) and the zone. An item whose published version lives in another zone (dragged in) is sent back (if its current draft sits here, a new version restoring the published one — "Returned to its published zone") and only its versions in this zone are dropped. If sending it back or dropping one of those versions fails, the delete stops and returns `false` (logged) instead of deleting a zone a current draft still points at. Nested zones hang off items, so deleting a zone's items recurses into them (a visited set stops a nested-zone cycle from leading back). |
| `DeleteItemAsync(itemNodeId)` | Hard-deletes one item: the zones it owns (with their content), its widget routes, then the item. The delete cascade's `ZoneItemDeleter` calls it |
| `DeletePageZonesAsync(pageNodeId)` | Deletes each zone the page owns (`DeleteZoneAsync`). A page delete reaches its zones and items through the relation cascade first, so this is a safety net |

---

## 8. How to Add a New Content Type's Data Layer

1. **Create a DTO** in `WebWayCMS.Data/Data/Models/` implementing `IVersionedContent`:
   ```csharp
   public record MyThingDTO : IVersionedContent
   {
       public Guid VersionId { get; set; }
       public ContentVersion Version { get; set; } = new();
       public string Body { get; set; } = string.Empty;
   }
   ```

2. **Add an entity configuration class** in `WebWayCMS.Data/Data/EntityConfiguration/`:
   ```csharp
   public sealed class MyThingDTOEntityConfiguration : IEntityTypeConfiguration<MyThingDTO>
   {
       public void Configure(EntityTypeBuilder<MyThingDTO> entity)
       {
           entity.ConfigureContentLink();          // shared PK/FK into ContentVersions
           entity.Property(e => e.Body).IsRequired();
           entity.ToTable("MyThings");
       }
   }
   ```
   `CmsDbContext` calls `ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly())` and then
   applies any injected `ICmsModelExtension` instances in registration order. A package host can
   therefore add its own table by contributing its `IEntityTypeConfiguration<T>` assembly via
   `AddWebWayCms(config, cms => cms.AddApplicationAssembly(assembly))` — no CMS source edit. See
   [14-host-extensibility](14-host-extensibility.md).

3. **Add a migration** (on the context that owns the table, see [Migrations](#migrations)) and bump the version by 0.0.1.

4. **Register the store in DI** (`CmsRenderingRegistration.AddContentServices`):
   ```csharp
   AddContentStore<MyThingDTO>(services, "mythings");
   ```

Migrations are applied automatically at startup via `app.UseWebWayCms()` (or `UseWebWayCmsRendering()`).

---

*See also:* [docs/content-system.md](../content-system.md) for the full step-by-step content type creation guide including models, admin views, and mappings.
