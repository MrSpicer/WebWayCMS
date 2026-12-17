# CLAUDE.md

## Dev Server

- **URL:** `https://localhost:7046/`

## Commands

- **Build:** `dotnet build`
- **Rebuild Ef Migrations (destructive, do not use for schema changes any more, see Database Migrations):** `./scripts/RebuildEFMigrations.sh`
- **Add a migration:** `dotnet tool restore && dotnet ef migrations add <Name> -p WebWayCMS.Data/WebWayCMS.Data.csproj -s WebWayCMS.Data/WebWayCMS.Data.csproj -c CmsDbContext -o Migrations`
- **Run all tests + coverage gate:** `./scripts/RunTests.sh` (or `dotnet test WebWayCMS.sln`)
- **Run one project's tests:** `dotnet test tests/WebWayCMS.Core.Tests/WebWayCMS.Core.Tests.csproj`
- **Run integration host end-to-end (dev secrets — the CKEditor key from `CKEDITOR_LICENSE_KEY` or the TestHost user-secret `CKEditor:LicenseKey` — + docker compose; builds the libraries from source via project references, polls `http://localhost:45847`; tears down any existing stack and its DB volume first, so every start is a fresh database — add `-p`/`--persist` to keep the existing volume, or `-u`/`--update` to rebuild and redeploy only the web + rendering containers of a running stack, keeping postgres/smtp4dev and the data):** `./scripts/StartIntegrationHost.sh`
- **Tear down integration host (drops the DB volume; add `-p`/`--persist` to keep it):** `./scripts/TearDownIntegrationhost.sh`

## Database Migrations (beta: production databases exist)

- The project is leaving alpha and production servers run (or will soon run) the software, so
  **every schema change is a new, additive EF migration** on top of the existing ones. Never regenerate
  `InitialCreate`, delete or edit an existing migration, or run `RebuildEFMigrations.sh` for a schema change:
  a rebuilt migration history cannot be applied to a live database.
- Write migrations so existing data survives: add columns as nullable or with a default, backfill in the
  migration (`migrationBuilder.Sql(...)`) when needed, and split a rename/type change/drop into steps that
  preserve data. Review the generated `Up`/`Down` before keeping it (EF may emit a drop + add for a rename).
- **Each schema change bumps the version by 0.0.1** (`<Version>` in `Directory.Build.props`, e.g. 0.0.2 → 0.0.3),
  in the same change as the migration.
- Host migration contexts (`CmsExtensionDbContext<TSelf>`, e.g. the TestHost's) follow the same rule for their
  own tables.

## Deployment Modes

- The CMS boots in one of two modes, chosen by which pair of extension methods the host calls:
  - **Full / admin:** `AddWebWayCms(config)` + `UseWebWayCms()` (aliases for
    `AddWebWayCmsAdmin` / `UseWebWayCmsAdmin`). Registers the admin CRUD surface from
    `WebWayCMS.Admin`, seeds roles + the admin user, runs the JSON content seed (every CMS page: Home, `/wadmin`, …), and maps MCP.
  - **Rendering-only:** `AddWebWayCmsRendering(config)` + `UseWebWayCmsRendering()`. Same database,
    same public routing and content zones, but no admin controllers, no `IAdminHandlerRegistry`,
    no role/admin-user or content seeding (not even Home), and no MCP endpoint.
- The split is a DI/pipeline boundary, not an assembly boundary: the umbrella `WebWayCMS` package
  still ships `WebWayCMS.Admin`, and the startup seeders scan its assembly in both modes.
- See [docs/architecture/11-deployment-modes.md](docs/architecture/11-deployment-modes.md).

## Host Extensibility (EF tables + migrations from a package host)

- A package host can define a content type with its own EF table entirely in its own project — no CMS
  source changes. The entry point is a builder callback on the `Add*` overloads:
  `AddWebWayCms(config, cms => …)` / `AddWebWayCmsAdmin` / `AddWebWayCmsRendering`.
- `IWebWayCmsBuilder` methods: `AddApplicationAssembly(asm)` (EF model scan — only if the assembly has an
  `IEntityTypeConfiguration<T>` — + the registration seeders + MVC parts), `AddModelConfiguration`/`ConfigureModel`,
  `AddContentType<T>(key, displayName?, pluralDisplayName?)` (registers `IContentStore<T>` and the type's
  `ContentTypeDescriptor`, see Content Type Registry), `AddMappingProfile(Profile)`, `AddMigrationsContext<TContext>(historyTable)`,
  `AddModule<T>()`/`AddModule(module)`, `AddLifecycleGuard<T>()`/`AddLifecycleHandler<T>()` (see Content Lifecycle Gate).
- **Self-registering modules:** a package implements `IWebWayCmsModule.Configure(IWebWayCmsBuilder)` and declares
  `[assembly: WebWayCmsModule(typeof(MyModule))]`; `CmsModuleDiscovery` (umbrella `Startup/`) finds it in
  `AddWebWayCmsRendering` (so every configured `Add*` overload) **before** the host's callback (host registrations
  win) and before `RegisterCatalogs`. Candidates: the entry assembly, the assemblies its SDK-generated
  `[assembly: ApplicationPart]` attributes name, and loaded assemblies; ordered by assembly then type name, once
  per module type (`AddModule` de-duplicates). A test host whose entry assembly isn't the app calls `AddModule`.
- Host model contribution flows through `ICmsModelExtension` singletons (shipped:
  `AssemblyModelExtension`, `DelegateModelExtension`), applied by `CmsDbContext.OnModelCreating` in
  registration order. `CmsModelCacheKeyFactory` keeps distinct extension sets from sharing a stale model.
- Host migrations use `CmsExtensionDbContext<TSelf>` (a migrations-only subclass that marks every
  CMS/Identity table `ExcludeFromMigrations`); the host's `IEntityTypeConfiguration<T>` feeds both the
  runtime model and the migrations model. The host context gets its own history table and is migrated
  **after** `CmsDbContext` (so its FK to `ContentVersions` resolves). CMS migrations stay CMS-only
  (`CmsDbContextFactory` passes an empty extension list; `RebuildEFMigrations.sh` is unaffected).
- A host content type relates to other content with **one attribute** (`[ContentRelation("<targetKey>")]`
  on a `Guid`/`Guid?`/`IEnumerable<Guid>` upsert view-model property; see Content Relations below): no FK
  column, no `HasOne<ContentNode>()`, nothing in the host migration. Every `AdminCrudModel<T>` constructor
  takes one `AdminCrudServices` (change-set scope, relation binder, delete service, lifecycle gate) and passes it
  to the base (`: base(services)`), and implements `DeleteSelfAsync` (its own node only) instead of `DeleteAsync`
  (the base's, through the relation engine). The base's public writes are gated and not overridable; customize
  one through its protected `…CoreAsync` hook (`PublishCoreAsync`, `RestoreVersionCoreAsync`, `TryDeleteCoreAsync`, …).
- A host `AdminCrudModel<T>` registered as `IAdminCrudHandler` is served by `AdminContentController`
  and MCP-visible for free. Two handlers sharing a `ContentType` key throw at first registry resolution.
- **Containment is the parent–child mechanism.** A containment shows on the parent's edit screen as a **children panel**
  (`_RelationChildren.cshtml`, rendered by `_LayoutAdmin` from `RelationChildrenPanelViewModel`s the Edit GET
  builds via `ContentRelationRegistry.GetContainmentsTargeting`; not in the modal; `ShowInParentAdmin = false`
  opts out): the children (`IAdminCrudHandler.GetRelatedChildrenAsync`), a **New** link that preselects the
  parent (`/wadmin/{child}/create?{RelationName}={parent}` — `RelationPreselect.Apply` fills any relation
  property named in the create query), and Up/Down reorder for an `Ordered` one (`relation-children.js` →
  `POST /wadmin/{child}/relations/{relation}/{parent}/reorder` → `ReorderRelatedAsync`). `AdminCrudModel`
  implements children/reorder/`MoveRelatedAsync` generically. Content zone items are the top-level handler
  `ContentZoneItemModel` (`contentzoneitems`; its `ContentZoneNodeId` is the ordered `Zone` containment,
  hidden and `ShowInParentAdmin = false`); Edit/Delete/history accept a local `returnUrl`, and the top-level
  restore takes `expectedVersionNumber` (`IAdminCrudHandler.RestoreVersionAsync(versionId, expected)`).
- A host content type is a picker target via `[ContentRelation("<contentTypeKey>")]` (which sets the
  picker's `EntityType`): the list endpoint is resolved server-side (`EntityPickerEndpoint.Resolve` over `IAdminHandlerRegistry` —
  exact key, plural, then secondary list key) and emitted as `data-endpoint`; `form-components.js`
  has no endpoint map.
- The TestHost's worked example is `faqtopics` (`FaqTopicDTO`/`FaqTopicModel`): `FaqUpsertViewModel.FaqTopicId`
  is an optional containment (children panel, MCP child tools, visibility, delete cascade), and the Faq widget's /
  configured page's FAQ pickers are `config.*` references.
- See [docs/architecture/14-host-extensibility.md](docs/architecture/14-host-extensibility.md).

## Content Type Registry

- **One list of content types, both modes:** every content store registration
  (`CmsRenderingRegistration.AddContentStore`, which `AddContentType` calls) adds a singleton
  `ContentTypeDescriptor` (key ≤ 64, `IVersionedContent` CLR type, optional starting names);
  `IContentTypeRegistry` (Data, `Services/ContentTypes`) collects them, case-insensitive; duplicate keys throw.
- **Registrations are metadata only** (no `IsActive`; nothing changes whether a type works): versioned
  `ContentTypeRegistrations` rows (`ContentTypeRegistrationDTO`: code-owned `ContentTypeKey`/`ClrTypeName`;
  admin-edited `DisplayName`, `PluralDisplayName`, `Description`, `Category`, `IconClass`, `Order`). Key index is
  non-unique (every version is a row; same for the widget/page-type name indexes).
- **Boot sync (both modes)** `EnsureContentTypeRegistrationsSeeded` (`WEBWAYCMS_SKIP_DEFAULTCONTENTTYPES`) reads the
  descriptors, inserts a published row per missing key (names: descriptor, else the admin handler's
  `DisplayName`, else the CLR type; plural via `ContentTypeDescriptor.Pluralize`), syncs `ClrTypeName`, never
  deletes (orphans and `ContentNodes` keys with no registration are logged warnings).
- **All four registry seeders are one mechanism:** `CmsRegistrationSync.EnsureRegistrationsSynced` +
  `RegistrationSynchronizer` (Data, `Services/Registrations`; targets `VersionedRegistrationSyncTarget<T>`,
  `FormComponentRegistrationSyncTarget`). A seeder only declares `RegistrationSyncItem<T>`s (key, create, sync
  code-owned columns); code-owned columns are written to every version row in place (no version minted, so a
  pending admin draft is never published by a boot). A new registry gets a sync item list, not a new seeder.
- **Admin boot validation** (`EnsureContentRelationsValid`): a handler with `IAdminCrudHandler.IsContentType`
  (default true; `cmsroutes`/`formcomponents` are false) must name a registered key
  (`AdminHandlerContentTypeValidator`), and a `[ContentRelation]` target must have a content store too. Throws.
- **Admin + MCP:** `ContentTypeRegistrationModel` (`contenttypes`, Admin only, navbar Advanced → Content Types):
  edit/publish/restore only; create and delete are refused (`CreateRefusedMessage`/`DeleteRefusedMessage`).
  MCP `list_content_types` lists handlers plus store-only types (`hasAdminHandler`, `isContentType`, registration
  names/description/category).
- **Consumers use the published registration's names** via `IContentTypeRegistrationService` (scoped, read once)
  + `ContentTypeRegistrationNames.DisplayNameOr/PluralDisplayNameOr(key, fallback)`: the admin navbar (its **Content**
  dropdown lists every published registration with an admin handler, minus the Advanced dropdown's types, by `Order` then name),
  children panel heading/"New X", entity picker "New X"/"Edit X" and its JS placeholders (`data-type-name`/
  `data-type-plural`), MCP `list_content_types`, and the `/wadmin` Dashboard.
- **Dashboard** (a seeded `GenericAdminPage` on the default `Index` view, built from widgets → `IDashboardModel`,
  Core `Models/Dashboard`): five **Dashboard** widgets (Presentation, `DashboardWidgetViewComponent` base; `admin.default` +
  `edit.default` views in Admin; Admin role only; `IDashboardModel` resolved from request services, so a rendering-only
  host renders nothing), one per section, each calling its own `IDashboardModel` method (`GetQuickActionsAsync`,
  `GetRecentChangesAsync`, `GetContentTypesAsync`, `GetSiteSummaryAsync`, `GetSystemTypesAsync`; the described types are
  memoized per request). The seed lays them out: a Rich Text header, a `OneThirdTwoThird` Layout (Quick Actions |
  Recent Changes), then Content, Site, System in the page's `Main`. A type card per
  `IContentTypeRegistry` type (registration name/`IconClass` (blank → `fas fa-cube`)/`Order`; counts total/live/draft
  only/changes pending from `IContentOverviewService`, Data `Services/ContentTypes`), split into **Content** (exactly the
  navbar's Content dropdown) and **System** (the rest, store-only types unlinked). The Advanced set is one list,
  `AdminNavigationGroups.AdvancedContentTypeKeys` (Core), shared by navbar and Dashboard. Plus recent changes of the
  Content types, Create New / Manage links (the Content section's types only), and routes / users
  (`IUserAdminService.ListAsync` totals) / media (`IMediaLibrary.GetSummaryAsync`) summaries.

## Sites (multi-site building blocks)

- **Every node and route row belongs to a site:** `ContentNodes.SiteId` and `CMSRoutes.SiteId` are required FKs to
  `Sites` (`SiteDTO`: `Id`, `Name`, `IsDefault` (at most one, `UX_Sites_Default`), `CreatedUtc`; not versioned, not a
  node). `SiteHostnames` (`Hostname` lowercase, unique across sites, `IsPrimary`) is stored only. **One site today,
  the default site**: no host-based resolution, no site admin, no cross-site moves.
- **Current site:** `ISiteContext` (Data `Services/Sites`; `DefaultSiteContext`, `TryAdd`, answers the default site) over
  the singleton `ISiteRegistry` (memoizes the default id once one exists; primed at boot). `CmsDbContext` takes an
  optional `ISiteContext`: `CurrentSiteId`, `SiteFilterEnabled` (false without one: design time, unit tests),
  `SiteIdForNewRow(preferred)` (preferred, else current; throws with a site context but no site).
- **Reads:** the named EF query filter `CmsQueryFilters.Site` (added last in `OnModelCreating`, so host types too) on
  `ContentNode`, `ContentVersion` (via `Node`), every `IVersionedContent` root (via `Version.Node`) and `CMSRouteDTO`.
  Global checks opt out with `IgnoreQueryFilters([CmsQueryFilters.Site])`: `CreateWithNodeIdAsync`, the route pattern
  collision / route-item ownership checks (the pattern index is still global), the media "blob still used" checks.
- **Writes:** `ContentStore` stamps a new node's site; **a save never changes `SiteId` or `IsArchived`**
  (`ApplyNodeFields` carries only `IsHidden`; view models don't carry the others). `CMSRouteService.UpsertAsync` gives
  a new row its owner node's site, else the current site. The data read cache keys end with `:{site}`.
- **Boot (both modes):** `EnsureDefaultSite` (`CmsSiteSeeder`, right after migrations; `WEBWAYCMS_SKIP_DEFAULTSITE`):
  with no default site, the first content seed **`site` block** (`{ "site": { "id", "name", "hostnames" } }`, read by
  `ContentSeedSiteReader` from the seed sources, which are registered in both modes; nothing when seeding is off)
  becomes it under its id, else one is generated ("Default site"); an existing default with the declared id gets its
  name/host names; another id is kept with a warning; a concurrent boot loses on the index and reads the winner. The
  `AddSites` migration gives a database that already has nodes/routes a generated default site and backfills them.
- MCP `list_sites` (read-only); the Dashboard's Site heading shows the current site's name.
- See [docs/architecture/19-sites.md](docs/architecture/19-sites.md).

## Content Variants (free core)

- **Mechanism only in core; segments/personalization are a paid module.** A variant is `(Culture, Segment)`, both
  already columns on `ContentVersion` (`""` = the site's default culture / default segment, so existing data needs no
  migration). Every variant has its own versions, drafts, publish state and page history.
- **Site cultures** (`SiteCultures`: `Culture`, `IsDefault`, `Order`): enabled languages from the seed `site` block
  `"cultures"`, synced at boot. Changing an existing default culture is refused with a warning (the old default keeps
  the `""` variant; the requested tag is enabled as a prefix). The default culture maps to the `""` variant and its URLs
  are bare; each other culture
  is a URL **prefix** (`/fr-ca/about`). `ISiteRegistry`/`ISiteContext.Cultures` memoize them (an empty list too, so a
  default-only site has no per-request query); MCP `list_sites` reports them. Enabling a culture whose tag is already a
  route's first segment is refused with a warning. A write variant's culture is validated against them
  (`SiteCultures.ResolveVariantCulture`): the default culture's own tag maps to the bare `""` variant, an enabled
  non-default tag is kept, and an unenabled tag is ignored (admin filter), a protocol error (MCP) or a skipped seed
  item — never a version the site cannot read.
- **Read fallback** is one ordered chain (`ContentVariantChain`): requested culture → enabled parents (`fr-ca` → `fr`)
  → default, always ending default, so a missing translation never 404s. `IContentReadContext.Variants` carries it;
  a single-entry chain keeps the old exact SQL.
- **Writes** are stamped by the ambient `IContentVariantScope` (default unless an admin switcher/MCP/seeder opens one);
  a request can also pin it on `HttpContext.Items` (`ContentVariantScope.ItemKey`, the `?culture=` preview). **A variant
  starts inside its first save:** `ContentStore.SaveDraftAsync` on a node with no current draft in the write variant
  takes a baseline: the current draft of the variant the saved entity was read in when the write variant falls back to it
  (`ContentVariantFallback`: culture without segment → enabled parent cultures → default; the zone editor edits the `fr`
  widget it shows in `fr-ca`), else the default's (a form maps a fresh entity). Relations are carried,
  `expectedVersionNumber` is checked against it, the baseline's draft is untouched, and the store mints the variant's first version ("Variant created", numbered after any older versions
  of that variant, else 0, reported as `Created`), so a refused save never leaves a half-started translation. The
  lifecycle gate fills `ContentOperation.Variant` from the write scope when a caller names none, so every guard and
  event sees the variant.
- **Invariant fields** (`[Invariant]` + `InvariantFieldMap`, Data) are owned by the default variant: a non-default
  read overlays them from the default version in the same mode; a non-default save keeps them. Containments (except
  `Zone` placement/`IsActive`, which vary) are invariant, as are registered `InvariantRelation`s (e.g. a page's
  `config.PageLayoutNodeId`). Reference/Owned relations (`config.*`, `RouteIds`) vary.
- **Routes are per culture** (`CMSRoutes.Culture`, unique `(Culture, Pattern)`): publishing a culture-level variant
  (the default or a translation) projects its culture's rows. **Segment variants share their culture's URLs:** they
  never project, unpublish or delete route rows, so publishing or unpublishing a segment leaves the culture's page and
  widget routes untouched. Publishing a translated page also registers the widget routes of the translated page's live
  widgets from its fallback chain (an untranslated Article widget gets its translated-page URL). **Slugs vary per culture:** a translated page's Derived route gets its culture's row from the
  translated slug even when the route item itself is not translated (the default's route item supplies mode, order and
  navigation name; nothing is published on it), and the re-projection of live descendants does the same; an untranslated
  **Explicit** route gets no row (the transformer falls back). **Slugs are unique per culture** (`AdminCrudModel.IsSlugTakenAsync`:
  page siblings, articles globally): in culture C an item answers to its C slug, else its default one; a save in C is
  checked in C, a default-language save in the default culture and every culture the item is not translated in. Pattern
  availability (`IsPatternAvailableAsync`, `UpsertAsync`) also checks cultures whose fallback chains overlap, so an
  explicit row in one culture cannot shadow another page's fallback URL in that culture (same owner/route node across
  cultures is allowed). A rebuild/unpublish deletes only
  the write culture's rows (a default-culture rebuild never removes a translation's URL; only a hard delete removes
  every culture's rows). A default rename also re-projects a translated descendant whose parent had no row in its
  culture, and re-derives the affected cultures' widget rows (never creating a translation). `CMSRouteTransformer` strips an
  enabled non-default prefix and matches the chain in one pass — a literal pattern beats a parameterized one in any
  culture, then the requested culture and its fallbacks in rank order, then the route's `Order`; a row outside the
  chain is never considered. A reserved path behind the prefix is a 404, and `ICmsLinkBuilder` never prefixes a reserved
  path (`/wadmin`, `/_preview`, `/Identity`, `/api`, `/mcp`; one shared `CmsReservedPaths` check in Data). `ICmsLinkBuilder`
  builds public links with the culture prefix; `PageHeadBuilder` emits `hreflang` alternates for **every enabled
  culture** (an untranslated page renders its fallback under the culture's prefix, which tells a visitor the page is not
  translated rather than redirecting them) — each culture's own row, else the default row behind its prefix — plus
  `x-default` (the default row). On a widget route (an article under the page) the routable widget reports its route
  values per variant culture (`WidgetRouteAlternates.Set` on `HttpContext.Items`, Core `Linking/`; the Article widget
  reports each culture's published slug via `IArticleModel.GetPublishedSlugsAsync`), and each culture's widget row (else
  the default row) is filled with its chain's first reported values (`WidgetRouteAlternates.Fill`); a widget that reports
  nothing gets no alternates. A widget that renders after the head (a page layout zone) is resolved before it renders
  (`IRoutableViewComponent.ResolveRouteAlternatesAsync`, Article looks up its published slugs) or falls back to the
  matched route values for the current culture. The
  `/wadmin/cmsroutes` list shows each row's culture, and editing a manual row keeps it in its own culture.
- **Caching varies by the chain key** (output cache `variant` and the data cache key), and a publish in any variant
  bumps the generation. The `?culture=` and `?segment=` preview query pins the whole variant for the request.
- **View localization** (both modes): `CmsLocalizationRegistration` calls `AddLocalization` (`ResourcesPath = "Resources"`)
  and the pipeline calls `UseRequestLocalization` **after** `UseRouting`. `CmsRouteCultureProvider` reads the culture the
  transformer recorded in `CmsRequestCulture.ItemKey` (or the site's default culture when a request is bare), so the view
  language matches the content language; it also lazily adds that culture to the framework's
  `SupportedCultures`/`SupportedUICultures` (which the middleware would otherwise compare against the server's culture and
  discard). The framework query/cookie/Accept-Language providers are removed, and a host adds
  its own providers through `Configure<RequestLocalizationOptions>` after `AddWebWayCms*`. `/wadmin` and
  `/Identity/Account/Manage` and `/Identity` use the admin's
  selected culture as the **UI culture only** (`AdminCultureSelection`; formatting stays invariant); with no selection
  `/wadmin` and `/Identity/Account/Manage` stay neutral (English). The shipped public strings (widget `view.*`/`list.*`,
  the Presentation `_Layout`/Error/preview fallbacks, the login/registration/reset Identity pages) use `IViewLocalizer` /
  `IStringLocalizer<T>`; English is the neutral resource and no translations ship.
- **Variants API**: `delete_variant` distinguishes a missing variant from a live one (`IContentStore.DeleteVariantAsync`
  returns `ContentWriteResult`). Segment values (admin `?segment=`, MCP, seed, store backstop) are trimmed, limited to
  64 characters, and a non-empty segment must be listed by the registered `segment` `IAdminVariantAxis` (no segment
  axis means no non-empty segment). Changing the seed's default culture is refused with a warning (see Sites).
- **Admin selected culture** (admin mode): `AdminCultureMiddleware` (after `UseAuthentication`, before `UseRouting`)
  reads the `wwc_admin_culture` cookie for `/wadmin`, `/api` and `/Identity`, validates it against the site's enabled
  cultures (`AdminCultureSelection`), records the selection and on `/wadmin`/`/api` sets `CmsRequestCulture` and the
  write variant before routing (so the Dashboard loads the selected culture). The navbar dropdown posts to
  `POST /wadmin/culture` (antiforgery, enabled cultures only, local `returnUrl`; item screens return to their version
  history, lists drop the segment; hidden on culture-neutral screens and one-culture sites; names are in the language
  itself, with the region when regional variants share a language, e.g. `Français (Canada)`). Switching culture only
  rewrites real content-type edit screens to version history; a CMS page path such as `/wadmin/users/edit/{id}` stays
  on its screen. **View Site** opens the selected culture's home. `ContentVariantScopeFilter` (admin surfaces only: `/wadmin`
  and `/api`) resolves posted/query culture, then the cookie, then the default; a route-transformer pin
  (`ContentVariantScope.PinnedItemKey`) is never overruled. `_VariantHidden` and the `content-variant-culture` meta tag
  always name the culture (the default's own tag for the default variant), so an older tab never saves into the language
  another tab selected; a post-save redirect keeps `?culture=` only when the posted culture differs from the cookie
  (`AdminCultureUrls`). Admin links carry no `?culture=` (`/_preview` links still do); the segment stays on one item's
  own screens (edit, create, history, zone editor) and is dropped by every link to a list. `_LayoutAdmin` sets
  `<html lang>` from the UI culture.
- **Admin variant switcher** (admin mode): a link row per registered module `IAdminVariantAxis` (e.g. the TestHost's
  segment axis; the culture axis is hidden now that the navbar dropdown selects it) above every content edit form, the
  page/layout zone editor and the version history. `_VariantHidden` round-trips the variant on every POST (save,
  publish/unpublish, discard, restore/delete version) and `_DeleteConfirmModal` carries it too. Version history is filtered to the selected
  variant, and its "latest"/title are recomputed per variant (`VersionHistoryViewModel.RestrictToVariant`: version
  numbers count up separately per language). The Pages/Articles lists and the children panel show a "translations"
  tag, built from **one batched** `IContentVariantLookup` read per list (not a version-history read per row). The edit
  form of a not-yet-translated item offers a **Start from** picker (`?from=`: a default-language version, preselected the
  latest published, else the current draft, or `blank`, which empties the text fields, `VariantStartingContent`). In a
  translation the fields the default owns (`IAdminCrudHandler.GetDefaultOwnedFieldsAsync`: `[Invariant]` members and
  containments) render **locked** (`<form-fields>` `LockedPropertiesViewDataKey`: the control inside an `inert` wrapper,
  so its value still posts, plus an "Edit in the default language" link that drops both culture and segment).
  **Lists and pickers fall back along the variant chain** (`ContentStore` fallback-chain reads): entity pickers include
  untranslated items (so an untranslated current value survives a save), the Pages admin list roots are the fallback
  chain's root pages and its subtrees include translated children of untranslated parents, and Page Navigation uses the
  translated title on a translated public page. Reordering a parent's children is default-variant-only (the UI hides
  the controls and the model refuses it), since containment order is invariant. Deleting in a non-default variant
  deletes only that translation/segment (matching MCP), with the confirm dialog saying so. Version history of an
  untranslated widget falls back to its parent/default culture's versions instead of 404ing. **The zone editor in a translation shows what
  its visitors see**: each item from the first variant of the visitor chain that has a draft (`fr-ca` → `fr` → default,
  `ContentVariantFallback`; `PageZoneTree.CurrentDraftItems` via `CurrentDraftsIn`, the zone service's and
  `ContentZoneModel`'s item reads; `OwnCurrentDraftItems` is the variant alone, for pending changes and page-set history).
  Editing, removing, moving or reordering a fallback widget copies **the draft shown** into the translation through the
  store's first save (version-checked against it; the fallback's widget is untouched), so a widget that exists only in
  `fr` is editable in `fr-ca`, and a new item's ordinal counts every chain variant's items. Admin redirects and the zone editor/history links
  keep the variant (`AdminVariantUrls`/`_VariantHidden`), so an action does not silently return the editor to the
  default language. AJAX calls (`window.WebWayAdmin.request`) forward the screen's variant from the layout's
  `content-variant-*` meta tags. The widget configuration form (`/wadmin/widgets/registry/{name}/form`) follows the
  selected variant despite the `widgets` handler being culture-neutral, so its "Inherit from parent" choices come from
  the edited language; zones and their ownership are default-variant content, so zone names/filters (the zone items
  list and page history) read them in the default variant, and the page/layout zone editor's Published flag checks the
  selected variant only. Axis options (`IAdminVariantAxis.GetOptions`) are always read through
  `AdminVariantAxes.GetOptions` in the default variant scope, and the switcher always shows an axis whose current value is
  not the default (so a segment can always be left). **Culture-neutral screens** (`IAdminCrudHandler.IsCultureNeutral`:
  `widgets`, `pagetypes`, `contenttypes`, `formcomponents`, `cmsroutes` and `contentzones`, plus the single-zone editor)
  stay in the default variant whatever was selected and show no language UI (`AdminCultureNeutral`).
- **MCP**: content/child/version/page-history tools take optional `culture`/`segment` (the write/read variant,
  validated against the site's enabled cultures); `update_content`/`update_child` start a missing translation from the
  default's current draft (inside the save, so a refused update creates nothing), and `delete_content`/`delete_child` with a non-default culture delete **only that
  translation** (never the whole item and its child pages). `create_variant` starts a variant (optionally from a
  default version) and `delete_variant` removes one; `get_content_state` reports each variant's state
  (`ContentVariantSummary`). The variant tools delegate to
  `IAdminCrudHandler.CreateVariantAsync`/`DeleteVariantAsync`/`GetVariantsAsync` (implemented by `AdminCrudModel`).
- **Unpublishing a translation** (page or page layout, or deleting it: `AdminCrudModel.OnVariantDeletedAsync`) also
  unpublishes that variant's live zone items (`IContentZoneService.UnpublishRootZoneVariantAsync`; a no-op in the default
  variant, whose items an unpublished root hides), since the root falls back to the default one; a republish puts them
  back. The Dashboard counts (`ContentOverviewService`) count the default variant only; a recent change reports "live"
  in its own variant.
- **Seeding**: a seed item may set `culture`/`segment` (the culture must be enabled on the site) and, to translate an
  existing item, `variantOf: "@seed:…"` (the default item's node) or a **raw node id**; it starts from the default's
  current draft and overlays its fields. The variant starts inside the ordinary save (no pre-created "Variant created"
  version; a save refused by validation leaves none behind). A segment must be listed by the `segment` admin variant
  axis and fit 64 characters. `@seed:` references resolve through the default ledger row, else any variant's
  row, so an item that exists only in a non-default language still resolves. `ContentSeedRecords` is keyed by
  `(SeedId, Culture, Segment)` (migration `AddVariantToContentSeedRecords`), and a page's `publish`/zone items publish in
  their own variant. The rendering chain falls back, so an untranslated page keeps its default URL.
- Phases 1–8 are implemented (the TestHost's worked-example segment module and the French `fr-ca` seed are kept);
  phase 9 (full docs) remains. See [docs/plans/content-variants.md](docs/plans/content-variants.md).

## Content Versioning (Node/Version model)

- Content identity and version are **split**. A logical item is one `ContentNode`
  (`Id`, `ContentTypeKey`, `SiteId` (see Sites), `CreatedUtc`, `CreatedBy`, `IsDeleted/IsArchived/IsHidden`);
  its mutable data lives on `ContentVersion` rows (`NodeId`, `VersionNumber`, `Culture`, `Segment`,
  `State` (`Draft/InReview/Approved/Published/Archived`), `IsCurrentDraft`, `Title`, `Slug`,
  `PublishStartUtc/EndUtc` (scheduled publishing, see below; reads never filter on them), `ChangeNote`, `ChangeSetId`, `CustomFields`).
  Every cross-entity FK points at `ContentNode.Id`. Content types implement `IVersionedContent`
  (`VersionId` + `Version`, shared PK/FK into `ContentVersion`).
- **One write engine:** `IContentStore<T>` / `ContentStore<T>` (in `WebWayCMS.Data`) is the single read/write
  engine for every content type, zones included. Reads are `GetAsync(nodeId)`/`GetAllAsync()`/… (read-context
  aware) plus `GetCurrentDraftAsync`/`GetAllCurrentDraftsAsync` (admin) and `GetAllVersionsAsync` (history).
  **Admin lists are paged in the database:** `GetCurrentDraftsPageAsync(skip, take)` (+ `FindCurrentDraftsRelatedPageAsync`,
  `FindCurrentDraftsWithoutRelationPageAsync`) return a `ContentPage<T>` (`Items`, `Total`, `Skip`, `Take`;
  `ContentPaging.Normalize`: take 1–200, default 50). A paged handler overrides `GetIndexViewModelAsync(IQueryCollection)`,
  reads `?skip=`/`?take=` with `ListPaging.FromQuery` and sets the index view model's `ListPaging Paging`; the view renders
  `_ListPager` (Admin `Views/Shared`, keeps the other query values) and its empty state on `Paging.Total == 0`. Pages page
  their **root pages** with whole subtrees (`PageModel.GetAdminPageIndexAsync`, `FindCurrentDraftsRelatedToAnyAsync`
  per level; `GetPageIndexAsync` stays the full tree for navigation). Registries and `cmsroutes` are unpaged; entity
  pickers still load every item (`GetApiListAsync`).
  Writes are `SaveDraftAsync(entity, expectedVersionNumber)`, `PublishAsync`, `UnpublishAsync`,
  `RestoreAsync`, `DeleteAsync`, `DeleteVersionAsync` and return `ContentWriteResult`; a conflicting write
  maps to the shared `StaleVersionMessage`. `PublishAsync`'s archive-the-old + promote-the-draft saves run in one
  transaction (joining an open one), so a failure between them never leaves nothing live; a DB conflict returns
  `StaleVersionMessage`. There is no draft discard in the store (nothing deletes a draft
  any more; a page "Discard changes" is a revert to what is live, see page-set history). `RevertPublishAsync(nodeId, publishedVersionId,
  displacedVersionId)` undoes one publish (from `PublishAsync`'s `VersionId`/`DisplacedVersionId`) when a
  follow-up step such as route registration fails; `PublishPageAsync` skips it when the page was already live.
- **Two invariants** (enforced in code; filtered unique indexes are the DB backstop): exactly one
  `IsCurrentDraft` per (NodeId, Culture, Segment), and at most one `Published` per variant.
  **Every save mints a new version** (any content type, published or draft): a version is never rewritten in
  place, so every save stays restorable. Each version carries a **change note**: the ambient
  `IChangeSetScope.UseChangeNote(note)` if one is open (zone writes set e.g. "Content edited", "Settings
  changed", "Moved to Side (position 2)", "Position changed (moved by another widget)", "Removed",
  "Restored from version n"), else "Created"/"Edited"/"Restored from version n" — never copied from the
  previous version. `expectedVersionNumber` (hidden form field) detects concurrent edits ("changed by someone else").
  `DeleteVersionAsync` refuses the max version (matching the admin UI) **and any `Published` version** —
  that row is what is live; unpublish first, then it deletes as an ordinary Archived version.
- **Content relations** ([doc 17](docs/architecture/17-content-relations.md); used by Article → Article
  List, config pickers, page routes, the zone structure, page → parent page, and the TestHost): a `ContentRelation` row (`SourceVersionId`, `TargetNodeId`, `Name` = the declaring
  property, `Ordinal`, `Qualifier`, `Kind` Containment/Reference/Owned) is **owned by the source's version**
  (auto-included with `ContentVersion.Relations`; no DB FK on `TargetNodeId`), so a relation change mints a
  version and is a draft until publish. Declared with `[ContentRelation(target, Kind, Required, Ordered,
  OnTargetDelete, ShowInParentAdmin)]` (Forms; implies the EntityPicker). Writes go through `ContentVersion.RelationWrites`
  (`SetRelation`/`SetRelations`/`ReplaceAllRelationsFrom` in `ContentVersionRelations`): `ContentStore`
  starts each new version from a baseline (edit = current draft's rows, restore = the historical rows,
  create = none) and replaces only the written names, so a save that never mentions a relation keeps it.
  The **mapper** moves `[ContentRelation]` properties to/from the version for every profile mapping (no
  per-type code); `AdminCrudModel.SaveUpsertAsync` runs `RelationBinder` after `ModelValidator` (target must
  be a current draft of the declared type, `Required`; field error on the property; a containment whose
  target's current-draft chain reaches the source — "can't be placed under itself or one of its descendants" —
  is refused). **Containment
  visibility:** every read-context `ContentStore` read drops an item whose containment chain isn't visible
  (`ContainmentVisibility`, scoped, memoized per request; skipped in Draft; snapshot-governed nodes pass).
  **Delete:** `AdminCrudModel.DeleteAsync`/`TryDeleteAsync` → `ContentDeleteService`: containment descendants
  (deepest first) and owned targets go in one `ICmsTransaction` (a lone node skips the transaction); a
  reference from outside blocks (`Restrict`, the default) or is removed by saving the referrer (`Detach`; a
  `config.*` referrer is saved through `IContentZoneService.UpdateItemAsync` for a zone item, or by editing
  the page's hydrated configuration JSON for a page — `ContentZoneService.MergeUpdate` carries the caller's
  `RelationWrites` onto the reloaded version);
  only **current draft and published** versions count (`IContentRelations`), historical rows resolve to
  nothing. Descendants are deleted by `IContentDeleter` (every `AdminCrudModel`, plus explicit registrations).
  The result's `DeletedDescendants` (containment descendants, leaving out zones and zone items, so a page
  delete counts its child pages) reaches the admin flash and MCP `delete_content`. `ContentRelationRegistry`
  (admin) validates every declaration at boot. Page revert/discard copy relations; `PageSetEquality`
  compares them. **Config relations:** a `[ContentRelation]` on a widget or page configuration
  type is stored as `config.*` rows owned by the zone item's or page's version: `WidgetConfigurationJson`
  `ExtractRelations` strips the ids on write, `ApplyRelations` writes them, and `HydrateRelations` (plus
  `RelationProperties.Write(..., ConfigPrefix)`) puts them back for render, the editor form and MCP. The
  EntityPicker is multi-select for `IEnumerable<Guid>`; New/Edit open the target's form in an iframe modal
  (`?modal=1`, `AdminModal`, the minimal `_LayoutAdmin` branch, `relation-modal.js`, and a `SAMEORIGIN`
  CSP frame-ancestors exception for those responses).
- **Read context is a mode boundary:** `IContentReadContext { Mode (Published|Draft), Culture, Segment }`.
  Rendering-only hosts register a sealed `PublishedContentReadContext` (can never serve a draft); admin hosts
  register `PreviewAwareReadContext` (Draft only for an Admin/Editor whose request is marked with
  `HttpContext.Items[PreviewConstants.DraftRequestItemKey] = true` — set by `CMSRouteTransformer` for a
  resolved `/_preview/{nodeId}` and by the page zone editor action). Draft reads are **per request**; there is
  no preview cookie, so previewing a page never puts the live site into draft mode.
  A third mode, `ContentReadMode.Snapshot`, renders a page-history entry: `/_preview/{pageNodeId}/history/{entryId}`
  (Admin only) stores a `ContentReadSnapshot` via `PreviewConstants.MarkSnapshotRequest`; nodes it governs
  (the page + every item ever in its zone tree) read the captured versions (or nothing), everything else
  reads published. It wins over a draft mark; `PublishedContentReadContext` never enters it.
  Version selection lives in one place: `ContentQueryExtensions.AtReadContext`.
- **Edits are drafts until an explicit Publish.** A page's URLs are **`routes` content items** owned by
  the page (an owned relation, `PageUpsertViewModel.RouteIds`); a new page mints one Derived route.
  Publish publishes those route items and **projects** them into `CMSRoutes` — a draft slug/route change
  doesn't touch the live table until then. `CMSRouteService.UpsertAsync` keys a projected row by
  `RouteNodeId` (manual rows by `(OwningContentNodeId, Pattern)`) and returns
  `(bool Success, string? ErrorMessage, CMSRouteDTO? Route)` — a foreign owner on the same pattern is
  a collision, never a silent steal, and a route item has **one owner** (a row for it under another
  owner, or a page save relating another page's route, is refused). A page's publish, its route items'
  publishes, the projection and the re-projection of **live** descendants' derived routes (from their
  *published* page/route versions) run in **one `ICmsTransaction`**: a collision, a missing route item or a
  colliding child rolls the whole publish back with the reason (`UpsertAsync` joins an ambient
  transaction; `PageModel` re-invalidates `ICMSRouteRegistry` afterwards). A child's derived prefix is its
  parent's **Derived** row (the `RouteMode` data token), not whichever row comes first; explicit routes
  are untouched. Unpublish removes the projection but keeps
  the route items as drafts; deleting the page deletes its route items. Projected `cmsroutes` rows are
  read-only (edit them from their owner). Publish/unpublish are
  `POST /wadmin/{contentType}/publish|unpublish/{nodeId}`; every edit form's footer (the shared
  `_UpsertPublishActions` partial) offers **Save and Publish** (`submitAction=publish`, gated on `PublishRoles`;
  without them the draft is kept) for new and live items, plus Unpublish when live. Restore is one-step (`RestoreVersionAsync`,
  DTO-level clone); a zone item restore is one-step too (`RestoreVersion` POST on `contentzoneitems` →
  `ContentZoneItemModel.RestoreVersionAsync` → `IContentZoneService.RestoreItemVersionAsync`: content,
  metadata (List→Single via `WidgetMetadataJson.Restorable`), active state, **zone and ordinal**, re-inserted
  at the old position as a draft; refused when the old zone is gone or on another page). There is no zone item
  restore-edit form; MCP `restore_child_version` uses the same path. **A page's parent is a versioned
  containment** (`[ContentRelation("pages", Kind = Containment)] PageUpsertViewModel.ParentNodeId`, relation
  `PageModel.ParentRelation`; `ContentNode` has no parent column): the page form's **Parent Page** picker
  moves a page as an ordinary edit, a draft until publish, whose publish re-derives its URL and re-projects its
  live descendants'. Siblings are `FindCurrentDraftsRelatedAsync(ParentRelation, parent)` (roots:
  `FindCurrentDraftsWithoutRelationAsync`); the publish-time slug check (`PageModel.IsSlugAvailableAsync`) and
  the admin tree both derive nested URLs from it. A published child of an unpublished parent is hidden by
  containment visibility, so `CMSRouteTransformer` answers **404** when a route's owning page (or a widget
  route's `ParentPageNodeId` page) reads as null. **Deleting a page deletes its subtree** (child pages
  deepest first, each with its zones and routes, one transaction): the Pages list confirm names the count
  (`PageTreeNode.DescendantCount`, all depths, via the shared delete modal's `data-delete-descendants`).
- **Preview renders the current draft with no route row.** `GET /wadmin/{contentType}/preview/{nodeId}`
  (gated on `IAdminCrudHandler.SupportsPreview`, `true` only for `PageModel`) only redirects to
  `/_preview/{nodeId}` — Admins only, since the controller requires the Admin role; an **Editor**
  previews via the `/_preview/{nodeId}` URL directly. `CMSRouteTransformer` special-cases that path: it
  requires an authenticated Admin/Editor, loads the draft via
  `IContentStore<PageDTO>.GetCurrentDraftAsync`, marks the request with
  `PreviewConstants.DraftRequestItemKey` (so the zones/widgets rendered inside read drafts), and dispatches to
  the page's controller — so a never-published page can preview. Links clicked inside a preview go to the
  published site. Preview is **admin-mode only** (`CmsDeploymentOptions.IsAdminMode`, set by
  `AddWebWayCmsAdmin`; a required `CMSRouteTransformer` dependency, so an unregistered mode fails closed;
  a rendering-only host never resolves `/_preview`). Every draft-read mark goes through
  `PreviewConstants.MarkDraftRequest(HttpContext)`, which also sends `Cache-Control: no-store` — the
  only gate is the per-request role check, so a cached draft could otherwise be replayed without it.
  The single-zone editor (`/wadmin/contentzones/zone-edit/{id}`) marks its request too, so it renders
  (and version-checks against) current drafts like the page zone editor. `PreviewConstants` and the `AdminRole`/`EditorRole` constants live in
  `WebWayCMS.Routing` (namespace `WebWayCMS`).
- Zone **items in a page's (or page layout's) zones** (directly or via nested zones — `GetParentPageNodeForZoneAsync`
  resolves to the root) are **drafts until the root is published**, whichever path wrote them (zone editor,
  item form, MCP). **Removing an item is never a delete:** it saves an `IsActive=false` version, so its history stays and a restore or page revert brings it back (a removed
  container keeps its nested items, hidden). Reorder saves new ordinals only for items that moved; removed items keep their places in the order, so no two
  items share an ordinal. Every ordinal write (add, reorder, move, restore, remap) takes the zone's row lock
  (`SELECT … FOR UPDATE` on its version rows, fixed id order for two zones) inside its transaction and re-reads
  the zone: a planned item changed since it was read fails as stale, an item an add committed meanwhile goes last. There are
  **no global (name-based) zones**: every zone has an owner; `AddItemAsync` refuses an ownerless legacy zone
  (`IContentZoneService.OwnerlessZoneMessage`), and boot logs a warning with their count (`CountOwnerlessZonesAsync`). Zone item CRUD/reorder goes through
  `IContentZoneService` (node-keyed). Only a zone/page delete hard-deletes items.
- **Page publish cascades:** `PageModel.PublishPageAsync` (every publish path: toolbar, Pages list, page
  form, MCP `publish_content`) publishes the page, then `IContentZoneService.PublishPageZonesAsync`
  publishes every pending item under it in the same change set, and registers each item's widget routes.
  Widget routes for page-zone items change **only** at publish (never on a draft save/delete);
  layout-zone items register none. When the page's first route row (pattern or defaults) changed —
  a slug rename, a first publish, a republish after an unpublish — publish re-derives widget routes for
  **every live tree item**, not just the pending ones (an already-live Article widget follows the rename);
  otherwise it also re-derives the live widgets inside a container it put live (a restored Layout). The rows
  of every published item the page does not show (removed items, and widgets under a removed container;
  `IContentZoneService.GetLiveTreeItemsForPageAsync` → `Removed`) are swept in one
  `ICMSRouteService.DeleteByOwningContentsInCultureAsync` call (the write culture only), and `UnpublishPageAsync`
  sweeps the whole tree's widget rows the same way. A default publish that moved the page URL also re-derives the
  widget rows of every language whose page URL fell back to the default one (only widgets already present there). A
  zone failure after the page went live returns
  `"Page published; some zone changes failed: …"` and those items stay pending (a re-derive failure on an
  unchanged live widget is reported separately, "some live widgets' routes could not be updated"). "Pending changes" (Pages list
  "Live · Changes pending", editor status, Discard button) compares **content**:
  `IPageHistoryService.GetPagesWithUnpublishedChangesAsync` (page fields vs. the live page, plus
  `PageZoneTree.GetPagesWithPendingZoneChangesAsync`), so drafts equal to what is live — left by a discard or a
  revert — are not pending. (The publish set `GetPendingItemNodeIdsAsync` stays state-based.)
- **Page-set history:** an entry (`PageSetSnapshot`: a page version + every **active** zone item version in its
  tree, nested included; `Kind`, `Note`, content `StateHash`) is recorded by `IPageHistoryRecorder` after
  **every change** to the page set — a **Draft** entry (current drafts) after each page save/restore, each
  zone item add/edit/settings/remove/move/reorder/restore (`ContentZoneService` records once per write, after
  it committed, for every page or page layout whose tree holds the zone), each revert and discard
  — and a **Published** entry (what went live) after each publish (`PageModel.PublishPageAsync` /
  `PublishZoneItemsAsync` → `IPageHistoryService.CaptureAsync`). An entry identical by content to the latest
  (Draft: latest of either kind; Published: latest Published) is skipped; a failed write is logged and never
  fails the change; no backfill. Zone-tree queries live in `PageZoneTree` (shared, so `PageHistoryService`
  does not depend on `ContentZoneService`). Deleting a single captured page/item version is refused by the
  handlers (`TryDeleteVersionAsync` on the page, page layout and zone item handlers, used by the admin and MCP) — with an entry
  per change that is most versions; any store-level hard delete (page delete, zone delete) removes whole
  referencing snapshots. The editor toolbar's **History** button → `AdminPageHistoryController`
  (`/wadmin/contentzones/page/{id}/history`, Admin only): list (Draft/Published tag + note; paged by
  `skip`/`take`, default 50, max 200, via `IPageHistoryService.ListPageAsync`, as is MCP `list_page_history`), entry detail
  (diff vs. previous), compare with current drafts (by content, `PageSetEquality`/`PageSetComparer`),
  preview, delete entry, and **revert** — the page + every item as new drafts in one transaction (later
  items become inactive drafts, never deleted), guarded by a draft state token (`StaleStateMessage`), and
  itself recorded. **Discard changes** = `IPageHistoryService.DiscardUnpublishedChangesAsync`: the same
  mechanics with what is live as the target (never-live items become inactive drafts), recorded, so it can
  be undone; refused (button hidden) when the page is not published. Each zone item's toolbar has a History
  link to its history page (`/wadmin/contentzoneitems/versions/{id}`) with a local `returnUrl`. MCP: `list_page_history`,
  `get_page_history_entry`, `revert_page_to_entry`, `delete_page_history_entry`.
- **Page zone editor:** `GET /wadmin/contentzones/page/{pageNodeId}` (Pages list → page title or **Edit zones**) stacks
  every zone assigned to the page (`IContentZoneModel.GetPageZoneSlotsAsync`) in the unchanged zone
  editor, under a toolbar (status, Publish, Discard changes, Unpublish, Edit page, Back) and two tabs:
  Edit zones / Preview (an iframe of the existing preview action; `#preview` hash remembers the tab).
  Publish/Unpublish post to the existing actions with a `returnUrl` (local URLs only). Discard is
  `POST /wadmin/contentzones/page/{pageNodeId}/discard` → `IPageHistoryService.DiscardUnpublishedChangesAsync`. Slots are created
  lazily by the page template, so an empty page loads the preview in the background and reloads once.
  Below the slots, an **Unplaced content** panel (editor only, never live) lists zones owned by the page's
  widgets that nothing rendered (e.g. a Layout's columns stranded when slot discovery failed):
  `ContentZoneViewComponent` logs every edit-mode zone and widget in `ZoneEditRenderLog`
  (`HttpContext.Items`), `IContentZoneModel.GetUnplacedCandidatesAsync` lists the candidates
  (`IContentZoneService.GetItemOwnedZonesForPageAsync`), and the view renders each unrendered one by
  `zoneId` in edit mode (looping, since a stranded zone can hold a container) so its widgets can be dragged
  back or removed. Removing a widget that holds widgets confirms with the nested count (`edit.js`).
- **The zone structure is relations** (no assignment table, no zone/ordinal columns on items). An item's version sits in a zone through an ordered **`Zone` containment**
  (`ZoneRelations.Zone`, named `ContentZoneNodeId` after the item form property that declares it; the row's `Ordinal` is its position), and a page's or container item's zone names
  its owner through an **`Owner` containment** on the zone's version (`ZoneRelations.Owner`; `Qualifier` =
  slot). `ContentZoneItemDTO.ContentZoneNodeId`/`Ordinal` are **in-memory accessors** over the `Zone`
  relation, ignored by EF: queries use `ZoneRelations.InZone/InZones/ZoneOf/ZoneOrdinal`, writes
  `ZoneRelations.Place`/`Placed` (an update's `MergeUpdate` drops a `Zone` write — placement changes only
  through add/reorder/move/restore/remap). Ownership is read from current drafts by
  `PageZoneTree.ZoneOwners()` (an `OwnedZone` per zone: `ParentPageNodeId` XOR `ParentItemNodeId`; the owner is
  an item when its node is a `contentzoneitems` node, else a page — a vanished owner keeps the zone
  page-owned, never global). An owned zone's node id is **deterministic**, `ZoneNodeIds.For(owner, slot)`
  (RFC 4122 v5, slot case-sensitive), created with `IContentStore.CreateWithNodeIdAsync`, so two concurrent
  first renders collide on the `ContentNodes` key and the loser reads the winner's zone. A zone has exactly
  one owner (no shared zones). Placement and ownership are part of the version, so page-history revert/
  discard restore them through `ReplaceAllRelationsFrom`; `PageSetEquality` compares placement as fields and
  leaves the `Zone` relation out of content equality. Zones and items are **containment children**, so
  containment visibility hides a zone (and its items) under an unpublished page in Published store reads,
  and deleting a page cascades through `ContentDeleteService` (zones via `ContentZoneModel`, items via the
  registered `ZoneItemDeleter` → `IContentZoneService.DeleteItemAsync`), deepest first, in one transaction;
  `DeletedDescendants` counts those zones and items.
- **Nested zones are owned by items:** the `Owner` relation keys a nested zone (e.g. a Layout's columns) to
  the zone item rendering it — `WidgetViewComponent.ModeView` sets
  `ViewData["ContentZone:ParentItemId"]` from `WidgetConfiguration.ZoneItemNodeId` (attached by
  `ContentZoneModel`; the shipped zone views also set it per item), and `GetOrCreateByItemSlotAsync`
  resolves it. A zone rendered inside a zone with no owning item renders nothing (it would otherwise alias
  the enclosing zone and recurse). A container therefore moves with its content; hard-deleting one deletes
  its nested zone tree first (`DeleteItemAsync`; a visited set stops a nested-zone cycle).
- **A container's view change carries its content.** Nothing declares a container's slots: they are
  **discovered by a dry render** (`IWidgetSlotDiscovery` → `ViewComponentSlotDiscovery`, Presentation),
  which invokes the widget with a `SlotDiscoveryRecorder` in ViewData — `ContentZoneViewComponent` records
  each top-level zone it owns and renders nothing, and `WidgetViewComponent.GetContextMode` uses the public
  `view.*`/`list.*` variant. `ContentZoneModel.UpdateItemAsync`/`RestoreItemVersionAsync` (every write path:
  zone editor config + cog, item form, MCP `update_child`/`restore_child_version`, the seeder) plan a
  remap (`SlotRemapPlanner`: same slot name keeps its content, the rest pair by position, leftovers append
  to the new view's last slot) when the item owns a zone holding widgets (a fast path skips the render
  otherwise) and is still active, then call the service's `SlotRemapPlan` overloads: the container's save
  and the moves (every current draft, removed ones too, "Moved to {slot} (layout changed)") commit in one
  transaction (target zones created inside it, after the version-checked container save, so a stale or failed save
  leaves no empty zones; zone creation joins an open transaction since Npgsql has none nested), as **one** page-history
  entry. Failed discovery saves without moving (the content shows in the Unplaced panel). Page revert and
  discard never remap. A container's history page is a **combined timeline**: its versions plus every
  version of every widget ever inside it (`GetDescendantItemNodeIdsAsync`), newest first, each row labelled
  with its widget (`VersionHistoryViewModel.IsCombined`) and restored against its own current version.
- **Moving items:** `IContentZoneService.MoveItemAsync(item, targetZone, position, expectedVersionNumber)` (API
  `POST /api/contentzones/items/{id}/move`, MCP `move_child` via `ContentZoneItemModel.MoveRelatedAsync`).
  Same zone = reorder; cross-zone only within one page's zone tree and never into the item's own nested
  zones (a cross-zone move also renumbers the source zone's remaining ordinals); a draft until the page
  publishes. `expectedVersionNumber` (the moved item's version as the client rendered it, `data-version` on
  the edit view) rejects the move with `StaleVersionMessage` when the widget changed since the page loaded;
  every sibling the reorder rewrites carries the version it was read with, so a concurrent edit fails the
  move (409 from the API) instead of being silently reverted. A reorder or move commits in one DB
  transaction (both zones of a cross-zone move together), and a failure clears the scoped change tracker. The zone editor's `ContentZone/drag.js` (→
  `content-zone-drag.js`) drives it with Pointer Events (grip handle, mouse/touch) plus ArrowUp/ArrowDown
  on a focused handle; the edit view's `data-page-node-id` (owner page, `ViewData["ContentZone:OwnerPageId"]`)
  tells the client which zones accept a drop.
- **Zone-item writes carry an expected version.** `UpdateItemAsync(item, expectedVersionNumber)` backs the
  config save (`POST /api/contentzones/items`) and the metadata save (`PUT .../metadata`); the controllers
  pre-check the version against the loaded item and answer 409 with `StaleVersionMessage` when it mismatched
  (or when the store's own check rejects a write that raced past the pre-check). The zone item handler's update
  (`ContentZoneItemModel`: admin item form, MCP `update_child`, the seeder) does the same with `ExpectedVersionNumber`. The edit view renders
  `data-version`; `content-zone-edit.js`/`content-zone-drag.js` read it via `czItemVersion` and send it as
  `expectedVersionNumber` on the config save, the metadata save and the move.
 - See [docs/architecture/01-data-tier.md](docs/architecture/01-data-tier.md).

## Content Lifecycle Gate

- **Every content change passes one gate**, `IContentLifecycle` (Data `Services/Lifecycle`, scoped, both modes):
  `RunAsync(ContentOperation(Action, ContentTypeKey, NodeId?, RootNodeId?), work, denied)` asks every
  `IContentLifecycleGuard` first (first `Deny(reason)` wins → `denied(reason)`, work not run), then, **after the
  outermost commit**, hands one `ContentLifecycleEvent` (request + the `ContentChange`s committed) to every
  `IContentLifecycleHandler` on a fresh scope (a throwing handler is logged, never fails the write; nothing persisted).
  Actions: `Save` (create/edit, zone item add/update/remove), `Publish`, `Unpublish`, `Restore`, `Delete`,
  `DeleteVersion`, `Move`, `Reorder` (children's type, `NodeId` = the parent), `Revert`, `Discard`. **`InReview`/
  `Approved` have no actions** (inert until granular permissions).
- **Checked once per user action:** a `RunAsync` inside an active run (AsyncLocal) joins it, so a page publish's
  zone/route cascade is covered by the page's check and its writes join its event. `AuthorizeAsync` asks without
  running: `AdminContentController` (403; "Save and Publish" keeps the draft) and MCP `McpToolHelpers.RequireAsync`
  use it, so a guard's decision is the one rule (no gate, i.e. unit tests: `RoleLifecycleGuard.RolesFor` directly).
- **Gated entry points:** `AdminCrudModel` public writes (non-virtual; hooks `…CoreAsync`), `PageModel`
  `PublishPageAsync`/`UnpublishPageAsync`/`PublishZoneItemsAsync`, `PageLayoutModel` `PublishLayoutAsync`/
  `PublishZoneItemsAsync`, every `ContentZoneService` write (`RootNodeId` = owning page/layout),
  `PageHistoryService` revert/discard, the registration syncs' inserts. A new write entry point wraps itself in
  `Lifecycle.RunAsync` (or `RunGatedAsync` in a model).
- **Changes come from the store:** `ContentStore<T>` reports each successful write to `IContentChangeRecorder` (the
  scope's `ContentLifecycle`); in a transaction it waits for `ContentLifecycleTransactionInterceptor` (commit →
  counts, rollback/failure → dropped). A write committed **outside any run** is dispatched with `IsGated: false`
  and logged once per type + kind: "Content write outside the lifecycle gate: …" (check `list_logs` after
  adding an entry point).
- **Actors:** `HttpContentActorContext` (request user, cookie or MCP token); `ContentActor.System` inside
  `IContentActorContext.UseSystem()` / `SystemActorScope` — the JSON seeder, registration sync inserts and zone
  auto-creation run as the system **through** guards and events. The shipped guard `RoleLifecycleGuard` (admin mode)
  allows the system and applies the handler's roles (`PublishRoles` for publish/unpublish, Admin for revert/discard,
  `WriteRoles` otherwise, Admin only for a type with no handler, e.g. zone items).
- Services built without the gate fall back to `PassThroughContentLifecycle.Instance` (tests, design time).
- See [docs/architecture/20-content-lifecycle.md](docs/architecture/20-content-lifecycle.md).

## Concurrent Editing Awareness

- **Advisory, admin mode only** (`CmsEditingRegistration`): presence ("Jane is also editing this") and change notices
  ("Bob saved this 2 minutes ago, reload before saving") on the generic edit form, the page/layout zone editors and the
  single-zone editor, plus a "Jane editing" tag on list rows. Never blocks a write: the version check still decides.
- **Two tables** (Data, migration `AddEditingAwareness`): `EditorPresence` (one row per open editor *page load*,
  `SessionId` PK, `NodeId`/`RootNodeId`/`Screen`/`LastSeenUtc`) and `ContentActivity` (the change feed; its `Id` is
  the editors' cursor). Behind `IEditorPresenceStore`/`IContentActivityStore` (EF defaults, portable LINQ, `TryAdd`);
  not content, no cache bump; pruned by `EditingAwarenessPruneService`.
- **Feed = a lifecycle handler**, `ContentActivityLifecycleHandler`: one row per committed change and root, skipping
  system/anonymous actors. The root (page or layout) comes from `IContentRootResolver` (`PageZoneTree`), not the
  request (a joined run's `RootNodeId` may be null). Session and channel come from `IEditorSessionContext`
  (`HttpEditorSessionContext`: header `X-WebWay-Editor-Session` or the read form's `__wwEditorSession`; MCP token
  scheme ⇒ `Via = Mcp`).
- **Rules live in `EditingAwarenessModel`** (Core `Models/Editing`). A screen is described before it loads
  (`AdminEditingScreens.DescribeAsync`: cursor first, then root). The group is item + root, so a page's form, zone editor
  and its zones' editors see each other. A form follows its own item; a zone editor follows its root's whole tree. A
  page's own session rows are left out. `Created/Edited/Restored/PublishReverted/Deleted` make a screen stale;
  publish/unpublish/version delete are info.
- **Endpoints** `POST /wadmin/editing/heartbeat|leave|active` (`AdminEditingController`, Admin, antiforgery, 404 when
  off or on a rendering-only host). Client: `editing-awareness.js` (Admin `wwwroot/js`, loaded by `_LayoutAdmin` with
  `<meta name="editing-awareness">` and the `#editingAwareness` banner region), `WebWayAdmin.editorSessionId()` (random
  per page load; `request()` sends it, local POST forms get it), `_RowMenu`'s `data-editing-node`.
- Config `"EditingAwareness"`: `Enabled`, `HeartbeatSeconds` 15, `PresenceExpirySeconds` 45, `ActivityRetention` 7 d,
  `PruneInterval` 10 min. MCP `list_active_editors(nodeId?)`.
- See [docs/architecture/21-editing-awareness.md](docs/architecture/21-editing-awareness.md).

## Scheduled Publishing

- **The admin host carries out the dates** (`ScheduledPublishingService`, umbrella `Scheduling/`, admin mode only; section
  `Scheduling`: `Enabled` true, `PollInterval` 1 min, 5 s–1 h): `ScheduledPublishingRunner` (Core `Scheduling/`) calls the
  type's `IAdminCrudHandler.PublishAsync`/`UnpublishAsync`, each due item on a fresh scope, so the gate, a page's cascade,
  the cache bump and the event apply unchanged. Values are stored in UTC but **entered/shown in browser-local time**
  (`FormDateTime` `adminwrite.utc`: a named hidden UTC input + an unnamed `datetime-local`, synced by `admin.js`
  `initUtcFields`; `<time data-utc-time>` and flash "… UTC" times shown local). MCP/seed use UTC.
- **Publishing a draft waiting on its start schedules it** (Publish, Save and Publish, MCP): success with
  `ContentScheduleQueries.ScheduledPublishMessage`, nothing published (`AdminCrudModel.PublishAsync` via
  `IsPendingStart`; `ContentStore.PublishAsync` refuses it as a backstop). Clear the date to publish now. The end date
  must be after the start (`AdminCrudModel.EndBeforeStartMessage`).
- **The rule** (`ContentScheduleQueries`, Data `Services/Scheduling`, the one place): a **start** fires on the current draft
  when `PublishStartUtc > CreatedUtc` (in the future when saved), the version was never published (`PublishedUtc` null)
  and the time arrived; an **end** fires on the live version when `PublishEndUtc > PublishedUtc`. So back-dated and
  copied-forward dates never fire, a schedule publishes a version at most once (`RevertPublishAsync` clears
  `PublishedUtc`), and the current draft at due time is what goes live. `ContentStore.PublishAsync` refuses a version
  whose end has passed (`ExpiredEndDateMessage`).
- **Permissions twice:** a save setting or changing a date to the future needs the gate's `Publish` answer
  (`AdminCrudModel.ScheduleDeniedMessage`, field error); at fire time the runner acts as **the user who set the date**
  (oldest `CreatedBy` in the unbroken run of versions with that date; null = system) through `UserActorScope`, which
  `HttpContentActorContext`/`HttpContentUserContext` read before the request. Missing/locked/unconfirmed users skip.
  Failures stay due, retried every run, logged once per version.
- Admin list `_StatusBadge` (`StatusBadgeModel(IsPublished, HasPendingChanges, NodeId)`) shows Scheduled / Update
  scheduled / Ends via `IContentScheduleLookup` (one query per request). Filtered indexes on both columns.
- See [docs/architecture/22-scheduled-publishing.md](docs/architecture/22-scheduled-publishing.md).

## Page Layouts

- **A Page Layout** (`PageLayoutDTO`, key `pagelayouts`, `PageLayoutModel`, navbar **Content** → Page Layouts) is a title
  plus a layout file (`ViewName`, e.g. `_Layout`), picked with the `LayoutPicker` form component from
  `IViewDiscoveryService.GetLayouts()` (`Views/Shared/_Layout*.cshtml`, host files and compiled parts). It **owns zones**
  like a page and has the page lifecycle: zone edits are drafts until the layout is published (`PublishLayoutAsync`
  cascades its zones), Discard, page-set history (generalized to an `IVersionedContent` root; `PageSetEquality.RootFingerprint`,
  page hashes unchanged), preview (`/_preview/{layoutNodeId}` → `PageLayoutPreviewController`, a placeholder body in
  the layout) and MCP (generic handler; the page-history tools take a layout id). Admin only. Its editor is
  `/wadmin/contentzones/layout/{id}` (the page zone editor on a layout root); the page editor links **Edit layout**.
- **Layout zones** are explicit: `@await Component.InvokeAsync("ContentZone", new { zoneName = "Footer", layout = true })`
  in a layout file. The zone belongs to the Page Layout resolved for the executing file
  (`IPageLayoutResolver.ResolveForFileAsync`): the request's own layout if it names this file → the site default if it
  does → the oldest readable layout naming it. None ⇒ nothing renders. Layout-zone widgets register no widget routes.
- **Which layout a page uses:** `PageConfiguration.PageLayoutNodeId` (`[ContentRelation("pagelayouts")]`, config relation,
  Restrict) → else the site default (`SiteDTO.DefaultPageLayoutNodeId`, set only by the content seed's site block
  `"defaultPageLayout": "@seed:…"`, synced every boot) → else the view's `_ViewStart` layout. An unreadable choice falls
  back. `PageControllerBase.OnActionExecutionAsync` resolves it (`ResolvedPageLayout.ItemKey`), its `View(...)` marks the
  request, and `CmsLayoutPageActivator` (decorates `IRazorPageActivator`) sets `Layout` on the first non-`_ViewStart`
  page, so a view that assigns `Layout` itself wins. Views outside page controllers keep their `_ViewStart` layout.
- The CMS seed ships **Default** (`_Layout`) and **Admin** (`_LayoutAdmin`, the admin layout's file); the seeded admin
  pages pick Admin. `_LayoutAdmin` renders only in admin mode (its navbar injects admin services), so a public page set
  to the Admin layout answers 500 on a rendering-only host (known issue L14, accepted). Deleting a site's default layout is refused (`SiteDefaultDeleteMessage`); a page picking it blocks
  the delete (Restrict). Creating a `contentzones` item directly is refused (zones are created by what renders them).

## User Management

- Admins manage users with two content-zone widgets (category **Users**), each on its own published
  `GenericAdminPage` under the Dashboard: Users on **`/wadmin/users`**, User Roles on **`/wadmin/roles`**
  (entries in the CMS's JSON seed file, see Content Seeding):
  - **`UsersViewComponent`** (`SupportsList`, routable): **List** = the user table (`?role=` / `?status=`,
    `?skip=` paging, Invite form) that **owns `edit/{userId:guid}`**, where it renders the user's management
    screen; **Single** = the route's user, else the configured `UserId`.
  - **`UserRolesViewComponent`**: role CRUD. It steps aside on a widget route.
  - Only `admin.*`/`adminlist.*`/`edit.*` views ship, so they render nothing on public pages or for non-Admins.
  - Forms post to `AdminUserManagementController` (`/wadmin/usermanagement/…`, Admin, antiforgery, local
    `returnUrl` + TempData flash).
- **Layers:** `IUserAdminService`/`UserAdminService` (Data, `Services/Users`: Identity managers + the
  **`UserProfiles`** table, display/first/last name, last login, soft-delete and invite stamps; the user type
  stays `IdentityUser`), `UserManagementGuards` (never leave no *active* Admin — Admin role, email
  **confirmed**, not locked, not deleted, so an invited Admin never counts; no self delete/lock/Admin
  removal/email change), and `IUserManagementModel` (Core, `Users`: emails via `IUserAccountEmails`, password re-entry,
  user-facing messages; used by the controller and the MCP `UserToolset`).
- **Rules:**
  - **Delete is soft** (flag + lock + stamp + revoke tokens; restorable); **purge** only after a soft delete
    (frees the email). The public ForgotPassword and ResendEmailConfirmation pages treat a soft-deleted user
    as absent (`IUserAdminService.IsDeletedAsync`; same answer, no email).
  - **Delete, purge and granting Admin** need the acting Admin's password (`CheckPasswordSignInAsync`,
    lockout on failure); MCP skips re-entry.
  - **Lock** = `IndefiniteLockoutEnd` (9999-01-01).
  - An **email change** unconfirms the account, mails a confirmation to the new address and a notice to the old;
    for a pending invitation it mails a **new invitation** instead (no notice). An Admin's own email is changed
    through Account → Email, never here; an email change of the last active Admin is refused.
  - **Built-in roles** Admin/Editor/User (`UserProfileRules`) are fixed; a role with members can't be deleted.
  - Session effects (lock, sign-out-everywhere, roles) apply at the next security-stamp validation (30 min).
- **Invitations:** passwordless unconfirmed user + email linking `/Identity/Account/AcceptInvitation` (sets
  the password and confirms the email). `InvitationTokenProvider` has its own lifespan
  (`UserManagement:InvitationLifetimeDays`, default 7, 1–90); the link dies once a password is set.
- **Sign-up:** self-registered and external-login users get the **User** role. `Identity:AllowRegistration=false`
  404s Register, hides its link, and blocks external account creation. ResendEmailConfirmation stays available
  (admin email changes unconfirm existing users).
- **`CmsSignInManager`** stamps `UserProfiles.LastLoginUtc` on every sign-in (not on `RefreshSignInAsync`).
- **`/wadmin` child pages:** `AdminContentController` routes use `{contentType:admincontenttype}`
  (`AdminContentTypeConstraint`: registered handler keys only, from the singleton `AdminContentTypeKeys`), so other `/wadmin/<segment>` URLs reach CMS
  pages. In admin mode `CMSRouteService.UpsertAsync` refuses a `/wadmin/<content type>` pattern
  (`IAdminRouteReservations`).
- MCP: `list_users`, `get_user`, `list_roles`, `invite_user`, `update_user`, `set_user_roles`, account email,
  security and delete/restore/purge tools, role CRUD.
- See [docs/architecture/08-identity-auth.md](docs/architecture/08-identity-auth.md) → User Management.

## Page Configuration and SEO

- **`PageConfiguration`** (Core, `Controllers/`) is the **optional** base of page configuration types
  (`GenericPageConfiguration` and the TestHost's three derive from it; `PageControllerBase<TConfig>` does not require it).
  Its fields (orders 1000+, after a type's own): **Search** `SeoTitle`, `MetaDescription`, `Keywords`, `CanonicalUrl`,
  `NoIndex`/`NoFollow`; **Social** `SocialTitle`, `SocialDescription`, `SocialImageNodeId` (`[ContentRelation("images")]`,
  Restrict); **Advanced** `Style` (custom CSS) and `Meta` (additional head tags). JSON only: no migration.
- **Layouts emit the head, not page views:** `<cms-page-head title-suffix=" - Site" />` (`PageHeadTagHelper`, Core
  `TagHelpers/`; `@addTagHelper *, WebWayCMS.Core`) replaces the layout's `<title>` (Presentation fallback `_Layout`,
  TestHost `_Layout`; a host `_Layout` adds it; admin/Identity layouts don't use it). `IPageHeadBuilder`/`PageHeadBuilder`
  (Core `Pages/`, scoped, both modes) reads `CMS:PageData`/`CMS:PageConfig`: title = `SeoTitle` → `ViewData["Title"]` →
  page title; canonical/`og:url` = an absolute http(s) `CanonicalUrl` → request path on `IPublicUrlBuilder`; OG falls
  back to the SEO values; social image = absolute `MediaUrl`; preview/snapshot requests get `noindex, nofollow` and no
  canonical; off a CMS page only the title. Values are attribute-encoded; `Meta`/`Style` are sanitized there.
- **Inherited config relations are one relation:** `ContentRelationRegistry.AddConfigDeclarations` declares a
  `[ContentRelation]` property once per declaring type (`ModelType` = the declaring type), so several config types can
  inherit `SocialImageNodeId`; two *different* properties with one name still collide.
- **`/robots.txt`** is `RobotsController` (Core, both modes, `[CmsRoute(IsReserved = true)]`): fixed `Disallow` of
  `/wadmin`, `/_preview`, `/Identity`, `/api`; a host's `wwwroot/robots.txt` wins (static files run before routing).
  No sitemap yet.
- See [docs/page-system.md](docs/page-system.md) → Page Head and SEO.

## Built-in Widgets Package

- The built-in **content** widgets — Content Block, Page Navigation (`Page`), Image, Article — and the **Log Viewer**
  live in the optional, self-registering **`WebWayCMS.Widgets`** RCL (references the umbrella; the umbrella does **not**
  reference it): view components (`WebWayCMS.Widgets.ViewComponents`), configurations
  (`WebWayCMS.Widgets.Configuration`), view models (`PageNavigationViewModel`/`Item`, the `Log*` models and
  `LogViewerRoutes`; `WebWayCMS.Widgets.Models`) and **all** their views (`view.*`, `list.*`, `admin.*`, `adminlist.*`,
  `edit.*`). `WidgetsModule` adds the assembly, registers `ArticleViewComponent` and `LogViewerViewComponent` as
  `IRoutableViewComponent`, and adds the assembly as a **content seed assembly**: its embedded
  `ContentSeed/widgets-pages.contentseed.json` seeds the `/wadmin/logs` page (a child of the CMS seed's Dashboard, via
  a cross-file `@seed:` reference). A host references the package to get them; the TestHost does.
- What stays in the core: the content types those widgets show (articles, article lists, images, content blocks,
  pages: models, DTOs, admin CRUD, shared view models), the admin's own widgets **RouteNavigation** (admin
  navbar), **Users**, **UserRoles** and the five **Dashboard** widgets (Presentation; views in Admin), and
  **Layout** and **Rich Text** (Presentation, with their views; configurations in `WebWayCMS.ContentZones.Configuration`),
  which the seeded Dashboard uses. Layout ships an `admin.*` view per variant (the `view.*` slots without the public
  `section`/`container` wrappers). `AdminPathPrefix` (Presentation) is public
  for the Page widget.
- Dropping the package from a database that used it leaves its registrations and zone items (no runtime
  handling; rendering such an item fails): deactivate/remove them first.
- `WidgetRegistrations.ConfigurationTypeName` (+ `PropertyDefinitionsJson`) is a **code-owned** column for widgets
  declared with `[ContentZoneComponent]`: the boot sync (`CmsWidgetRegistrationSeeder.Sync`) rewrites it, so a moved
  configuration class needs no migration. It stays admin-editable for manually created registrations.
- Tests: `tests/WebWayCMS.Widgets.Tests` (own copies of `ViewComponentHarness`/`WidgetComponentHarness`).

## Widget Render Modes

- Widget views are split by **render mode**: files are named `{mode}.{variant}.cshtml` (mode
  lowercase). Five fixed modes: `view.*` (public single item, the default), `list.*` (public list),
  `admin.*` (single item on an admin page), `adminlist.*` (list on an admin page), and `edit.*` (the
  admin zone editor, plain Bulma on a light canvas). Un-prefixed files are ignored by discovery.
  The point: the site can be styled independently of the admin while the same content still renders
  correctly inside the admin.
- **The mode is derived, never picked by the widget or a caller** (`WidgetViewComponent.GetContextMode`):
  `Edit` when the zone is in edit mode (the `ContentZone:RenderMode` ViewData set by
  `ContentZoneViewComponent`); otherwise admin vs. public from the request path
  (`AdminPathPrefix.Matches` — `/wadmin` on a segment boundary), and single vs. list from the item's
  **display mode**. There is no `config.RenderMode` override and no `Summary` mode.
- **Display mode** (`WidgetDisplayMode`: `Single` | `List`) is a per-item choice stored in
  `WidgetMetadata.DisplayMode`. Only widgets declaring `[ContentZoneComponent(SupportsList = true)]`
  may be `List`: the zone editor shows a Single/List toggle in the Add Widget modal and a Display
  Mode field in the settings (cog) dialog for them only, and `WidgetMetadataJson.Normalize` rejects
  `List` for any other widget (zone API, MCP, content seed). A stored `List` on a widget that no longer
  supports it renders as `Single`, and is grandfathered on writes: an update of an item already stored
  as `List` keeps it (only *newly* choosing `List` is rejected), and restoring a historical `List`
  version restores it as `Single`. `SupportsList` is a `WidgetRegistrations` column that
  `CmsWidgetRegistrationSeeder` syncs from the attribute on every boot for every registration, active
  or not, matching names case-insensitively (read-only in the admin).
- **Single and List have different configurators:** tag config fields with
  `[FormProperty(DisplayModes = WidgetDisplayMode.Single | List)]` (default both). The form
  endpoint `POST /wadmin/widgets/registry/{name}/form?displayMode=single|list` renders only that
  mode's fields; the zone editor merges the rendered fields over the stored JSON, so the other mode's
  values survive a switch. A list-capable widget branches its data loading on `DisplayModeFor(config)`.
- Mode-aware widgets derive from `WidgetViewComponent` and return `ModeView(config, model)`
  instead of `View(...)`; `RenderModeFor(config)` reports the active mode. The base resolves the view
  through `IWidgetViewResolver`, which it pulls from `HttpContext.RequestServices` on first use
  (no constructor plumbing). The derived class name drives the component name (strip
  `ViewComponent`), which must match the `[ContentZoneComponent]` registration and view directory.
- The per-mode fallback chain lives in `WidgetViewResolver.Resolve` (pure, unit-tested). Admin and
  edit modes **mirror the public variant name** (no admin/edit pickers): **View** `view.{ViewName}`→
  `view.default`→empty; **List** `list.{ListViewName}`→`list.default`→View; **Admin**
  `admin.{ViewName}`→`admin.default`→View; **AdminList** `adminlist.{ListViewName}`→
  `adminlist.default`→`admin.{ViewName}`→`admin.default`→List→View; **Edit** `edit.{ViewName}` (or
  `edit.{ListViewName}` in list mode)→`edit.default`→generic edit card. Empty/`"default"` always
  means the mode's default view.
- Widget configs derive from `WidgetConfiguration` (abstract base: the `ViewName` (Single) /
  `ListViewName` (List) view pickers + an attached `WidgetMetadata`; do not re-declare `ViewPicker`
  properties). View pickers list only the views that exist for the field's render mode; a stored
  value for a missing/renamed view stays selectable rather than being dropped.
- **Per-item metadata** is a `MetadataJson` column on the zone item (4000 chars, normalized to
  `"{}"`, null/whitespace on an item update keeps the existing value). Every write is validated and
  re-serialized through `WidgetMetadataJson.Normalize` (never stored verbatim). The zone editor's settings (cog)
  button edits it via `POST /wadmin/widgets/registry/{name}/metadata-form` (render the form) +
  `PUT /api/contentzones/items/{id}/metadata` (save); `ContentZoneModel` deserializes it into
  `WidgetMetadata` and attaches it to `config.Metadata` at render time.
- `ViewDiscoveryService` scans host view locations *and* compiled package application parts, so a
  host `{mode}.{variant}` file **shadows** a package view of the same name (host views are searched
  before RCLs) — how a host overrides a built-in widget's rendering. Only
  `/Views/Shared/Components/{name}/` is scanned (no `Areas/*`, no sibling folders): rendering trusts a
  discovery hit, so it must only report views the view engine can load. Scans are cached per instance —
  one shared instance outside Development, one per request in Development.
- The widget component name is MVC's (`ViewComponentConventions.GetComponentName`), so
  `[ViewComponent(Name = ...)]` is honoured by the base class, the seeder, and the view directory.
- The admin navbar renders `RouteNavigation` with `ViewName = "Navbar"` → `admin.Navbar.cshtml`. Don't
  ship navbar markup as `admin.default`: it would take over every admin-page `RouteNavigation` widget.
- **View naming:** un-prefixed view files are ignored (a host override not named `view.*` silently does not
  override), list rendering reads `ListViewName`, never `ViewName`, and unknown metadata keys
  (e.g. `EditViewName`/`SummaryViewName`/`AdminViewName`) are ignored on parse.
- **Routable widgets and display mode:** `IRoutableViewComponent.GenerateRoutesAsync(parentRoute,
  itemNodeId, displayMode, ct)` receives the item's *effective* display mode (a stored `List` counts only
  when the registration `SupportsList`; `RouteRegistrationService` computes it from the item's
  `MetadataJson`), so a widget can give its list items different routes (the TestHost `Faq` registers
  none for a list; the Article widget registers the same `{slug}` in both modes). Every CMS request carries a `slug` route value (the `{**slug}` catch-all puts the page
  path there), so a widget reads route values only via `WidgetViewComponent.IsOwnWidgetRoute(config)`
  (the matched `CMS:RouteData` route is owned by this item), and a list yields to another item's route
  with `IsWidgetRouteRequest()` (the matched route is a widget route, marked by its `ParentPageNodeId`
  data token; a route owned by one of the widget's **ancestor** items does not count, so a list nested in a
  single-item widget keeps rendering on that widget's own route). `ArticleViewComponent` (`WebWayCMS.Widgets`) and the TestHost `Faq` are the reference implementations.
  A route parameter may not use an ASP.NET reserved name (`action`/`area`/`controller`/`handler`/`page`):
  the transformer passes matched values through as route values, so e.g. `{page}` makes MVC look for a
  Razor Page and 404s. `CMSRouteService.UpsertAsync` rejects such patterns (use `{pageNumber}`).
- **Widget context (inherited fields):** a widget dropped into a parent widget's drop zone shows the parent's
  related content with no code on either side. A `WidgetContext` (ContentZones; immutable frames page → zone →
  item …) travels down the render tree in ViewData (`ContentZone:WidgetContext`): the page's outermost
  `ContentZone` starts it (the page as `pages` + its config relations), `WidgetViewComponent.ModeView` pushes an
  item frame (subjects: the content item its view model is or holds, **inferred** in Single mode, or one named with
  `ProvideSubject`; then its configured relations), each zone a zone frame. A `[ContentRelation]` config field bound
  to inherit is stored as `"{Field}@inherit": { "type": "faqs", "relation": "TopicIds" | null, "item"?: id }`
  (`InheritBindingJson`; attached as `WidgetConfiguration.InheritBindings`). Each zone resolves its items' bindings
  before rendering (`IWidgetInheritanceResolver`, both modes): nearest item/page frame with a subject of the type,
  one hop via `IContentRelations.GetTargetsAtReadContextAsync`; a many field gets every target, a single field the
  picked `item` or the first. The bound id is not stored and the field skips `Required`; writes check shape only
  (`WidgetInheritBindingJson.NormalizeAsync`). The config form (`?itemId=`/`?zoneId=`) offers
  `IWidgetInheritOptionsProvider` choices (item itself, then many relations, then single; with the related items)
  from the saved ancestors (`IWidgetAncestry`) as an Entity Picker **Select item / Inherit from parent** toggle +
  Item choice; a widget being **added** starts in inherit mode on the first option. A container's drop zone is
  edited in place only through its `edit.*` view (the generic edit card renders no zones → Unplaced panel).
  TestHost example: `/inherit`. See [docs/widget-system.md](docs/widget-system.md) → Widget Context and Inherited Fields.
- See [docs/widget-system.md](docs/widget-system.md) → Render Modes.

## Form Field Render Modes

- Form controls (`[CMSFormComponent]` view components) use the same `{mode}.{variant}.cshtml` convention
  with four fixed modes (`FormFieldRenderMode`): `write.*`, `read.*`, `adminwrite.*`, `adminread.*`.
  Read vs. write comes from `<form-fields mode>`; admin vs. public from the request path
  (`AdminPathPrefix.Matches`). It is derived, never passed by the caller (the tag helper invokes a
  control with just `field`).
- The shipped controls ship only `adminwrite.default` / `adminread.default` (Bulma). A site styles public
  forms by adding `write.default` / `read.default`. A field picks a variant with
  `[FormProperty(FieldViewName = "…")]`, which is unrelated to the ViewPicker's `ViewComponentName`/`RenderMode`.
- Fallback (`FormFieldViewResolver`, pure; each step tries `{mode}.{variant}` then `{mode}.default`):
  write → adminwrite; read → write → adminread → adminwrite; adminwrite → write;
  adminread → adminwrite → read → write. No view on the chain **throws** (a missing input would drop the
  value on save).
- `FormFieldViewComponentBase.FieldView(field, model)` is the render call for a control that builds its own
  view model. The resolver comes from `HttpContext.RequestServices`, so constructors stay as they are.
- Un-prefixed `Write.cshtml`/`Read.cshtml` are ignored; the form-component registry has no view-name columns.
- See [docs/form-control-system.md](docs/form-control-system.md) → Render Modes.

## Articles

- **Articles are a top-level content type** (`ArticleModel : AdminCrudModel<ArticleDTO>`, key `articles`,
  draft → publish like everything else; `WriteRoles` Admin + Editor). Each belongs to exactly one
  **article list** (`ArticleListModel`, key `articlelists`) through a **containment relation**:
  `[ContentRelation("articlelists", Kind = Containment, Required = true)] ArticleUpsertViewModel.ArticleListId`
  (relation name `ArticleModel.ListRelation`; there is no `ArticleListNodeId` column). Moving an article to
  another list is a new version, a draft until published. The Article List edit screen lists its articles (the
  generic children panel) and its **New Article** link preselects the list (`?ArticleListId=`).
- The relation binder rejects an empty/unknown list (field error on `ArticleListId`); the article save path
  rejects a slug another article's current draft already uses (slugs are global: the widget resolves
  `/{page}/{slug}` across every list).
- Admin entry point is **Article Lists** (`/wadmin/articlelists`, navbar Content → Article Lists); a list links
  to `/wadmin/articles?list={nodeId}` (`ArticleModel.ListQueryKey`), which filters the Articles index and
  preselects the list on **New Article**. Deleting a list deletes its articles in one transaction (the
  relation engine's containment cascade; an article moved to another list, live there, is not touched).
- **Public visibility follows the list:** the store's containment filter hides an article while its list is
  not visible in the same read context, so unpublishing a list hides its articles.
- The **Article widget** is list-capable: **Single** = the article named by the URL slug on the item's own
  `{slug:regex(^[a-z0-9-]+$)}` route, else the configured `ArticleId`, else nothing (`_NotFound` when a
  lookup was attempted and failed); **List** = the configured list (`ArticleListId`, `MaxItems`,
  `SortOrder` newest/oldest/title). A List item **owns the same `{slug}` route** and, on it, renders that
  article (only one from its own list; else `_NotFound`) with the `view.*` views — so a lone List widget's
  card links (`ArticleListViewModel.DetailBaseUrl` + `/{slug}`) work. It yields on another item's widget
  route. A List and a Single Article on one page claim the same pattern, so the page publish reports a
  route collision; use one per page. In a draft preview the cards link to the published page URL (no link
  if the page was never published). The widget is in the `WebWayCMS.Widgets` package (see Built-in Widgets
  Package) with all its views: `view.default`, `list.default`, `_NotFound`, `edit.default`.

## Content Seeding (JSON)

- A host (or a satellite content DLL) can ship a JSON file of serialized content that is discovered
  at startup and created/updated in the database, then published. **Admin mode only** (it dispatches
  through `IAdminHandlerRegistry`, which a rendering-only host lacks).
- **The CMS's own pages are seed content too** — there is no page seeder. Home (`/`, via an Explicit `routes`
  item in its `routeIds`), the `/wadmin` Dashboard and the `/wadmin/users` / `/wadmin/roles` pages with their
  widgets are entries in `WebWayCMS.Admin/ContentSeed/cms-pages.contentseed.json` (an `<EmbeddedResource>`; the
  admin assembly is a scanned seed assembly). A package's own pages ship in the package (`AddContentSeedAssembly`
  from its module; e.g. `WebWayCMS.Widgets` seeds `/wadmin/logs`). A new CMS page is a new entry there, never a new seeder or
  startup step. A rendering-only host seeds nothing (its admin host does).
  The seed **owns `/` and `/wadmin`** (no "URL taken" check): a host adapts the seeded Home rather than adding
  its own page at `/` (that collides and retries every boot), and turning seeding off leaves no Home/Dashboard.
- Three sources: embedded resources named `*.contentseed.json` in the scanned assemblies, `*.json`
  files under the `ContentSeed:Path` directory (default `contentseed`, content-root-relative), and
  explicit files via `IWebWayCmsBuilder.AddContentSeedFile` / `AddContentSeedAssembly`.
- Each item carries a stable Guid `id` (the *seed key*), `contentType`, optional `publish` (default
  true), and a camelCase `fields` object matching the type's upsert view model (`describe_content_type`
  is the authoring reference). `nodeId`/`expectedVersionNumber` are stripped from `fields`. An unknown
  `fields` key is refused (`ContentFieldMerger`, see MCP Server): the item is skipped with an Error log and retried every boot.
- Reuses the MCP dispatch generically (`IAdminHandlerRegistry` → `CreateEmptyUpsertViewModel` /
  `GetUpsertViewModelAsync` → `ContentFieldMerger.TryMerge` → `SaveUpsertAsync` → `PublishAsync`),
  so it inherits rich-text sanitization, required-field validation, and route writing on publish.
- Update rule: `JsonContentSeeder` hashes the item and re-applies only when the hash differs from the
  `ContentSeedRecords` ledger (keyed by seed id → generated `ContentNode.Id`). Admin edits survive
  reboots; a shipped content change takes effect. A failed save doesn't record the hash, so it retries. A
  top-level or page-zone item saved but not published is recorded with the **publish-pending** hash (the lowercase
  form of the uppercase-hex hash): the next boot retries only the publish (no re-save, so no new version per boot)
  unless the item changed or its node was deleted (a zone item: or it is no longer in its locator's zone).
- A string field (or a token inside a serialized-JSON string such as `configurationJson`) may reference
  another seeded item's generated node id via `@seed:{guid}`; `SeedReferenceResolver` resolves it through
  the ledger, and `SeedAsync` runs a deferred-retry pass so ordering never matters. Unresolved references
  (including cycles) are not saved or hash-recorded and retry next boot.
- **Zone items** are seeded too: an item with a `zone` locator (`{ "page": "@seed:…", "slot": "Main" }`,
  `{ "layout": "@seed:…", "slot": "Footer" }` for a page layout's zone, or `{ "item": "@seed:…", "slot": "Left" }` for a
  nested zone; the retired `{ "name": … }` form is skipped with a warning) and
  `contentType: "contentzoneitems"` is saved through the ordinary top-level dispatch with the locator's zone in
  its `contentZoneNodeId` field (created on demand; a `zone` locator on any other content type, the old
  `"contentzones"` form included, is skipped with a warning).
  Zone items apply after all top-level items (one shared retry loop), in file order per zone. **The page's
  own publish state is respected:** the seeder never publishes a page; on a live page only the
  `publish: true` items are published (`IPageModel.PublishZoneItemsAsync`, so admin drafts stay pending),
  on an unpublished page they stay drafts (a layout root the same, through `IPageLayoutModel.PublishZoneItemsAsync`).
  Owners are validated (existing page / page layout / zone item); a locator moved to another page is
  skipped with a warning. Fixtures must set `"isActive": true`.
- Gate it with `WEBWAYCMS_SKIP_CONTENTSEED=true` or `ContentSeed:Enabled=false`.
- See [docs/architecture/15-content-seeding.md](docs/architecture/15-content-seeding.md).

## Media Library and Images (bytea, content-addressed)

- Image bytes live in **Postgres `bytea`**, content-addressed by **SHA-256**, behind an
  `IMediaBlobStore` seam (`AddMediaStore<TStore>()` on `IWebWayCmsBuilder` swaps it; the default is
  registered with `TryAdd` so a host choice wins). Chosen because admin and rendering-only hosts
  share a *database*, never a filesystem.
- Three tables: `MediaBlobs` (catalog metadata, unversioned, `Hash` PK), `MediaBlobBytes`
  (`bytea`, split out so catalog queries never materialize megabytes), and `Images` (versioned
  `IVersionedContent` + `BlobHash`/`AltText`/`Caption`).
- Concurrent same-file uploads both succeed (the duplicate-key loser re-reads the winner's row, portable EF).
  Delete removes the catalog row in a transaction (reference re-check inside), then the bytes after commit
  (a failed byte delete leaves harmless orphan bytes). `Images.BlobHash` (`character(64)`) has a Restrict FK to
  `MediaBlobs.Hash`, so an image save racing a delete loses at the database: the delete then reports "still used",
  the image save (`ImageModel`, in an `ICmsTransaction`) "could not be found".
- **Bytes never touch a view model.** `ContentFieldMerger` JSON round-trips the whole upsert view
  model on every MCP update and seed apply, so `ImageUpsertViewModel` carries a `BlobHash` string
  and upload goes through `POST /api/media/upload` separately. Widget config is capped at 4000
  chars, so the Image widget stores a **`config.ImageNodeId` relation** (owned by the zone item's
  version), not a hash and not an id inside the config JSON.
- `ImageValidator` (`WebWayCMS.Core/Security/`) sniffs **magic bytes** (PNG/JPEG/GIF/WebP), rejects
  **SVG** outright, enforces the size cap, and parses dimensions from file headers — which is how
  the CMS stores width/height with **no imaging-library dependency**. EXIF is **not** stripped
  (deferred; GPS in phone photos is served verbatim).
- Serving is `GET /media/{hash}/{fileName?}` (`MediaController`, in Core so rendering-only hosts
  serve it), `immutable` cache + ETag + 304. `MediaUrl.For(hash, name, contentType)` appends the sniffed type's
  extension when the name lacks one, so a CDN (Cloudflare caches by extension) treats the URL as static. No CSP change needed — `img-src 'self'` covers it. The
  literal path outranks the `{**slug}` catch-all; `[CmsRoute("/media", IsReserved = true)]` also
  reserves the pattern.
- The admin picker is `FormImagePicker`, selected by **name** (`FormComponent = "ImagePicker"`) like
  `FormEntityPicker` — no `EditorType` enum change. `media-picker.js` uploads and writes back only
  the hash, keeping the admin form url-encoded.
- Seed files reference images with `@media:{path}` (`SeedMediaResolver`), resolved against the seed
  file's directory or its assembly's resources. MCP gets one read-only `list_media` tool; bytes
  deliberately do not travel over MCP.
- Config section `"Media"`: `MaxUploadBytes` (default 10 MB), `AllowedContentTypes` (matched against
  the *sniffed* type).
 - See [docs/architecture/16-media-and-images.md](docs/architecture/16-media-and-images.md).

## Caching (output + data read cache, cross-host generation stamp)

- **Two caches, one invalidation mechanism.** Anonymous public output (ASP.NET Core output cache)
  and Published-mode content/zone reads (`HybridCache` read-through inside `ContentStore<T>` /
  `IContentZoneService`; draft/admin/snapshot reads never cache) are both evicted by a **single-row
  cross-host generation stamp** (`CacheGenerations`, one row `Id=1 Value bigint`, created lazily).
  The admin and rendering-only hosts share a database, never a filesystem — the stamp is the shared
  invalidation channel. See [docs/architecture/18-caching.md](docs/architecture/18-caching.md).
- **Bump (writer side):** `PublicContentChangeInterceptor` (EF interceptor on `CmsDbContext`,
  registered before `AddDbContext`) asks `PublicContentChangeDetector.IsPublicChange` on every save
  and bumps the stamp at the **outermost commit** (saves inside a transaction flush at
  `TransactionCommittedAsync`; a rollback never bumps). The bump is one ADO upsert
  (`INSERT … ON CONFLICT … DO UPDATE SET "Value" = "Value" + 1 RETURNING`, missing row created at 1
  — a missing row reads as 0, so a first write must still move the stamp), run on a fresh scope
  (`ScopeRunner`) post-commit. `PublicContentChangeDetector` bumps only for changes a visitor can
  see: a version added/modified/deleted at `Published` (a modified one only on a *real* column
  change — flipping only `IsCurrentDraft` when minting a draft on a live item does not), any
  `ContentNode` change, any `CMSRouteDTO` change, and relations added/removed from a live published
  version. Drafts, change sets, snapshots, seed ledger, media, Identity rows never bump. A failed
  bump calls `AdvanceLocal()` (moves only the local epoch in `Key` = `{Current}.{localEpoch}`, never a
  stamp value the DB didn't issue) so the writer's host evicts. Sync `SaveChanges`/`Commit` are hooked too.
- **Listen (reader side):** `CmsCacheGeneration` is a forward-only process-local counter (raises
  `Changed` at most once per value; cache keys/vary use its `Key`). `CmsCacheInvalidation` subscribes in its constructor and
  evicts output cache tag `cms-public`, data cache tag `cms-content`, and the four in-memory
  registries (routes/widgets/page types/form components) — each step independent, none may fail the
  write. **It is a lazy singleton nothing else resolves, so `UseWebWayCms*` calls
  `GetRequiredService<CmsCacheInvalidation>()` at startup** — otherwise the subscription never
  happens and generation advances evict nothing.
- **In-memory registries** (routes 60 s; widgets, page types, form components 5 min) share `RegistryCache<T>`
  (Data `Services/Registrations`): async shared loads behind a `SemaphoreSlim` (request paths use the async getters;
  sync getters only where a caller cannot await), an invalidation during a load leaves it stale, and a failed load
  serves the last good snapshot. `IAdminRegistryHandler` is async (`GetAllAsync`/`GetPropertiesAsync`/`GetFormAsync`).
- **Cross-host:** `CacheGenerationMonitor` (BackgroundService) polls the stamp every
  `Caching:GenerationPollInterval` (default 5 s, 0 = off) and advances — how rendering-only hosts
  see admin-host publishes. A failing poll is logged and skipped; TTLs are the backstop.
- **Output cache policy** (`CmsPublicOutputCachePolicy`, attached via `OutputCacheOptions.AddBasePolicy` —
  the middleware never reads policies from DI; `CacheRequestAsync` sets `AllowCacheLookup`/`AllowCacheStorage`
  with `EnableOutputCaching`, or nothing is looked up or captured): anonymous
  200 GET/HEAD on public paths only; key varies by generation `Key` (`VaryByValues["gen"]`) so a
  bump moves the key before the tag eviction lands, plus `QueryKeys = "*"`; tag `cms-public`.
  Excluded paths (segment boundary): `/wadmin`, `/_preview`, `/Identity`, `/api`, the MCP path,
  `/media`, `/_content`, `/.well-known`, the health paths. Store-time re-checks: not a static asset (endpoint has a
  `StaticAssetDescriptor`), 200, no `Set-Cookie`, no `no-store`/`private`,
  generation unmoved, and the request was not turned into a draft/snapshot read while rendering
  (the route transformer can mark those after `CacheRequestAsync`). Middleware order:
  `UseAuthentication` → `UseOutputCache` → `UseRouting` (a hit skips the transformer/rate limiting
  — safe because only anonymous 200s are stored).
- **Static assets are fingerprinted at build time** (`MapStaticAssets()` in `MapCmsEndpoints`, plus
  `WithStaticAssets()` on `MapRazorPages`/`MapControllers`): the SDK's `{ApplicationName}.staticwebassets.endpoints.json`
  maps every host `wwwroot` and RCL `_content/**` file at `name.{hash}.ext` with `max-age=31536000, immutable`, an ETag and
  (on publish) gzip/brotli variants. A `~/` `<link>`/`<script>` with `asp-append-version="true"` (every CMS view has
  it) renders the fingerprinted URL, on CMS pages from the dynamic route too. `UseStaticFiles` stays before routing as
  the fallback for plain names and runtime-only files. With no manifest (e.g. a test host; `MapStaticAssets` throws on
  a missing one) both are skipped and `asp-append-version` falls back to a runtime `?v=` hash.
- **Data read cache:** `IContentReadCache.GetOrCreateAsync` is the read-through seam
  (`ContentStore.PublishedCachedAsync`, `ContentZoneService.PublishedCachedAsync`); keys are
  `{typeKey}:{suffix}:{culture}:{segment}:{site}` / `zonesvc:{suffix}:{culture}:{segment}:{site}`, prefixed with
  the generation `Key` (`cms:{gen}:{key}`) so a factory racing a publish lands under a dead key.
  **No caching while a transaction is open** (`CmsDbContext.HasOpenTransaction`): an in-transaction
  read may see uncommitted writes (a rollback never bumps) and must see its own writes.
  A factory exception propagates (original stack); a caller cancellation propagates without bypassing;
  a cache-side serialization failure logs once and bypasses the type for the process lifetime.
- **Config** (`"Caching"` section, `CacheOptions`, validated at startup): `Enabled` (default true —
  when false the stores stay registered but `NullContentReadCache` is used and no policy/poller
  runs), `OutputCacheExpiration` (10 min), `DataCacheExpiration` (10 min), `GenerationPollInterval`
  (5 s). Ranges: expirations 1 s–1 d, poll 0–10 min.
- **Staleness:** other hosts see a publish within one poll interval; TTLs bound every failure mode.
  **Direct SQL writes (bypassing the interceptor) do not invalidate** — stale until the next public
  write or TTL, by design. The stamp row has **no `HasData` seed**: host migration contexts exclude
  the table, but EF still diffs seed data of excluded tables (a spurious host migration would be
  demanded). The integration host (`scripts/StartIntegrationHost.sh`, admin on 45847 + rendering-only
  on 45854, one DB) verifies the full loop e2e.

## Logging (database log, provider-neutral)

- `UseCmsSerilog()` writes to the console, a rolling `Logs/log-.txt` file (outside containers) **and the database**
  (table `LogEntries`, both modes; `MachineName` tells the hosts apart). Nothing but the adapter knows Serilog, and
  nothing knows the database provider: **Serilog → `SerilogLogEntrySink`** (the only Serilog-aware type: `LogEvent` →
  framework-neutral `CmsLogEntry`, MEL `LogLevel`, strings unquoted like `{Message:lj}`) **→ `ILogEntryQueue`**
  (`LogEntryQueue`: `DatabaseLogging:MinimumLevel` filter, bounded, drops rather than blocks) **→ `LogEntryFlushService`**
  (batches every `FlushInterval`, a scope per write) **→ `ILogEntryStore`** (`EfLogEntryStore`, portable LINQ only;
  `TryAdd`, so a host's store wins). Contracts live in Data `Services/Logging`; queue/flush/options/adapter in the
  umbrella `Logging/`. Replacing Serilog = a new adapter feeding the queue; replacing storage = a new `ILogEntryStore`.
- **Recursion guard:** each store write runs inside `LogWriteScope` (AsyncLocal); the adapter and the queue refuse
  anything logged on that flow, so EF's own logs of a log write never loop. A failed write drops its batch and is
  reported once per failure streak on stderr; logging never fails the app. Startup/migration logs wait in the queue
  and are written once the flush service starts (after migrations).
- Config `DatabaseLogging` (`DatabaseLoggingOptions`, `ValidateOnStart`): `Enabled` (true), `MinimumLevel` (Warning;
  Serilog's own level/overrides apply first), `BatchSize` (100), `FlushInterval` (2 s), `QueueLimit` (10 000).
  **No pruning**: rows accumulate.
- Read through `ILogEntryStore` only: the **`/wadmin/logs`** page (**LogViewer** widget and its seed page, both from the
  optional `WebWayCMS.Widgets` package, so a host without it has database logging and MCP but no Logs page; Admin only; List = filters `?level=`/`?from=`/`?to=` (UTC)/`?q=`, `?skip=` paging, owns
  `entry/{logId:long}` for the detail) and MCP `list_logs` / `get_log`. (The widget is not named "Logs": `.gitignore`
  ignores every `**/Logs/` folder.) CMS routes support a `long` inline constraint.
- See [docs/architecture/07-cms-bootstrap.md](docs/architecture/07-cms-bootstrap.md) → Database logging.

## Testing

- Test projects live under `tests/`, one per source project (NUnit + NSubstitute). Each references
  only its own source project and mocks cross-project dependencies, so it runs independently.
- Coverlet enforces **100% line + branch** coverage per project on every `dotnet test` run
  (configured in `tests/Directory.Build.props`); the build fails if a project drops below 100%.
- EF-backed data services are tested against the EF Core InMemory provider; everything else uses
  NSubstitute mocks. Coverage excludes generated EF migrations, the scaffolded ASP.NET Identity
  Razor Pages, and the database/Identity-seeding + migration orchestration in
  `WebWayCMS/Startup/` and `WebWayCMS/WebWayCmsApplicationBuilderExtensions.cs` (`[ExcludeFromCodeCoverage]`; validated by running the app).

## MCP Server

- `WebWayCMS.Mcp` exposes the admin feature set (content CRUD, child entities, version history,
  registries) to AI agents over MCP. The child tools are generic over containment: `list_children`,
  `create_child`, `reorder_children`, `move_child` take `parentType` + `parentKey` (node id) + `childType`
  (+ `relation` when the child type has several containments to that parent); `get_child`, `update_child`,
  `delete_child`, `list_child_versions`, `restore_child_version`, `delete_child_version` take `childType` + id.
  `list_logs`/`get_log` read the database log (Admin, read-only); `list_active_editors` lists the open admin editors.
  `list_content_types` reports each type's `childTypes`. `list_content`/`list_secondary_content` take `skip`/`take`
  (default 50, max 200) and return `{ items, total, skip, take }`, newest first, via `IAdminCrudHandler.GetApiListPageAsync`
  (`AdminCrudModel`: the store page titled by `PickerTitle`, so override `PickerTitle`, not `GetApiListAsync`, to change
  titles; the interface default pages `GetApiListAsync` in memory). `ContentFieldMerger.TryMerge` (Core, shared with the seeder)
  refuses a `fields` key the upsert view model has no property for (case-insensitive, by the serializer's property list,
  so get-only keys from `get_content` round-trip), with a "did you mean" hint (`ContentFieldSuggester`); nothing is saved. Its tools delegate to the same `IAdminHandlerRegistry` /
  `IAdminCrudHandler` dispatch the admin UI uses, so every current and future content type is covered
  generically — there is no per-type tool code.
- Wired into the host in `WebWayCMS/ServiceCollectionExtensions.cs` (`AddWebWayCmsMcp`, called from
  `AddWebWayCmsAdmin`) and mapped in `WebWayCMS/Startup/CmsMiddlewarePipeline.cs` (`MapWebWayCmsMcp`, called from the
  admin pipeline only — a rendering-only host never maps it). Built on the official
  `ModelContextProtocol.AspNetCore` SDK.
- **Opt-in via config** (`"Mcp"` section): set `Enabled: true`; the endpoint is mapped at `Path` (default `/mcp`).
  **There is no shared key**: every caller sends `Authorization: Bearer <token>` with a
  **per-user personal access token** (`ApiTokens` table, `IApiTokenService`/`ApiTokenService` in Data: `wwc_` + 32
  random bytes, only the SHA-256 stored, optional expiry, revoke = `RevokedUtc`, `LastUsedUtc` at most once a
  minute). An Admin issues/revokes their own on **Identity → Manage → API tokens** (`ApiTokens.cshtml`, Presentation;
  plaintext shown once with a `.mcp.json` snippet); Admins revoke anyone's at `/wadmin/apitokens`
  (`AdminApiTokensController`, navbar Advanced). The token service is admin-mode only.
- **The token acts as its user** with the user's current roles: `McpTokenAuthenticationHandler` (scheme `McpToken`,
  never a default, so cookies can't reach `/mcp`; a locked-out or email-unconfirmed user's token is refused) builds the
  principal via `IUserClaimsPrincipalFactory`, so MCP writes
  get a real `CreatedBy`. The endpoint policy requires the **Admin** role (mirrors the Admin-only UI), and every write
  tool also checks its type's `WriteRoles`/`PublishRoles` via `IMcpCaller` + `RoleAccess.Allows` (Core; the rule
  `AdminContentController` uses: null ⇒ Admin; child tools check the child type; page-history writes need Admin).
  Responses follow the MCP resource-server shape: 401 + `WWW-Authenticate: Bearer [error="invalid_token",]
  resource_metadata=…`, 403 `insufficient_scope`, and `AddMcp()` serves `/.well-known/oauth-protected-resource`
  (no authorization servers). `McpAuthFailureThrottle` answers 429 to a failed token after 10 failures per IP per minute (checked only
  after validation fails, so valid tokens from that IP still work).
- **Seed tokens:** `Mcp:SeedTokens` (`UserEmail`/`Name`/`Token`, ≥32 chars) are upserted at boot by `McpTokenSeeder`,
  only in Development unless `Mcp:AllowSeedTokensOutsideDevelopment` is set. A revoked seed plaintext stays
  revoked (`ApiTokenService.RevokedSeedTokenMessage`, logged as a warning); configure a new token instead. The integration host
  (a separate repo at [WebWayCMS.TestHost](https://github.com/MrSpicer/WebWayCMS.TestHost)) seeds a throwaway
  localhost token for the seeded admin (its compose runs as Production, so it sets the opt-in).
- To connect Claude Code to a running instance, add to `.mcp.json` once the server is enabled:
  `{ "mcpServers": { "webwaycms": { "type": "http", "url": "https://localhost:7046/mcp",
  "headers": { "Authorization": "Bearer <your token>" } } } }`.
- The SDK/transport wiring (`McpServiceCollectionExtensions`, `McpApplicationBuilderExtensions`,
  `McpTokenAuthenticationHandler`) is `[ExcludeFromCodeCoverage]` and validated by running; the toolset
  logic (role checks included), `HttpMcpCaller`, the throttle and `ApiTokenService` are unit-tested to the 100% gate.

## CKEditor License

- The admin rich-text editor is CKEditor 5, loaded from `https://cdn.ckeditor.com/ckeditor5/46.1.1/`
  by `WebWayCMS.Admin/Views/Shared/_LayoutAdmin.cshtml`. The CDN stylesheet and UMD bundle are emitted
  on every admin page, so any rich-text field gets the editor. Both carry
  SRI hashes (`integrity`, `crossorigin="anonymous"`); an upgrade needs new hashes and a new
  `CspPolicyBuilder.CkEditorScriptSource`.
- **The license key is supplied by the host**, from the `"CKEditor"` config section:
  `CKEditor:LicenseKey`. There is no options class and no DI wiring — `_LayoutAdmin.cshtml` injects
  `IConfiguration` and emits the value into a `<meta name="ckeditor-license-key">` tag, which
  `WebWayCMS.Admin/wwwroot/js/admin.js` reads client-side (falling back to
  `window.__APP_CONFIG__.ckEditorLicenseKey`). Empty or missing ⇒ no editor: the CDN build has no evaluation mode (`create()` throws
  `license-key-missing`), so rich-text fields stay plain textareas and `admin.js` warns once.
- `admin.js` turns **every** `textarea.rich-text-editor` into an editor on load; a script that inserts a
  form later (`PageUpsert.js` page config fields, the zone editor's widget form in `edit.js`) calls
  `WebWayAdmin.initRichTextEditors(container)`. Each editor writes its HTML back to the textarea on every change
  and fires a bubbling `input` event, so form posts and `serializeDataProps` read current content; an editor
  whose textarea left the DOM is destroyed on the next call. CSP `connect-src` admits
  `CspPolicyBuilder.CkEditorLicenseEndpoint` (`https://proxy-event.ckeditor.com`) for license validation.
- The meta tag exists specifically so the key never needs an inline `<script>`, which would force
  `'unsafe-inline'` into the CSP `script-src`.
- A CKEditor license key is a JWT that ships to the browser regardless, so it is not a server-side
  secret in the way an MCP personal access token is.

## Security

- **Rich-text sanitization:** CKEditor HTML is sanitized server-side on save (`RichTextSanitizer` in
  `WebWayCMS.Core`, using `HtmlSanitizer`/`Ganss.Xss`; library defaults plus the `class` attribute, which CKEditor's
  General HTML Support keeps). It runs generically at the top-level save choke
  point (`AdminCrudModel.SaveUpsertAsync` → `SaveUpsertCoreAsync`), covering both the admin UI and the
  MCP tools, on every `string`
  property marked `[FormProperty(EditorType = EditorType.RichText)]`.
  Stored content is therefore safe to render with `@Html.Raw`. Zone-item widget config JSON is outside
  that choke point, so every zone-item write (zone editor API + `ContentZoneItemModel`) runs
  `WidgetConfigurationJson.SanitizeAsync`: it rewrites only the config type's RichText values in place
  (other keys kept, unreadable JSON fails closed to `{}`) and rejects a payload over the 4000-char
  column limit with a friendly error (`WidgetConfigurationJson.LengthError`, same guard on the page's
  `ConfigurationJson`). The same write runs `WidgetConfigurationJson.ValidateAsync` (the widget registry's
  `IsRequired`/`Min`/`Max`/`MaxLength`/`Pattern` checks, on the payload **before** relation ids are stripped, for
  the item's effective display mode only — `WidgetMetadataJson.EffectiveDisplayMode`; an empty payload is checked
  as `{}`) and `ExtractRelations`,
  which removes the configuration type's `[ContentRelation]` ids and stores them as `config.*` version
  relations; page configuration JSON goes through the same extraction in `PageModel`. `ModelValidator`
  enforces the `FormProperty` bounds (required, min, max, max length, pattern) on content-type upsert
  fields at the top-level choke point. The bounds are one implementation, `FormPropertyConstraints` (Forms),
  shared with both registries; `Pattern` has HTML `pattern` semantics (empty passes, whole-value match, 1 s timeout). The raw page-head TextArea fields
  (`PageConfiguration.Meta`/`Style`) are neutralized at render time by `HeadMarkupSanitizer`
  (in `PageHeadBuilder` for `<cms-page-head>`, via `SanitizedForRender()` for the generic admin page; `<meta>`/`<link>`
  allow-list; CSS verbatim except `</` → `<\/`).
  **Required-field validation**
  (`ModelValidator`, also `WebWayCMS.Core/Security/`) joins sanitization at
  `AdminCrudModel.SaveUpsertAsync` (plus the CMS-route and zone-item save paths), so a
  field `describe_content_type` advertises as `required` is actually enforced on MCP writes.
- **Form attribute encoding:** all HTML input attributes are built by `FormAttributeBuilder`
  (`WebWayCMS.Forms/Forms/FormAttributeBuilder.cs`), which encodes every value exactly once via
  `HtmlEncoder.Default` across 16 view components. Views emit the result with `@Html.Raw`, so
  double-encoding bugs cannot creep in through per-view string concatenation.
- **Content-Security-Policy** is emitted by the middleware in `WebWayCMS/Startup/CmsMiddlewarePipeline.cs` and is
  **host-configurable via the `"Csp"` config section** (`CspOptions`): `Enabled` (default true),
  `ReportOnly` (default false), a `Directives` map and `FormActionSources`. The CMS ships secure defaults that keep the
  admin UI working (CKEditor/FontAwesome CDNs; Bulma is served locally from
  `_content/WebWayCMS.Presentation/css/bulma.min.css`); a host overrides or adds individual directives,
  and directives it does not mention keep the CMS default (set a directive to empty to drop it). The
  default `script-src` allows no `'unsafe-inline'`, so keep admin scripts in files, not inline
  `<script>` blocks. Framing is denied everywhere (`X-Frame-Options: DENY`, `frame-ancestors 'none'`)
  **except** responses under `/_preview` (`PreviewConstants.PathPrefix`), which send `SAMEORIGIN` /
  `frame-ancestors 'self'` (`CspPolicyBuilder.BuildForPreview`; a host `frame-ancestors` override still
  wins) so the page zone editor can embed the draft preview. The policy string is built by the unit-tested `CspPolicyBuilder`.
  `script-src` admits only the pinned CKEditor release path (`CspPolicyBuilder.CkEditorScriptSource`), and
  `form-action 'self'` limits form posts to the site plus `CspOptions.FormActionSources`, to which
  `CmsIdentityRegistration` adds each **configured** external login provider's origin (the provider redirect
  after the site's sign-in POST is checked against `form-action`).
- **Public base URL:** every absolute link that leaves the request (account emails: invitation, confirm, reset;
  MCP `resource_metadata`/`resource` and the API-token `.mcp.json` snippet) is built by `IPublicUrlBuilder`
  (`WebWayCMS.Core/Hosting`) on `PublicUrl:BaseUrl` (`PublicUrlOptions`), never the client-chosen `Host` header (a
  forged `Host` on ForgotPassword would otherwise mail a valid reset token on an attacker's link). Required
  outside Development (`ValidateOnStart`); in Development an unset value falls back to the request. Identity pages
  pass `Url.Page(...)` to `AbsoluteFromRequestPath`. The TestHost compose sets it per host.
- **No conventional route:** `MapCmsEndpoints` maps no `{controller}/{action}` route, so page controllers (no
  attribute routes) are reachable only through CMS routes (the transformer's published/visibility/preview checks).
- **Account guards outside user management:** `Manage/DeletePersonalData` re-checks the password with
  `CheckPasswordSignInAsync(lockoutOnFailure: true)` and refuses the last active Admin
  (`IUserAdminService.CanSelfDeleteAsync`). The `AdminUser:*` seed only **creates** the first admin (with the
  Admin role); an existing account is never re-granted Admin, and a boot that finds it warns to remove the password.
  A failed create (e.g. a password that fails the policy) fails startup with Identity's errors as the message; a
  failed role grant removes the new account first so the next boot retries.
- **Data Protection keys live in the database** (both modes, `CmsDataProtectionRegistration`):
  `PersistKeysToDbContext<CmsDbContext>` (`DataProtectionKeys`, `CmsDbContext : IDataProtectionKeyContext`) under
  `DataProtection:ApplicationName` (default `WebWayCMS`; `PersistToDatabase=false` leaves the framework default), so
  cookies, antiforgery tokens and emailed invite/reset/confirm links survive a redeploy and work on every host. Keys
  are stored unencrypted (a host adds `ProtectKeysWith*`). `ExcludeCmsOwnedTablesFromMigrations` also excludes the
  Data Protection EF assembly's entity, since it is not in the CMS or Identity assembly.
- **Health checks** (both modes, `CmsHealthCheckRegistration`, `HealthChecks` section / `CmsHealthCheckOptions`):
  anonymous `/healthz/live` (no checks) and `/healthz/ready` (`AddDbContextCheck<CmsDbContext>`, tag `ready`; 503 when
  the DB is down), plain text, no-store, excluded from the output cache, mapped first in `MapCmsEndpoints` (literal
  routes outrank the CMS catch-all). Startup finishes before the host listens, so ready also means "booted". The
  TestHost compose probes `/healthz/ready` for both hosts.
- **Forwarded headers** are trusted from loopback only by default; a host behind a remote proxy sets
  `ForwardedHeaders:KnownProxies`/`KnownIPNetworks`, or `TrustAllProxies` (for a proxy in its own
  container with no fixed address).
- **Auth rate limiting:** the Identity login/register/password-reset/external-login/passkey endpoints are
  throttled per client IP **and per endpoint family** (`AuthRateLimiting`, wired via
  `AddRateLimiter`/`UseRateLimiter`); returns HTTP 429 over the limit. The budget is the `AuthRateLimiting`
  config section (`AuthRateLimitOptions`: `PermitLimit` default 5, `WindowSeconds` default 60, each ≥ 1 and
  capped at 10 000 / 86 400, `ValidateOnStart`); the integration host raises `PermitLimit` to 100 for its account e2e. The second-factor endpoints
  (`LoginWith2fa`, `LoginWithRecoveryCode`, Manage `EnableAuthenticator`/`TwoFactorAuthentication`) are
  limited too — segment-boundary matching keeps them distinct buckets from `/Login`.
- **Email:** `IEmailSender` is the one email API (account mail and a host's general mail).
  `SmtpEmailSender` (BCL `SmtpClient`) is registered unconditionally; it throws naming the missing key when a
  send is attempted without `Smtp:Host`/`FromAddress`; a host-registered `IEmailSender` wins. The account pages
  send through `EmailSenderExtensions.TrySendEmailAsync`, so a send failure is logged (the account id when the
  caller knows it, else the recipient; plus the subject and the thrown error — never the body) and the flow
  continues.
  `RegisterConfirmation` is scaffolded (no user lookup, no raw link). The TestHost compose runs smtp4dev
  (UI/API `:45852`, SMTP `:45853`) and its Playwright `account.write.spec.ts` reads the mail from it.
- **Identity hardening:** explicit account lockout (5 attempts / 15 min) and auth-cookie flags
  (`HttpOnly`, `Secure=Always`, `SameSite=Lax`) are set in `ConfigureAuthorization`. The auth cookie's lifetime
  is the `AuthCookie` section (`AuthCookieOptions`: `LifetimeHours` default 8, 1–720, `ValidateOnStart`;
  `SlidingExpiration` default true) — the ticket lifetime and the "Remember me" cookie's expiry. `Lax` (not
  `Strict`) is required so OAuth sign-in redirect chains are not treated cross-site; it still withholds
  the cookie on cross-site POSTs, which is what keeps the passkey minimal-API endpoints safe without
  antiforgery middleware.

## Code Conventions

- File-scoped namespaces, nullable reference types enabled
- **One top-level type per file** (class, record, interface, enum, struct, delegate), the file named after the
  type; an interface and its implementation are separate files; tests included. Nested types are fine.
- **Infrastructure is generic, never per feature.** Don't add a seeder, registry or startup step for one area
  (e.g. "user management pages"); extend the generic mechanism (JSON seed data, handler registry, …) instead.
- Private fields: `_camelCase`; async methods: suffix `Async`
- ViewModels: `{Name}ViewModel.cs`; DTOs: `{Name}DTO.cs` (in `Data/Models/`)
- Constructor injection with `?? throw new ArgumentNullException(nameof(...))`
- Fallible operations return `(bool Success, string? ErrorMessage)` tuples
- Async methods include `CancellationToken ct = default`
- Logging: `Serilog.Log.ForContext<ClassName>()`
- Controller routing: attribute-based with `[Authorize]`, `[ValidateAntiForgeryToken]`
- Test naming: `MethodName_Scenario_ExpectedBehavior`, NUnit constraint model (`Assert.That(...)`)
- Import order: System > Microsoft > Third-party > Project
- Configuration form fields use `[FormProperty]` attribute with `EditorType` enum
- Admin scripts exist in two places: the `Views/**/{edit,drag,PageZonesEdit,PageUpsert,form-components,relation-modal,relation-children}.js`
  sources and the `wwwroot/js/*` copies the `CopyViewScripts` MSBuild target generates on every build.
  Edit only the `Views/**` source — a hand-edit to a `wwwroot` copy is silently reverted by the next build.
  All admin styles are SCSS in **Presentation** (`WebWayCMS.Presentation/Styles/`, so the Identity layout serves its
  own asset): `admin.scss` (partials in `Styles/admin/`, in cascade order; `_variables.scss` feeds the `--admin-*`
  custom properties) and `content-zone-edit.scss` are compiled (compressed) into Presentation's `wwwroot/css/admin.css` /
  `content-zone-edit.css` (`~/_content/WebWayCMS.Presentation/css/…`) by its `CompileSass` target on every build
  (`npx sass`, Node needed); never hand-edit the CSS. The generated files stay committed (the `wwwroot` glob is evaluated
  before any target runs). Both targets run `BeforeTargets="BeforeBuild"`, ahead of the static web asset targets, so the
  build-time fingerprint/ETag/length matches the generated file; keep them there.
  Shared client helpers live on `window.WebWayAdmin` in `wwwroot/js/admin.js` (loaded first by `_LayoutAdmin`):
  `token()` (the layout's `csrf-token` meta), `request`/`fetchJson`/`fetchText` (antiforgery header, `{ json }`
  bodies, throw the server's `{ error }`), `ready`, `isEmptyGuid`, `initRichTextEditors(container)`; `admin.js` also handles every
  `form[data-confirm]`. Use them instead of a local token lookup or fetch wrapper. A view-level script that runs
  before the layout's scripts (the zone editor's) loads with `defer`.
- **Admin screens are built from shared partials** in `WebWayCMS.Admin/Views/Shared` (models are records in
  `WebWayCMS.Admin/Models/Partials`, namespace `WebWayCMS.Admin.Partials`): `_AdminPageHeader` (crumbs, title,
  node id/subtitle, "New …", actions), `_EmptyState`, `_RowPublishToggle`, `_RowMenu` (⋯ menu: extra items,
  Version history, Delete via the shared modal) and `_UpsertForm` (validation summary, `returnUrl` round trip via
  `AdminReturnUrl.Resolve`, `<form-fields>`, `_UpsertPublishActions` or Save, Cancel). Extra markup goes in as
  Razor templates (`ItemsBefore = @<a …>…</a>`). Flash messages use `TempData.FlashSuccess/FlashError/Flash`
  (`FlashKeys`); local return URLs use `Url.LocalOrDefault`.
- The admin is deliberately **dense**: `_LayoutAdmin` sets `<html class="admin-html">` (14px base) and
  `admin.css` → "Density" (Presentation `Styles/admin/_density.scss`) tightens Bulma's variables under `.admin-shell`. An admin page header is one row:
  `.admin-page-header` > `.admin-page-title-row` > `.admin-page-heading` (the ancestor crumbs in a `.breadcrumb`,
  no `is-active` crumb, then `<h1 class="title is-5">`; CSS draws the separator) plus any `is-small` actions.
  The body is `<div class="container[ is-fluid] admin-page-body">`, not a `<section class="section">`.
- `TempData["Success"]`/`TempData["Error"]` flashes are rendered once by `_LayoutAdmin` (above the page header,
  not in a modal frame) for every admin view; views must not render them again.
- **Identity pages wear the admin shell.** `_IdentityLayout` (Presentation) loads `admin.css` (Presentation's own asset), sets `admin-html`/`admin-shell identity-shell`, and renders the one-row page header from
  `ViewData["Title"]` (plus an optional `ViewData["IdentityCrumb"]`/`IdentityCrumbUrl` crumb), so pages render only
  their body: `<div class="container is-fluid admin-page-body">` for `Account/*`, bare content for `Account/Manage/*`
  (`Manage/_Layout` adds the "Account" crumb and the `_ManageNav` sidebar). There is **no navbar** on Identity
  pages (no admin navbar, no login/logout bar). `Account/_StatusMessage` and `Manage/_StatusMessage` override the package's Bootstrap alerts. Pages still served
  by the Identity UI package (e.g. Manage/Email, LoginWith2fa) get the shell but keep their Bootstrap markup.

## rules
 - after finishing work check to see if documentation needs to be updated to reflect the changes
 - Do not Remove todo notes from the code unless the todo has been completed. If you are unsure. ask
 - If Tests fail that were previously passing, do not modify those tests without permission from a human
 - When multiple good options exist ask the user which they would prefer
 - always ask clarifying questions when planning if you have any uncertainty.
 - Do not use JQuery.
 - Get confirmation from a human before using any external library or code.
 - Do not commit work
 - The very last thing you should do before existing work is reread the plan and ensure that all steps have been completed and all verification prescribed by the plan was actually done.
 - ALWAYS call cognitive_store after discovering anything worth remembering across sessions. Do not wait for permission.
