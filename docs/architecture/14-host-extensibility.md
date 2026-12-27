# Area 14: Host Extensibility (EF Tables, Migrations, Content Types)

**Namespaces:**
- `WebWayCMS` — `IWebWayCmsBuilder`, `WebWayCmsBuilder` (internal), `ServiceCollectionExtensions`
- `WebWayCMS.Data.DbContexts` — `ICmsModelExtension`, `AssemblyModelExtension`, `DelegateModelExtension`, `CmsEntityContextAttribute`, `CmsDbContext`, `CmsExtensionDbContext<TSelf>`, `AccountsDbContext`, `AccountsExtensionDbContext<TSelf>`, `CmsModelCacheKeyFactory`, `ContentModelConfiguration`
- `WebWayCMS.Startup` — `CmsAssemblyCatalog`, `CmsMigrationsContextCatalog` (internal singletons)

**Consumed by:** a package host's `Program.cs`

---

## 1. Overview

A host consuming WebWayCMS as a NuGet package can declare a new EF-backed content type, with its own
table, entirely in its own project — with zero CMS source changes. (A type that needs no table of its own
can instead store extra data in `ContentVersion.CustomFields`.)

## 2. Two Independent Halves

The seam has two halves, which keep the CMS's own migrations untouched:

- **Runtime model** — the host contributes `IEntityTypeConfiguration<T>` (or arbitrary
  `ICmsModelExtension` implementations) into `CmsDbContext`'s model via the builder callback.
- **Migrations** — the host owns a migrations-only `DbContext` subclassing `CmsExtensionDbContext<TSelf>`,
  which migrates only the entity types of its own assembly; every other table in the model is excluded. It gets its own
  history table and its own migrations in the host assembly. Override `Owns(Type)` when the entities and the context are
  in different assemblies.

## 3. The Builder

`AddWebWayCms`, `AddWebWayCmsAdmin`, and `AddWebWayCmsRendering` each have an overload taking
`Action<IWebWayCmsBuilder>? configure`. Discovered [modules](#modules) run first, then the callback, both before
the rest of the registration; their effects are recorded in plain catalogs that the existing registration reads.

| Method | Effect |
|---|---|
| `AddApplicationAssembly(Assembly)` | one call → EF model scan (only when the assembly has an `IEntityTypeConfiguration<T>`) **+** the registration seeders **+** MVC `AssemblyPart`/`CompiledRazorAssemblyPart` |
| `AddModelConfiguration<TConfig>()` / `AddModelConfiguration(ICmsModelExtension)` / `ConfigureModel(Action<ModelBuilder>)` | explicit model contribution |
| `AddContentType<T>(string key, string? displayName = null, string? pluralDisplayName = null, ContentTypeScope scope = Site)` | registers `IContentStore<T>` and a `ContentTypeDescriptor` (the type joins `IContentTypeRegistry` and gets a content type registration at boot; the names are its starting names) |
| `AddMappingProfile(Profile)` | contributes to the `IMapper` singleton |
| `AddMigrationsContext<TContext>(string historyTable)` | `AddDbContext<TContext>` over Npgsql with that history table, and enrolls it in the migration runner |
| `AddContentSeedFile(string path)` | registers a JSON content seed file applied at startup (admin mode only) |
| `AddContentSeedAssembly(Assembly)` | registers an assembly whose embedded `*.contentseed.json` resources are applied at startup (admin mode only) |
| `AddModule<TModule>()` / `AddModule(IWebWayCmsModule)` | configures a [module](#modules) once per module type |
| `AddLifecycleGuard<TGuard>()` / `AddLifecycleHandler<THandler>()` | registers a content lifecycle guard (may refuse a content action) or handler (told after commit), scoped, once per type; see [Area 20](20-content-lifecycle.md) |
| `AddAccessChangeHandler<THandler>()` | registers a handler told after each action that changed roles, users' roles, permission rules or limited API tokens, scoped, once per type; see [Area 24 §13](24-permissions.md#13-access-change-events) |
| `AddBootStep(CmsBootPosition, string name, Func<IServiceProvider, CancellationToken, Task>, CmsBootStepScope)` | runs work at [startup](#startup-and-pipeline-steps) |
| `AddPipelineStep(CmsPipelinePosition, Action<WebApplication>)` | adds middleware or endpoints to the [request pipeline](#startup-and-pipeline-steps) |
| `HostKind` | which kind of host is being built (`CmsHostKinds.Admin` or `Rendering`) |
| `Services` | escape hatch |

`AddApplicationAssembly` and the three `AddModelConfiguration*` forms all register an
`ICmsModelExtension` singleton (the two shipped implementations are `AssemblyModelExtension` and
`DelegateModelExtension`). `CmsDbContext.OnModelCreating` applies the injected extension list **in
registration order** after the CMS's own `ApplyConfigurationsFromAssembly`. `CmsModelCacheKeyFactory`
folds the extension types into EF's model cache key, so two `CmsDbContext` instances with different
extension sets in one process don't share a stale model.

### Modules

A package can register itself: it implements `IWebWayCmsModule` (`void Configure(IWebWayCmsBuilder cms)`, making
the same builder calls a host would) and declares it with `[assembly: WebWayCmsModule(typeof(MyModule))]` (a
concrete type with a public parameterless constructor, else startup fails). A host then only references the
package. `AddWebWayCmsRendering` (and so every `AddWebWayCms*` overload with a configuration) runs
`CmsModuleDiscovery` **before** the host's callback, so the host's own registrations come last and win:

- **Candidates:** the entry assembly, every already loaded assembly, and every assembly named by their
  `[assembly: ApplicationPart]` attributes (the Web SDK generates one in the host per referenced MVC/Razor assembly,
  transitive references included). So the modules are found under `dotnet ef` too, where the entry assembly is the tool. A part that fails to load is logged and skipped; an assembly whose attributes cannot be read declares
  nothing.
- **Order:** dependencies first (`DependsOn`), otherwise by assembly name, then module type name. Each module type is configured once, whether discovered or
  added explicitly with `AddModule` (a host whose entry assembly is not the app, e.g. a test host, adds it that way).
- **`HostKinds`** (default `All`) limits a module to admin or rendering-only hosts; on another kind it is skipped.
- **`NeedsCatalog`** (default false) says that the module works on the catalog's own tables, such as the users. An isolated host
  ([Area 19 §11](19-sites.md#11-isolated-hosts)) has no catalog, so the module is skipped there, with its pages and endpoints. A module that
  depends on such a module (on Accounts, say) sets it too, or an isolated host refuses to start.
- **`DependsOn`** (default none) names the module types this one builds on. A dependency that is not installed, or a
  cycle, stops the startup with a message naming the modules.
- A module typically calls `AddApplicationAssembly` for its own assembly, so its widgets, page types, form components
  and routes are seeded and its views are MVC parts.
- A module can seed more than content items through the content seed files: it registers an `IContentSeedBlockHandler` for a
  top-level block of its own ([Area 15 §12](15-content-seeding.md#12-other-top-level-blocks-icontentseedblockhandler); Accounts
  does so for `permissions`).

Every CMS feature outside the kernel ships this way (`ArticlesModule`, `AdminModule`, …; see the
[library map](README.md#library-structure)). A module offers MCP tools with `AddMcpToolset<T>()` from
`WebWayCMS.Mcp.Tools`, which does not bring the server: without the MCP module the tools are never asked for.

### Startup and pipeline steps

A step names a position, which says what has and has not run yet. Steps at one position run in registration order.

| `CmsBootPosition` | Runs |
|---|---|
| `BeforeRegistrations` | after the migrations and the sites, before the code-declared registrations are synced |
| `BeforeContent` | after the registrations, before the content seed |
| `AfterContent` | after the content seed, before the first request |

A boot step runs **once per site**, each time in that site (`ISiteContext`) and on a service scope of its own. Add it with
`CmsBootStepScope.NoSite` when its work belongs to no site (users, a table without content): it then runs once. Work of your
own outside a request, such as a `BackgroundService`, must open an `ISiteScope` before it touches content
([Area 19](19-sites.md#4-the-site-of-other-work)). A module whose endpoints are for administrators adds their path to
`AdminPathOptions.Paths`, so they are 404 on a site's `Public` host names. A step that throws stops the startup when `throwOnError` is set (the
default), and is logged otherwise. Make it idempotent: it runs at every start.

| `CmsPipelinePosition` | Added |
|---|---|
| `Authentication` | after static files, before the output cache and routing |
| `BeforeRouting` | the user is known; the output cache and routing have not run |
| `AfterRouting` | the endpoint is known; rate limiting and authorization have not run |
| `Endpoints` | after the CMS's own endpoints are mapped (a literal route wins over the catch-all whatever the order) |

A module declares its named permissions with `cms.AddPermission(key, displayName, module)` and the rules installations
start with with `cms.AddDefaultPermissionRule(…)` ([Area 24](24-permissions.md)). A permission's key is stored in rules: never
change it.

A module can also add to what the store does with a version ([store hooks](20-content-lifecycle.md#store-hooks)), hear
about page changes (`IPageSetChangeHandler`, [Area 1](01-data-tier.md)), add markup to the shared admin screens
([admin slots](09-cms-presentation.md#admin-slots)), and point a relation at a type that may be missing
([`TargetOptional`](17-content-relations.md#2-declaring-a-relation)).

## 4. Target Host Experience

```csharp
// MySite/Data/FaqDTO.cs  +  FaqDTOEntityConfiguration.cs  (uses public ConfigureContentLink())

// MySite/Data/MySiteMigrationsDbContext.cs — migrations only, never injected
public sealed class MySiteMigrationsDbContext : CmsExtensionDbContext<MySiteMigrationsDbContext>
{
    public MySiteMigrationsDbContext(
        DbContextOptions<MySiteMigrationsDbContext> options,
        IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions) { }
}

// MySite/Program.cs
builder.Services.AddWebWayCms(builder.Configuration, cms =>
{
    cms.AddApplicationAssembly(typeof(FaqDTO).Assembly);   // EF configs + seeders + MVC parts
    cms.AddMappingProfile(new MySiteMappingProfile());
    cms.AddContentType<FaqDTO>("faqs");                    // registers IContentStore<FaqDTO>
    cms.AddContentType<FaqTopicDTO>("faqtopics");
    cms.AddMigrationsContext<MySiteMigrationsDbContext>("__EFMigrationsHistory_MySite");
});
builder.Services.AddContentWriteHandler<FaqModel>();           // both modes
builder.Services.AddContentWriteHandler<FaqTopicModel>();
builder.Services.AddAdminCrudHandler<FaqAdminHandler>();       // admin mode only
builder.Services.AddAdminCrudHandler<FaqTopicAdminHandler>();
```

```bash
dotnet ef migrations add AddFaqs --context MySiteMigrationsDbContext
```

Because `CmsExtensionDbContext<TSelf>` inherits `CmsDbContext.OnModelCreating`, the host writes its
entity configuration once — it feeds both the runtime model and the migrations model.

## 5. Migration-Ordering Contract

`CmsMigrationRunner` migrates the CMS's own contexts **first**, the kernel's ahead of the others (see
[Migrations](01-data-tier.md#migrations)), then each context in `CmsMigrationsContextCatalog` in registration order. That
ordering is what makes a host table's FK to `ContentVersions` resolvable. Every context has its own history table, so a
host's migrations and the CMS's never mix.

**Tenants.** A context derived from `CmsExtensionDbContext<TSelf>` is migrated in the main database and in every tenant's own
([Area 19](19-sites.md#10-tenants)). One that is an `ICatalogDbContext`, as every `AccountsExtensionDbContext<TSelf>` is, is
migrated in the main database only, so a content table can't have a foreign key to a table of that kind.

### Tables that hang off a user

An entity configuration belongs to the content context unless it says otherwise. For a table with a foreign key to a
user, mark the configuration with `[CmsEntityContext(typeof(AccountsDbContext))]` and derive the migrations-only context
from `AccountsExtensionDbContext<TSelf>`. `AddApplicationAssembly` then adds it to the accounts model instead. An
`ICmsModelExtension` of your own names its context with `ContextType`.

The FK from a host table to the excluded `ContentVersions` table (the `ConfigureContentLink` shared
PK/FK with `OnDelete(Cascade)`) **is** emitted by EF Core 10 + Npgsql in the host's migration, so
deleting a `ContentVersion` cascades to the host row.

## 6. What a Host Type Gets for Free

`AdminHandlerRegistry` consumes `IEnumerable<IAdminCrudHandler>`, so a host `AdminCrudModel<T>` is
registered and served by `AdminContentController` (`/wadmin/{contentType}`) with no controller code.
Because the MCP toolsets dispatch through the same registry, the host type is MCP-visible for free.
An item belongs to the site it is made on. With `ContentTypeScope.Tenant` (the `scope` argument of `AddContentType`) it belongs
to all sites of its tenant, like images do.
The host picks a key that does not collide with the built-ins (two handlers, or two content stores, sharing a
key throw at first resolution). `AddContentType` also registers the type in `IContentTypeRegistry`, so it gets
a content type registration (`/wadmin/contenttypes`, named from the `AddContentType` names, else its handler's
`DisplayName`) and appears in MCP `list_content_types` — with `hasAdminHandler: false` when the host registers
a store but no handler. The management API serves it too. The delivery API returns its published items to anyone once the host turns
that on; `delivered: false` on `AddContentType` keeps the type out and `[NotDelivered]` one field
([Area 28](28-content-api.md#8-what-is-delivered)). An admin handler whose `ContentType` has no content store or no write handler stops the admin boot.

### The model contract

A host type has a write handler (`ContentWriteHandler<T>`) and, for admin hosts, an admin handler
(`AdminCrudModel<T>`, built from the write handler; see
[05 §3](05-content-domain-models.md#3-write-handlers-admin-handlers-and-readers)).

A write handler's constructor takes one `ContentWriteServices` (registered by the CMS in both modes: the change-set
scope, relation binder, delete service and [lifecycle gate](20-content-lifecycle.md)) and passes it to the
`ContentWriteHandler<T>` base (`: base(services)`), and implements `DeleteSelfAsync(id)` — delete this one node —
instead of `DeleteAsync`. The base's `DeleteAsync` / `TryDeleteAsync` route through the relation engine, which
deletes the node's containment children with it. The base's public writes (save, publish, unpublish, restore,
delete, delete version, reorder, move) run through the lifecycle gate and are not overridable; a model changes
one through its protected `…CoreAsync` hook (e.g. `PublishCoreAsync`).

### Admin views

An admin handler names its own list and edit views (`IndexViewPath` / `UpsertViewPath`). Build them from the
same shared partials the core admin screens use (`WebWayCMS.Admin/Views/Shared`; models in
`WebWayCMS.Admin.Partials`, so add `@using WebWayCMS.Admin.Partials` to the host's `_ViewImports`):
`_AdminPageHeader`, `_EmptyState`, `_StatusBadge`, `_RowPublishToggle`, `_RowMenu` (Version history and Delete,
with `DeleteDescendants` for a containment parent) and `_UpsertForm` (validation summary, `returnUrl`,
Save as Draft / Save and Publish / Unpublish, Cancel). The TestHost's `Views/AdminFaq/*` are the worked
example.

### Relations to other content

A host type links to other content with one attribute on its upsert view model — no FK column, no
`HasOne<ContentNode>()`, nothing in the host migration (the `ContentRelations` table belongs to the CMS):

```csharp
// WebWayCMS.TestHost/Models/Faq/FaqUpsertViewModel.cs
public sealed class FaqUpsertViewModel : BaseContentViewModel
{
    // Containment: the FAQ is visible only while its topic is, and is deleted with it. Optional
    // (Guid?, no Required): a FAQ with no topic is a root.
    [ContentRelation("faqtopics", Kind = ContentRelationKind.Containment)]
    [FormProperty(Label = "Topic", Order = 6)]
    public Guid? FaqTopicId { get; init; }
}

// WebWayCMS.TestHost/ViewComponents/FaqConfiguration.cs — a widget config picker is a reference
// stored as a config.* relation on the zone item's version (the id leaves the JSON). Detach: deleting
// the FAQ clears the pick instead of being refused (the default, Restrict, refuses while it is used).
[FormProperty(Label = "FAQ", DisplayModes = WidgetDisplayMode.Single, Order = 1)]
[ContentRelation("faqs", OnTargetDelete = RelationDeletePolicy.Detach)]
public Guid? FaqId { get; set; }
```

A many-valued reference is an `IEnumerable<Guid>` property (`List<Guid>`), edited with the multi-select
picker.

The mapper stores the values on the FAQ's version (relation rows; no profile code), the relation binder
validates them on every save (admin, MCP, seed), `describe_content_type` reports each field's `relation`
block, and admin startup validates every declaration (`ContentRelationRegistry`: a containment must be a
single `Guid`, the target key must be registered, …). A model reads a relation with
`dto.Version.TargetOf(name)` / `TargetsOf(name)` and queries its sources with
`IContentStore<T>.FindRelatedAsync(name, targetNodeId)`. See
[17-content-relations.md](17-content-relations.md).

**Worked example — the TestHost's `FaqTopic`.** `FaqTopicDTO` (its own `FaqTopics` table, one
`Description` column) and `FaqTopicModel` know nothing about FAQs beyond an index count
(`CountCurrentDraftsByRelationAsync(FaqModel.TopicRelation)`); `FaqDTO` has no topic column, and the
regenerated `AddFaqs` migration creates both tables with no relation FK. The one attribute above gives the
host: the **FAQs** children panel on a topic's edit screen (with **New FAQ** preselecting the topic), the
MCP child tools (`list_children parentType=faqtopics childType=faqs`), the binder's checks, containment
visibility (unpublishing a topic hides its FAQs from the site) and the delete cascade (deleting a topic
deletes its FAQs in one transaction; the Topics list confirm names the count via
`data-delete-descendants`). The routable `FaqTopic` widget resolves `/topics/{topic}` with
`IContentStore<FaqTopicDTO>.GetBySlugAsync` and lists `FindRelatedAsync(FaqModel.TopicRelation, topic)`.
The seed (`Fixtures/faqs.contentseed.json`) sets `"faqTopicId": "@seed:…"`, like any other field.
`tests/WebWayCMS.Core.Tests/HostRelationFixtureTests.cs` covers the same
shape in unit tests.

### Routable widgets

A host can also contribute **routable widgets**: `[ContentZoneComponent]` ViewComponents that
implement `IRoutableViewComponent` (see [widget-system.md](../widget-system.md)). The widget seeder
discovers them from the host assembly automatically; routing additionally needs a `Program.cs`
registration per widget:

```csharp
builder.Services.AddScoped<MyRoutableViewComponent>();
builder.Services.AddScoped<IRoutableViewComponent>(sp => sp.GetRequiredService<MyRoutableViewComponent>());
```

### Theme packages (`AddTheme`)

A host (or a module) registers a theme package with `cms.AddTheme(assembly)`. The assembly is a Razor class library with an
embedded `theme.json` and views under `Themes/{name}/Views/`, including required `_ViewStart.cshtml` and
`_ViewImports.cshtml`. Only its compiled views are registered as an MVC application part; its controllers and view
components are never registered. Registration fails at startup on a duplicate name, invalid manifest, compiled view
outside `Themes/{name}/`, or missing required files. See [25-themes](25-themes.md).

### Host widgets and render modes

Host widgets participate in [render modes](../widget-system.md#render-modes) exactly like the
built-ins: derive the component from `WidgetViewComponent`, the config from `WidgetConfiguration`
(contributing the Single/List view pickers; set `SupportsList = true` on the attribute and tag fields
with `DisplayModes` for a list-capable widget), and name the host views
`MySite/Views/Shared/Components/{WidgetName}/{mode}.{variant}.cshtml`. `ViewDiscoveryService` scans
both the host view locations and the compiled package application parts, so a host file
**shadows** a package view of the same `{mode}.{variant}` name (the Razor view engine searches host
views before Razor class libraries) — this is how a host overrides a built-in widget's rendering
without touching the package. `WebWayCMS.TestHost` carries worked examples: the list-capable `Faq`
widget (Single = one FAQ by slug or configured id, List = the FAQ list), `FaqCount` / `FaqTopic`, and `Views/Shared/Components/Layout/view.*.cshtml`
files that override the `Layout` widget's views.

### Host-contributed form components

A host can also contribute **form components**: `[CMSFormComponent]` ViewComponents deriving
`FormFieldViewComponentBase`. Unlike routable widgets, these need **no** `Program.cs` registration —
`CmsFormComponentSeeder` scans the same assemblies passed to `AddApplicationAssembly(...)` and seeds a
`FormComponentRegistration` row automatically. A property selects the component by name:
`[FormProperty(FormComponent = "MyComponent")]` (no `EditorType` alias required). See
`WebWayCMS.TestHost.ViewComponents.Forms.FormStarRating` / `FormIconPicker` for worked examples.

A component used on a **JSON-bound** configuration form (a widget or page-type config, serialized via
`ConfigurationJson`) must emit exactly **one** element carrying `data-prop` — the client-side serializer
walks every `[data-prop]` element in the form and writes its `.value`, and the JSON deserializer on save
has no tolerance for malformed shapes: a throw there silently drops the *entire* saved configuration,
not just the offending field. A component that renders multiple inputs sharing one name (e.g. a radio
group) is therefore safe only on **model-bound** forms (a content type's own upsert form).

### Theme packages in a rendering-only host

A rendering-only host serves no shared filesystem with the admin host. Reference and call `AddTheme` in the rendering host
too; a site whose theme only the admin host has renders without that theme on the rendering host (with a warning). The
worked theme in `WebWayCMS.TestHost` is registered from the shared `SiteHostSetup`.

### Translating a Host's Own Types

A host type is translatable content with no extra code: every variant feature (fallback reads, the variant switcher,
per-culture routes, MCP and seed `culture`) applies. Mark fields every language shares with `[Invariant]`.

For the **admin text** of its types (names, `[FormProperty]` texts, axis labels, messages) the host adds a resource the
admin finds by itself:

```csharp
[assembly: CmsStrings("MySite.Resources.HostResources")]   // the root namespace + folder + file name
namespace MySite;
public sealed class HostResources;
```

with `Resources/HostResources.resx` (empty) and `Resources/HostResources.{fr,es,zh-Hans}.resx`, keyed by the English
text (`"FAQ Topic"`, `"New FAQ Topic"`, `"FAQ Topics"`, a label, a help text). The name in the attribute is the
manifest name, which uses the project's root namespace as MSBuild writes it (a project named `My-Site` keeps the hyphen).
The host's views use the same `Localizer` with their own per-view resources. See
[09-cms-presentation](09-cms-presentation.md#7-localization); the TestHost's `HostResources` is a worked example.

## 7. Known Limits (Out of Scope)

- No rollback/uninstall semantics for host migrations, and non-Npgsql providers are unsupported
  (`ContentVersionEntityConfiguration` uses raw Postgres partial-index filters).

> A host type can be an `EntityPicker` target: the endpoint is resolved server-side from the handler registry
> (`EntityPickerEndpoint.Resolve`, emitted as `data-endpoint`), so a `[ContentRelation("faqs")]` picker
> resolves to `GET /wadmin/faqs/api/list` with no JS edit. See
> [04-content-zone-framework.md](04-content-zone-framework.md#entity-picker-endpoint-resolution).

## Removing a module that has data

Removing a module's package removes no data: its tables, nodes, versions, zone items and seed ledger entries stay, and
installing it again brings everything back. Until then:

- **Pages** leave out a zone item whose widget has no view component on this host
  (`ContentZoneObject.IsInstalled`, set by `ContentZoneViewComponent`). The zone editor shows a notice in its place, so it
  can still be moved or deleted.
- **Page layouts** whose file is gone are not applied; the page keeps its `_ViewStart` layout.
- **Admin lists and the dashboard** list only installed content types. **Admin → Content Types** marks a registration
  without a content type as orphaned.
- **Deletes** ignore items of a type that is not installed (`IContentTypeRegistry`): they don't block deleting what
  they point at, and they are not deleted with their parent.
- **Saves** keep a relation to an item of such a type, because the form shows no field for it.
