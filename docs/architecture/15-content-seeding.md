# Area 15: JSON Content Seeding

**Namespaces:**
- `WebWayCMS.Services.ContentSeeding` — `JsonContentSeeder`, `IContentSeedSourceProvider`,
  `AssemblyContentSeedSourceProvider`, `FileContentSeedSourceProvider`, `ContentSeedOptions`,
  `ContentSeedSource`, `ContentSeedDocument`, `ContentSeedItem`, `SeedReferenceResolver`
- `WebWayCMS.Content` — `ContentFieldMerger` (shared JSON field overlay)
- `WebWayCMS.Data.Services` — `IContentSeedRecordService` / `ContentSeedRecordService`
- `WebWayCMS.Startup` — `CmsContentSeedCatalog`, `CmsContentSeedRunner`

**Depends on:** Data, Core (write handler dispatch)
**Consumed by:** a package host that ships a site's content with its package

---

## 1. Overview

The four assembly-scanning seeders seed *registrations* (widgets, form components, page types,
code-based routes). Content is seeded from JSON: JSON content seeding lets any assembly — the host or a satellite content DLL — ship a JSON file of
serialized content that is discovered at startup and created or updated in the database, then
published.

## 2. How It Works

It writes through the content types' write handlers, the same ones the admin and MCP write through
(`IContentWriteHandlerRegistry` → `IContentWriteHandler.CreateEmptyUpsertViewModel` /
`GetUpsertViewModelAsync` → JSON field overlay → `SaveUpsertAsync` → `PublishAsync`), so it covers
every current and future content type generically with no per-type code, and inherits rich-text
sanitization, required-field validation, change-set grouping, page slug-collision checks, and route
writing on publish for free.

| Aspect | Behavior |
|---|---|
| File discovery | Embedded resources in scanned assemblies, a configured disk folder, and explicit registration on `IWebWayCmsBuilder` |
| Identity | Each item carries a stable Guid `id` that is a *seed key*, mapped through a ledger table to a CMS-generated `ContentNode.Id`. `ContentStore` is not modified. |
| Update rule | Re-apply an item only when its content hash differs from the hash recorded last time — so edits made in `/wadmin` survive reboots, but shipping new content in a package release takes effect |
| Deployment mode | **Every host**, under the provisioning lock, so hosts that start together seed once. A host applies the seeds of the modules it has; writes go through the write handlers (`IContentWriteHandlerRegistry`), which both modes have. |
| Scope | Top-level content items, plus **zone items** placed by a `zone` locator (§10). Other child entities are not seeded. Articles are top-level: seed an `articlelists` item and an `articles` item whose `articleListId` is `@seed:{listSeedId}` |
| Config | `ContentSeedOptions` bound from a `"ContentSeed"` section, plus a `WEBWAYCMS_SKIP_CONTENTSEED` env var |

## 3. File Format

One shape (a variant item adds optional `culture`/`segment` and `variantOf`):

```json
{
  "items": [
    {
      "id": "3f2c9d18-0a41-4c2e-9c7a-5b1d2e6f8a90",
      "contentType": "pages",
      "publish": true,
      "fields": {
        "title": "About Us",
        "slug": "about",
        "controllerName": "GenericPage",
        "configurationJson": "{}"
      }
    }
  ]
}
```

- `id` — required, a **non-empty** Guid, the stable seed key. An empty id (`00000000-0000-…`) is a
  warning and the item is skipped. Duplicate ids across all sources in one run are a warning; last
  write wins.
- `contentType` — required, must match a **versioned** `IContentWriteHandler.ContentType` (`pages`,
  `contentblocks`, `articles`, `contentzones`, `contentzoneitems` (zone items, §10), `widgets`, `pagetypes`, or any host key such as the
  TestHost's `faqs`). Non-versioned types with no node identity (`cmsroutes`, `formcomponents`) are
  warned-and-skipped. Unknown ⇒ warning, item skipped.
- `publish` — optional, defaults to `true`. Ignored when `handler.SupportsPublishing` is false.
- `fields` — required; a JSON object of camelCase field values matching the type's upsert view model.
  A missing or non-object `fields` value is a warning and the item is skipped. This is exactly what
  MCP's `describe_content_type` advertises, so `describe_content_type` doubles as the authoring
  reference. A key the view model has no property for (compared case-insensitively, e.g. a typo such
  as `titel`) is an **error**: the item is not saved, its hash is not recorded, and it is retried on
  every boot until the file is fixed; the log names the key with a "did you mean" hint.
- `@seed:{guid}` — a string field value may reference another seeded item's id with an `@seed:`
  token, which is replaced with the referenced item's generated node id at apply time (see §7
  Cross-item references).

`nodeId` and `expectedVersionNumber` are stripped from `fields` before overlay (case-insensitively) —
the seeder owns identity and must never let a file trigger a stale-version failure or hijack a node.

More top-level properties say which site, and which tenant, the document's items belong to:

- **`site`** (`id`, optional `name`, `default`, `hostnames`, `cultures`, `defaultPageLayout`, `publicTheme`, `adminTheme`,
  `settings`, `tenant`) declares a site, and the document's
  items belong to it. The boot site step creates and syncs the declared sites in **both** modes, before any content; see
  [Area 19: Sites](19-sites.md#9-declaring-sites-in-seed-files). `defaultPageLayout` (a page layout node id or `@seed:`
  reference) is applied by the seeder itself, after all items (every boot): it becomes that site's default page layout; an
  unresolved reference or a node that is not a page layout is a warning and retries next boot. `publicTheme` and
  `adminTheme` name installed themes; each is applied by the site step only while the stored setting is null (a restart
  never replaces a theme chosen by an administrator). See [25-themes](25-themes.md).
- **`everySite: true`** applies the items to each site, once per site, so each has its own copy. The CMS's own files are
  marked so. Use it in a module that ships pages every site needs.

- **`tenant`** (`id`, `name`, `connectionString`) declares a tenant with a database of its own, created and provisioned at boot
  before the sites ([Area 19](19-sites.md#10-tenants)). `connectionString` is the **name of a configuration key** (for example
  `ConnectionStrings:Business`), never the connection string itself. Its value is stored encrypted when the tenant is
  created. The `site` block names its tenant with `"tenant": "{id}"`; without it the site belongs to the default tenant.

- **Other top-level blocks** are applied by a module's `IContentSeedBlockHandler` (§12), for example **`permissions`**.

A document with neither `site` nor `everySite` belongs to the default site. The seeder runs once per site, and `@seed:`, `variantOf` and zone
references resolve within the site being seeded: an item cannot point into another site.

## 4. Discovery Order

Sources are collected from three providers, then processed in one deterministic pass ordered by
source name, items in file order:

1. **Embedded resources** — every scanned assembly's manifest resources whose name ends in
   `ContentSeedOptions.ResourceSuffix` (`.contentseed.json`, case-insensitive). The scanned
   assemblies are the kernel (`WebWayCMS.Kernel`), the installed modules that apply to this kind of host
   (they ship the CMS's own pages, §11), the host's entry assembly, and `IWebWayCmsBuilder.AddApplicationAssembly` and
   `AddContentSeedAssembly` contributions.
2. **Configured disk folder** — every `*.json` file directly in `ContentSeedOptions.Path` (not in its subfolders) (default
   `contentseed`, resolved against the host's content root). A blank `Path` scans nothing (mirroring
   a blank `ResourceSuffix`, which matches no embedded resource). A missing directory is empty, not
   an error.
3. **Explicit files** — paths registered via `IWebWayCmsBuilder.AddContentSeedFile`, appended after
   the folder scan.

Malformed JSON in a source is caught per-source (`JsonException` → warning), so one bad file never
blocks the rest. Per-assembly and per-file IO failures are likewise caught and logged. A `null`
`items` array is treated as empty (no items, no error).

## 5. The Hash / Ledger Update Rule

For each item, the seeder computes `SHA256` over the canonical JSON of the item (whitespace-
insensitive), then consults the current site's `ContentSeedRecords` ledger (keyed by the seed `id`):

```
if item.id == Guid.Empty                            -> warning, skip
if item.fields is undefined (missing key)           -> warning, skip
hash = SHA256(canonical JSON of the item)
record = ledger[item.id]
if record exists and record.ContentHash == hash  -> skip (unchanged)
resolve handler for item.contentType              -> null: warning, skip
if record.ContentHash == pending(hash)             -> saved earlier, only the publish failed: if the
   and the recorded node still exists                 node exists, retry the publish alone (no save,
                                                     so no new version); else fall through and recreate
                                                   -> !SupportsVersionHistory: warning, skip
existing = record?.NodeId == null ? null : handler.GetUpsertViewModelAsync(record.NodeId)
                                                   -> null (deleted in admin) => recreate
overlay = fields as object                          -> not an object: warning, skip
strip nodeId / expectedVersionNumber from overlay
refs = collect @seed:{guid} tokens from overlay
for each ref: map[ref] = ledger[ref].NodeId when present and != Guid.Empty
overlay = substitute @seed tokens using map         -> any unresolved: defer (skip, hash NOT recorded)
model = merge(overlay) over (existing ?? handler.CreateEmptyUpsertViewModel())
                                                   -> unknown field: error, skip (hash NOT recorded)
save = handler.SaveUpsertAsync(model)             -> !Success: skip (hash NOT recorded;
                                                     a field error logs at Error — it is a
                                                     permanent content problem the retry
                                                     cannot fix, e.g. an over-length field)
nodeId = save.NodeId ?? record?.NodeId            -> Guid.Empty: warning, skip (hash NOT recorded)
if item.publish && handler.SupportsPublishing:
    publish = handler.PublishAsync(nodeId)        -> !Success: record the node with pending(hash)
                                                     — the lowercase form of the uppercase-hex
                                                     hash, so it never equals a real one (the
                                                     node exists: the next boot retries the
                                                     publish against it instead of creating a
                                                     duplicate or re-saving it), warn, skip
ledger.upsert(record with ContentHash = hash)
```

Consequences:

- **Editor edits survive reboots** — the hash is computed over the *file's* content, not the
  database's. An admin edit changes the database and leaves the file untouched, so the next boot
  recomputes the same hash as the recorded one and skips the item. A shipped file change produces a
  new hash and re-applies.
- **New content in a release takes effect** — the file's hash changes, so the item is re-applied
  (updated in place, same node id, new version).
- **A failed save or publish is retried** — a `SaveUpsertAsync` failure deliberately does **not**
  record the hash, so the item is retried next boot. A `PublishAsync` failure records the
  publish-pending hash: the next boot retries only the publish, so an item whose publish keeps failing
  (e.g. a route collision) does not gain a version per boot. A changed seed item re-applies as usual.

`IContentWriteHandler.SaveUpsertAsync` is `ContentWriteHandler.SaveUpsertAsync`, which already runs
`RichTextSanitizer.Sanitize` and `ModelValidator.Validate` and opens a change-set scope — the seeder
adds none of its own. `PageModel.PublishAsync` writes the route, so a seeded page becomes reachable
without the seeder touching `ICMSRouteService`. A page's URLs are `routes` items it owns: a page
seeded without `routeIds` mints a Derived route (navigation name = title) on save; a page that needs a
fixed URL seeds a `routes` item with `"mode": "Explicit"` and references it from `routeIds` (§11's
Home page does this for `/`). `routes` has no publish of its own; the item goes live with its page.

## 6. Configuration

`ContentSeedOptions`, bound from the `"ContentSeed"` section:

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Whether JSON content seeding runs at startup |
| `Path` | `contentseed` | Directory (relative to content root) scanned for `*.json` seed files; a blank value scans nothing |
| `ResourceSuffix` | `.contentseed.json` | Case-insensitive suffix marking an embedded resource as a seed file |

The `WEBWAYCMS_SKIP_CONTENTSEED=true` environment variable is a separate kill switch checked by the
runner (`CmsContentSeedRunner`) before the seeder is even resolved.

## 7. Cross-item References (`@seed:{guid}`)

Because the seed Guid is a key mapped to a generated node id (not the node id itself), an item that
needs to point at another seeded item — a child page's `parentNodeId`, or an entity picker such as
`ConfiguredPage.FeaturedFaqId` — references it with an `@seed:` token carrying the target item's seed
id:

```json
"fields": {
  "parentNodeId": "@seed:22222222-0000-4000-8000-000000000002",
  "configurationJson": "{\"featuredFaqId\":\"@seed:11111111-0000-4000-8000-000000000001\"}"
}
```

- **Token format** — `@seed:` followed by a Guid in canonical form. Substitution is a plain string
  replace (`SeedReferenceResolver`), so a token works both as a whole string value (a bare guid that
  deserializes to `Guid?`) and embedded inside a serialized-JSON string such as a page-type or widget
  `configurationJson` — the case that matters most, since every page-type and widget config travels as
  a JSON string.
- **Resolution** — at apply time the seeder collects every referenced seed id, looks each up in the
  `ContentSeedRecords` ledger (its default-variant row, else any variant's row), and maps it to
  `record.NodeId` when the record exists and its node id is non-empty. An item that exists only as a
  translation therefore still resolves.
- **Variant seed items** — an item may set `culture`/`segment` (the culture must be enabled on the site; the default
  culture's own tag maps to the bare default variant; a segment is trimmed, at most 64 characters, and must be listed by
  the registered `segment` `IContentVariantAxis`). A document may set `"cultureMatch": "language"`: an item whose culture
  the site does not enable then applies once per enabled culture of the same written language (`fr` → `fr-ca` when
  that is the only French enabled, and to the bare variant on a French-default site; the script must not differ, so
  `zh-hans` never applies to `zh-hant`, `zh-tw` or `zh-hk` — `SiteCultures.SameLanguage`) and is **skipped quietly**
  when no culture of that language is enabled; without the setting a not-enabled culture keeps its per-item warning.
  An item whose culture is enabled applies as itself and also to every other enabled non-default culture of its
  language that cannot fall back to it (`fr-ca` when `fr` is admin-only, since an admin-only culture is never a
  fallback), never to a more general culture (`fr-ca` text stays out of `fr`). A regional culture that already falls
  back to it needs no copy of its own. To translate an existing
  item it sets `variantOf` to the
  default item's `@seed:{guid}` reference **or a raw node id**; the merge base is read from that item's default-variant
  current draft and only its fields change. The variant starts inside the ordinary save, so a save refused by
  validation creates no variant (and a successful translation apply mints one version, not a separate "Variant
  created" version first).
  An item may also set `related`: fields for the targets of one of its relations, by relation name. An object applies
  to every target (`"related": {"RouteIds": {"navigationName": "Tableau de bord"}}`), an array to the targets in
  order (`null` skips one). The targets (as the item stands before the apply) are saved in the item's variant just
  before the item itself, so a page translation's publish projects its translated route names. A failed target save
  skips the item for the next boot; `related` on an item that does not exist yet is skipped with a warning. The
  shipped admin page translations use it for their navbar names.
- **Deferred pass** — resolution depends only on what has already been applied, so file/source
  ordering never decides whether a reference resolves. `SeedAsync` re-applies any item left with an
  unresolved reference after every other item has had a chance to run, and stops only when a pass
  makes no progress.
- **Unresolved ⇒ retry next boot** — an item that still has an unresolved reference is never saved and
  its hash is never recorded (exactly like a failed save), so it is retried on the next boot.
- **Cycles** — self-references and mutually-referencing items resolve to "no progress" and are
  reported (a warning naming the item) rather than looped on.
- **Hashes are reference-stable** — the hash is computed over the raw item *before* substitution, so a
  fixture's hash does not depend on generated node ids.

## 8. Host Wiring

```csharp
builder.Services.AddWebWayCms(builder.Configuration, cms =>
{
    cms.AddContentSeedFile("contentseed/site.json");      // explicit file
    cms.AddContentSeedAssembly(typeof(SiteContent).Assembly); // embedded resources
});
```

`IJsonContentSeeder` is registered by the kernel, and both `UseWebWayCmsRendering` and
`UseWebWayCmsAdmin` run `EnsureJsonContentSeeded` **after** `EnsureCodeBasedRoutesSeeded` and
**before** the pipeline is configured — the only point where registrations seeded content may
reference (page types, widgets) already exist. All sources are applied in one run, so an item may refer to one that
another module ships. A failed seed is logged and retried on the next boot; it never stops the host from serving.

## 9. `ContentSeedRecords` Ledger

An unversioned entity (modelled on `CMSRouteDTO`), in the database of the site's tenant, keyed by the site, the seed id and its variant:

- `SiteId` — the site the item was applied to; an every-site item has a row in each
- `SeedId` (Guid) + `Culture` + `Segment` — the stable seed key and the variant it records (all empty for the default)
- `ContentTypeKey`, `NodeId` (indexed), `ContentHash`, `Source`, `AppliedUtc`

`IContentSeedRecordService` reads and writes the current site's rows only. It exposes `GetAsync(seedId)` (default row), `GetAsync(seedId, culture, segment)`,
`GetAnyAsync(seedId)` (default row, else any variant's, for an `@seed:` reference to a translation-only item) and
`UpsertAsync(record)`. It lives in
`WebWayCMS.Data` alongside the other plain-row services.

---

## 10. Zone Items

A seed item with a `zone` locator is a **zone item** (a widget placed in a content zone). It uses
`"contentType": "contentzoneitems"` and is saved through the ordinary top-level dispatch of that handler
(`ContentZoneItemModel.SaveUpsertAsync`), with the zone the locator resolves to written into its
`contentZoneNodeId` field (any value the file gives there is dropped), so it gets the same metadata
normalization and widget-route registration as a zone item created in the zone editor or over MCP.

A `zone` locator on any other content type (including `"contentzones"`) is skipped with a warning.

```json
{
  "id": "44444444-0000-4000-8000-000000000002",
  "contentType": "contentzoneitems",
  "zone": { "page": "@seed:22222222-0000-4000-8000-000000000001", "slot": "Main" },
  "fields": {
    "componentName": "Faq",
    "componentPropertiesJson": "{\"ListViewName\":\"Accordion\",\"FeaturedFaqId\":\"@seed:11111111-0000-4000-8000-000000000001\"}",
    "metadataJson": "{\"DisplayMode\":\"List\"}",
    "isActive": true
  }
}
```

- **Locator** — exactly one of:
  - `{ "page": …, "slot": "Main" }`: a zone the page's template renders;
  - `{ "item": …, "slot": "Sidebar" }`: a nested zone owned by another zone item (e.g. a Layout column);
  - `{ "layout": …, "slot": "Footer" }`: a zone a page layout's file declares (`layout = true`).

  The retired `{ "name": … }` (global zone) form is skipped with a warning. `page`/`layout`/`item` take a node id or an `@seed:{guid}` reference, resolved (and deferred) like any other
  reference. The zone is created when it does not exist yet (`IContentZoneService.GetOrCreateBy…Async`),
  exactly as first rendering the page would, so a fresh database needs no page visit. An invalid locator
  (none or several owners set, or no `slot`) is a warning and the item is skipped. So
  is an owner that does not exist or is the wrong kind of node: `page` must be an existing, non-deleted
  page (`IPageModel.GetVersionHistoryAsync`), `layout` an existing page layout, and `item` an existing zone item. Nothing is created for it,
  so a stale id never aborts the run with an FK error or attaches a zone to the wrong node.
- **Fields** — `ContentZoneItemUpsertViewModel` in camelCase. `contentZoneNodeId` is stripped (placement
  comes only from the locator). **Set `"isActive": true`**: the upsert model defaults it to `false`, and
  the seeder adds no zone-specific defaults. `componentPropertiesJson` is the widget config as a JSON
  string with PascalCase keys (the zone editor's format), and may carry `@seed:` tokens. A relation field of
  an item in a nested zone may carry an inherit binding instead of an id,
  `"TopicId@inherit": { "type": "faqs", "relation": "FaqTopicId" }` (checked like every other zone-item write;
  see the [widget docs](../widget-system.md#widget-context-and-inherited-fields)).
- **Ordering** — top-level items and zone items share one deferred-retry loop, with every top-level item
  ahead of every zone item in each pass, so pages, blocks, images and so on referenced by a locator or a
  widget config resolve in the first pass (and a top-level item may reference a zone item: it resolves on
  the next pass). Zone items apply in file order, each appended to its zone. When a zone item defers, every
  later item naming the same zone (same raw locator) defers with it, so a zone's items are always added in
  file order. A translation (`variantOf`) takes its default item's place, so it neither blocks its zone nor waits for it,
  and may stand before its default item. Re-applying a changed item updates it in place and keeps its position.
- **Changed locator** — an item whose locator now names another zone of the **same page** is moved there
  (`MoveRelatedAsync` on the `Zone` containment, to the end) *before* it is saved. A move to another page or page layout
  is not possible (zone moves stay within one page), and neither is a rejected move (e.g. into the item's
  own nested zone): the item is left untouched — nothing saved, nothing recorded — and a warning repeats
  every boot until the seed is fixed. To place content on another page, give it a new seed id.
- **Publishing respects the page's own state.** The page is never (re)published by a zone item. After all
  items apply, the `publish: true` items of each owning page are handled once per page:
  - page **live** → just those items are published, through `IPageModel.PublishZoneItemsAsync` (one change
    set; their widget routes are registered). The page's other pending drafts — an admin's unfinished
    edits, and `publish: false` seed items — stay pending.
  - page **not published** (seeded `publish: false`, unpublished in the admin, or its own publish failed)
    → the items stay drafts and go live when the page is next published.

  A page layout's zone items follow the same rule with the layout's state (`IPageLayoutModel.PublishZoneItemsAsync`).
  A `publish: false` zone item is saved as a draft and never published by the seeder.
- **Ledger** — a `publish: true` page-zone item is recorded with the **publish-pending hash** (the
  lowercase form of its real hash, as for top-level items) as soon as it saves (so a nested item's locator
  can reference it in the same run), then re-recorded with its real hash once it publishes, or straight
  away when its page is not live. An item whose publish fails keeps the publish-pending hash: the next boot
  finds it still in the same zone, skips the save (no new version per boot) and only queues its publish
  again. A changed seed item, or one an admin moved to another zone of the page meanwhile, is applied as usual. A widget-route failure on an item that
  did go live is logged and recorded, since re-applying the same seed could not fix it.
- **Hash stability** — `zone` is omitted from the hashed item when null, so adding the locator changed no
  existing top-level item's hash.
- A zone item deleted in the admin is re-created (appended) the next time its hash changes, like a
  top-level item.

## 11. The CMS's Own Pages

The CMS ships no page seeder. Every page it needs is an entry in a seed file embedded in the module the page belongs
to (`ContentSeed/*.contentseed.json`, an `<EmbeddedResource>`), applied by this seeder like any host file:

| Package and file | Seed id (`c5ed0000-0000-4000-8000-…`) | Item |
|---|---|---|
| `WebWayCMS.Kernel`, `home` | `…101` | The **Default** page layout (`_Layout`) |
| | `…001` | `routes` item: Explicit `/`, navigation name "Home" |
| | `…002` | Home page (`GenericPage`), owning route `…001` |
| `WebWayCMS.Admin`, `admin-pages` | `…102` | The **Admin** page layout (`_LayoutAdmin`) |
| | `…003` | The `/wadmin` page (`GenericAdminPage`, view `Index`, slug `wadmin`), parent of every seeded admin page |
| `WebWayCMS.Dashboard`, `dashboard-widgets` | `…008` | The `/wadmin` header: a `RichText` widget in `Main` |
| | `…009` / `…00a` / `…00b` / `…011` | A `OneThirdTwoThird` `Layout` in `Main`, with `DashboardQuickActions` (Sidebar), `DashboardRecentChanges` and `DashboardAwaitingReview` (Main) |
| | `…00c` / `…00d` / `…00e` | `DashboardContentTypes`, `DashboardSiteSummary`, `DashboardSystemTypes` in `Main` |
| `WebWayCMS.UserManagement`, `user-pages` | `…004` / `…005` | Users page (`/wadmin/users`) and its `Users` widget in List mode |
| | `…006` / `…007` | Roles page (`/wadmin/roles`) and its `UserRoles` widget |
| `WebWayCMS.Logging`, `logging-pages` | `…00f` / `…010` | Logs page (`/wadmin/logs`) and its `LogViewer` widget in List mode |

A page the CMS ships is a new entry in its module's file, never a new seeder or startup step. An item may move to another
module but never change its id: the ledger of every existing database is keyed by it. Without a module there is no page of
its own: a host without `WebWayCMS.Admin` has no `/wadmin`, and one without `WebWayCMS.Dashboard` has an empty one.

The usual rules apply: an Admin's edits survive reboots, a deleted page is not recreated until the shipped entry
changes, and `WEBWAYCMS_SKIP_CONTENTSEED` / `ContentSeed:Enabled=false` turn the CMS's pages off along with every other
seed source — a host with seeding off therefore has **no Home page and no `/wadmin` Dashboard, Users, Roles or Logs
page** (the admin content screens under `/wadmin/{contentType}` still work).

Each module ships the titles of its admin pages (and the Dashboard heading) in French, Spanish and Simplified Chinese
as `{file}.{fr,es,zh-hans}.contentseed.json` beside its default file. These match by language
(`"cultureMatch": "language"`), so they apply to whatever cultures of that language a site enables (a
French-default site gets them in its bare variant) and are skipped quietly on sites with none. The Home page is
deliberately not translated (hosts rewrite it).

A module of your own ships its pages the same way: embed the seed file, mark it `"everySite": true`, and call `AddContentSeedAssembly` (or
`AddApplicationAssembly`) in the module. The Logs page shows the cross-file reference: its parent is `@seed:…003`, which
the admin ships. When the admin is not installed, such an item stays unresolved, logs a warning and is tried again
on the next boot.

**The CMS seed owns `/` and `/wadmin`.** There is no "URL already taken" check. A database that already has a page at one of
these URLs — a host page or seed item of its own at `/` — gets a second
page whose publish collides, logged as publish-pending and retried on every boot. So:

- **A host that wants its own home page adapts the seeded Home** (its template, configuration and zones in
  the admin, or its zone items through a host seed file with a `zone` locator on `@seed:c5ed0000-0000-4000-8000-000000000002`),
  rather than creating a second page at `/`. Admin edits survive reboots (§5).
- Don't reuse a CMS seed id in a host file to replace an entry: both items are applied, in source-name
  order, with a duplicate-id warning each boot (§3).

## Media references (`@media:{path}`)

A seed item may reference an image file shipped beside the seed file:

```json
{ "id": "…", "contentType": "images",
  "fields": { "title": "Logo", "altText": "Our logo", "blobHash": "@media:images/logo.png" } }
```

`SeedMediaResolver` loads the file, validates it exactly as an admin upload is validated, stores it
in the media library, and substitutes the resulting content hash. Like `@seed:`, substitution is a
plain string replace, so a token works as a whole field value or embedded inside a serialized-JSON
string.

Paths resolve relative to the seed file's own directory, or as a manifest resource of the seed
resource's assembly — `ContentSeedSource` carries its declaring `Assembly` for this. A path may not
escape the seed file's directory. An unresolvable or invalid reference is not saved and not
hash-recorded, so the item retries on the next boot, matching the `@seed:` contract.

Because media is content-addressed, re-running a seed that references the same file stores nothing
new. See [16-media-and-images](16-media-and-images.md).

## 12. Other Top-level Blocks (`IContentSeedBlockHandler`)

A module seeds what is not a content item through the same files with an `IContentSeedBlockHandler` (Core,
`Services/ContentSeeding`): its `Block` names a top-level property (compared case-insensitively), and the seeder, once per site
and after that site's items and default page layout, hands it the blocks of the documents that apply to the site, in file
order (`ContentSeedBlock`: the source and the JSON value). It runs as the system, so a handler writes through the services
without delegation checks. A block that no handler applies is a warning (a typo, or a module that is not installed); a handler
that throws is logged and the others still run. Properties starting with `$` (`$schema`) are ignored. A handler resolves
`@seed:` through `IContentSeedRecordService` and records what it applied, so it follows the same rule as items: a changed
entry is applied again, an unchanged one never, and so what an admin changed stays until the file changes.

**`permissions`** (Accounts, `PermissionSeedBlockHandler`) seeds permission rules ([Area 24](24-permissions.md)):

```json
{
  "everySite": true,
  "permissions": [
    { "id": "7e570000-0000-4000-8000-000000000001", "role": "Reviewers", "permission": "content.approve",
      "effect": "allow", "target": "contentType", "targetKey": "articles" },
    { "id": "7e570000-0000-4000-8000-000000000002", "role": "Everyone", "permission": "content.view",
      "effect": "deny", "item": "@seed:c5ed0000-0000-4000-8000-000000000002", "coverage": "descendants" },
    { "id": "7e570000-0000-4000-8000-000000000003", "role": "Reviewers", "permission": "logs.view",
      "effect": "allow", "scope": "global" }
  ]
}
```

- `id` — the stable seed key; `role` — a role, `Everyone` or `Signed-in users`. A custom role that does not exist is
  created.
- `permission`, `effect` (`allow`/`deny`), `target` (`everything`, the default, `contentType`, `field`, `widget`, `pageType`)
  and `targetKey`. A named permission (`logs.view`) is on `everything`.
- `item` — a node id or `@seed:{id}`: the rule is then on that item, with `coverage` (`itemAndDescendants`, the default,
  `item` or `descendants`), and is always a site rule. An item not seeded yet on the site is a warning, retried next boot.
- `scope` — `site` (the default), `tenant` or `global`; `ownContentOnly`, `culture`, `segment`, `versionState` — the
  conditions.
- A site rule is one rule per site it is seeded on (its rule id derived from the seed id and the site), its hash kept in the
  site's ledger (`ContentTypeKey` `permissions`). A tenant or global rule is one rule for all the sites that see the file
  (a global rule's id is the seed id); its hash is kept once, in the catalog's `PermissionDefaultsApplied` ledger (key
  `seed:{rule id}:{hash}`), so a site seeded later does not apply it again.
- A rule that is not valid is an error and is not recorded (retried every boot until the file is fixed).

