# Content System

The content system provides a generic, versioned approach to managing all CMS content types. Every content type **composes** a shared `ContentVersion` (the universal fields), is served by a single generic store (`IContentStore<T>`), and plugs into a unified admin CRUD framework.

> **Node/Version model:** a content item's identity is a `ContentNode`; its data lives on `ContentVersion`
> rows. Content types implement `IVersionedContent` and are read and written through
> `IContentStore<T>`. The authoritative reference is [architecture/01-data-tier.md](architecture/01-data-tier.md).

## Table of Contents

- [Architecture Overview](#architecture-overview)
- [Built-in Content Types](#built-in-content-types)
- [Adding a New Content Type](#adding-a-new-content-type)

---

## Architecture Overview

```
ContentNode (stable identity) ── 1:N ── ContentVersion (per-version data)
    └── every cross-entity FK points at ContentNode.Id

IVersionedContent { Guid VersionId; ContentVersion Version; }  (1:1 shared PK/FK)
    ├── ContentBlockDTO
    ├── ArticleDTO
    ├── ArticleListDTO
    ├── PageDTO
    ├── ContentZoneDTO
    ├── ContentZoneItemDTO
    ├── WidgetRegistrationDTO
    └── PageControllerRegistrationDTO
    (CMSRouteDTO and FormComponentRegistrationDTO are NOT versioned — plain rows)

IContentStore<T where T : class, IVersionedContent>   (single generic engine)
    └── ContentStore<T>

VersionedModel<TDto>  (abstract)
    └── ContentWriteHandler<TDto>  (abstract, implements IContentWriteHandler): load, save, publish, restore, delete
            ├── PageModel, PageLayoutModel, RouteModel, ContentZoneModel
            ├── ArticleModel, ArticleListModel, ContentBlockModel, ImageModel
            └── WidgetRegistrationModel, PageControllerRegistrationModel, ContentTypeRegistrationModel
    (ContentZoneItemModel implements IContentWriteHandler directly)

IAdminCrudHandler : IContentWriteHandler  (adds lists, views, pickers, roles)
    ├── AdminCrudModel<TDto>  (abstract: delegates every write to the type's IContentWriteHandler)
    │       └── PageAdminHandler, ArticleAdminHandler, … (one per content type)
    ├── implemented directly by CMSRouteModel and FormComponentRegistrationModel (unversioned, no write handler)
    └── resolved via AdminHandlerRegistry, driven by AdminContentController and the MCP tools

IPageReader, IArticleReader, IImageReader, IContentBlockReader, IContentZoneReader
    (read-only, what widgets and view components use)
```

**Parent and child types:**
- Every type has a **write handler** (`ContentWriteHandler<TDto>`, registered with `AddContentWriteHandler<T>()` in both modes) and an **admin handler** (`AdminCrudModel<TDto>`, registered with `AddAdminCrudHandler<T>()` in admin mode), which gives it its own admin list/edit UI and MCP tools.
- A type that belongs to another (an article to its list, a page to its parent page, a zone item to its zone) declares a **containment** relation on its upsert view model (`[ContentRelation("<parent>", Kind = ContentRelationKind.Containment)]`). The parent's edit screen then lists its children with a **New** link that preselects the parent, the children are deleted with the parent (to the recycle bin, and restored with it), and MCP's child tools reach them — with no per-type code. See [Content Relations](architecture/17-content-relations.md).

When adding a new standalone content type, write one of each.

---

## Built-in Content Types

Ten top-level types are registered as `IAdminCrudHandler`s. The `ContentType` string is both the
admin URL segment (`/wadmin/{ContentType}`) and the key MCP tools use.

| Content Type | ContentType | DTO | Model |
|---|---|---|---|
| Page | `pages` | `PageDTO` | `PageModel` |
| Content Block | `contentblocks` | `ContentBlockDTO` | `ContentBlockModel` |
| Image | `images` | `ImageDTO` | `ImageModel` |
| Article List | `articlelists` | `ArticleListDTO` | `ArticleListModel` |
| Article | `articles` | `ArticleDTO` | `ArticleModel` |
| Content Zone | `contentzones` | `ContentZoneDTO` | `ContentZoneModel` |
| Zone Item (child) | child type `items` under `contentzones` | `ContentZoneItemDTO` | *(handled by `ContentZoneModel`)* |
| Widget Registration | `widgets` | `WidgetRegistrationDTO` | `WidgetRegistrationModel` |
| Page Type Registration | `pagetypes` | `PageControllerRegistrationDTO` | `PageControllerRegistrationModel` |
| CMS Route | `cmsroutes` | `CMSRouteDTO` | `CMSRouteModel` |
| Form Component Registration | `formcomponents` | `FormComponentRegistrationDTO` | `FormComponentRegistrationModel` |

### ContentBlock

Adds `string Content` (max 10,000 chars). Managed via a rich-text editor. Referenced elsewhere in views by NodeId.

### Article / ArticleList

`ArticleListDTO` is a named grouping (its own versioned content type, no extra fields). `ArticleDTO` is a top-level type with `Body`, `AuthorName`, and `Summary`; the list it belongs to is a required **containment relation** (`[ContentRelation("articlelists", Kind = Containment, Required = true)]` on `ArticleUpsertViewModel.ArticleListId`, picked with an `EntityPicker`), stored on the article's version rather than as a column (see [Area 17](architecture/17-content-relations.md)). Articles publish on their own, but one is publicly visible only while its list is also visible. The admin entry point is `/wadmin/articlelists`; each list links to `/wadmin/articles?list={nodeId}`. Deleting a list deletes its articles in the same transaction.

### Page

Adds `string? ViewName` (optional view override) and `string ConfigurationJson` (per-page controller config). A page has **no route or controller column** — its URL is a `CMSRouteDTO` row derived from `Version.Slug` plus the parent page (the `ParentNodeId` containment relation), written when the page is **published** (never saved). See [`docs/page-system.md`](page-system.md).

### ContentZone

A named zone (`string Name`, `string Description`) that owns an ordered list of `ContentZoneItemDTO`. Each item stores `ComponentName` (a view component) and `ComponentPropertiesJson`. The `ContentZoneService` extends beyond `IContentStore<T>` with zone-item management methods (`AddItemAsync`, `RemoveItemAsync`, `ReorderItemsAsync`) and assignment-based slot resolution.

### Registry types: Widget, Page Type, CMS Route

These three are infrastructure exposed as ordinary content types so admins can manage them:

- **`widgets`** — one row per available widget, seeded from `[ContentZoneComponent]` at startup and served at runtime by `IWidgetRegistry`. See [`docs/widget-system.md`](widget-system.md).
- **`pagetypes`** — one row per available page type, seeded from `[PageController]` and served by `IPageControllerRegistry`.
- **`cmsroutes`** — one row per URL. Written by the routing layer when pages and routable widgets are saved, and by the `[CmsRoute]` seeder. `CMSRouteModel` sets `SupportsVersionHistory => false`, because `ICMSRouteService.UpsertAsync` replaces rows rather than versioning them.

---

## Adding a New Content Type

The DTO, its EF configuration, the migrations-only `DbContext`, the model class, ViewModels,
mappings, and views for a new content type all live in the **host project** (`MySite`). No CMS
source change is required: the host contributes its own table and migration through the
`AddWebWayCms(config, cms => …)` builder callback (see [14-host-extensibility](architecture/14-host-extensibility.md)).

Follow these steps to wire in a new content type that gets full versioning and admin CRUD for free.

### 1. Create the DTO

`MySite/Data/MyContentDTO.cs`

```csharp
using WebWayCMS.Data.Models;

namespace MySite.Data;

public record MyContentDTO : IVersionedContent
{
    public Guid VersionId { get; set; }
    public ContentVersion Version { get; set; } = new();

    public string Body { get; set; } = string.Empty;
}
```

### 2. Add an entity configuration

The configuration uses the public `ConfigureContentLink()` helper, so the host's DTO gets the same
shared PK/FK into `ContentVersions` (with cascade delete) as the built-in types:

`MySite/Data/MyContentDTOEntityConfiguration.cs`

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WebWayCMS.Data.DbContexts;

namespace MySite.Data;

public sealed class MyContentDTOEntityConfiguration : IEntityTypeConfiguration<MyContentDTO>
{
    public void Configure(EntityTypeBuilder<MyContentDTO> entity)
    {
        entity.ConfigureContentLink();          // shared PK/FK into ContentVersions
        entity.Property(e => e.Body).IsRequired();
        entity.ToTable("MyContents");
    }
}
```

> Shared fields (`Title`, `Slug`, `CustomFields`, versioning, …) live on the `ContentVersion`, so
> configure only your type-specific columns here.

### 3. Add a migrations-only DbContext

The host owns its migrations via a context that subclasses `CmsExtensionDbContext<TSelf>`. It
inherits `CmsDbContext.OnModelCreating` (so the host's entity configuration feeds both the runtime
model and this migrations model) and then excludes every table whose entity class is not in the context's own
assembly — this context only ever emits the host's own tables:

`MySite/Data/MySiteMigrationsDbContext.cs`

```csharp
using Microsoft.EntityFrameworkCore;
using WebWayCMS.Data.DbContexts;

namespace MySite.Data;

public sealed class MySiteMigrationsDbContext : CmsExtensionDbContext<MySiteMigrationsDbContext>
{
    public MySiteMigrationsDbContext(
        DbContextOptions<MySiteMigrationsDbContext> options,
        IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions) { }
}
```

### 4. Create a migration

```bash
dotnet ef migrations add AddMyContent --context MySiteMigrationsDbContext
```

The generated migration creates only `MyContents` (and its FK to `ContentVersions`); the CMS-owned
tables are excluded. `MySiteMigrationsDbContext` gets its own history table
(`__EFMigrationsHistory_MySite` — see step 9), so the CMS's own histories are untouched.

### 5. Create ViewModels

`MySite/Models/MyContent/MyContentViewModel.cs`

```csharp
using WebWayCMS.Models;

namespace MySite.Models.MyContent;

public class MyContentViewModel : BaseContentViewModel
{
    public string Body { get; set; } = string.Empty;
}
```

`MySite/Models/MyContent/MyContentIndexViewModel.cs` (the admin list: one page of items)

```csharp
using WebWayCMS.Models.Shared;

namespace MySite.Models.MyContent;

public class MyContentIndexViewModel
{
    public List<MyContentViewModel> Items { get; init; } = [];
    public ListPaging Paging { get; init; } = ListPaging.Empty;
}
```

`MySite/Models/MyContent/MyContentUpsertViewModel.cs`

```csharp
using WebWayCMS.Attributes;
using WebWayCMS.Models;

namespace MySite.Models.MyContent;

public class MyContentUpsertViewModel : BaseContentViewModel
{
    [FormProperty(EditorType.RichText)]
    public string Body { get; set; } = string.Empty;
}
```

### 6. Add mappings

In `MySite/MappingProfile.cs` (a class deriving `WebWayCMS.Mapping.Profile`), add inside the
constructor. Each `CreateMap` takes a converter lambda that builds the destination — fields you
don't set are simply omitted (there is no separate `Ignore`):

```csharp
// MyContent — read shared fields via Version, write them into a ContentVersion.
CreateMap<MyContentDTO, MyContentViewModel>(s => new MyContentViewModel
{
    NodeId = s.Version.Node.Id,
    Title = s.Version.Title,
    Body = s.Body,
    Slug = s.Version.Slug ?? string.Empty,
});
CreateMap<MyContentDTO, MyContentUpsertViewModel>(s => new MyContentUpsertViewModel
{
    NodeId = s.Version.Node.Id,
    ExpectedVersionNumber = s.Version.VersionNumber,
    Title = s.Version.Title,
    Body = s.Body ?? string.Empty,
    Slug = s.Version.Slug ?? string.Empty,
});
CreateMap<MyContentUpsertViewModel, MyContentDTO>(s =>
{
    var version = new ContentVersion
    {
        Node = new ContentNode { Id = s.NodeId ?? Guid.Empty, IsHidden = s.IsHidden },
        Title = s.Title ?? string.Empty,
        Slug = s.Slug ?? string.Empty,
        PublishStartUtc = s.PublicationDate,
        PublishEndUtc = s.PublicationEndDate
    };
    return new MyContentDTO
    {
        Version = version,
        Body = s.Body ?? string.Empty,
    };
});
```

> `ContentStore<T>.SaveDraftAsync` fills in the `Node.Id`/`VersionNumber`/`Slug` defaults on create —
> the mapper only needs to carry the editor-supplied fields.

### 7. Create the Model class

`MySite/Models/MyContent/MyContentModel.cs`

```csharp
using Microsoft.AspNetCore.Http;
using WebWayCMS.Mapping;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using MySite.Data.Models;

namespace MySite.Models.MyContent;

// How the type is loaded and written: the seeder, scheduled publishing, the admin and MCP all write through it.
public sealed class MyContentModel : ContentWriteHandler<MyContentDTO>
{
    private readonly IContentStore<MyContentDTO> _store;
    private readonly IMapper _mapper;

    // Version history and DeleteSelfAsync default to this Store and ContentType.
    protected override IContentStore<MyContentDTO> Store => _store;

    public override string ContentType => "mycontents";
    public override string DisplayName => "My Content";

    public MyContentModel(IContentStore<MyContentDTO> store, IMapper mapper, ContentWriteServices services)
        : base(services)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    // New for a null/empty id, else the mapped current draft (null when it doesn't exist).
    public override async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => await LoadUpsertAsync(id, _mapper.Map<MyContentUpsertViewModel>, ct);

    public override object CreateEmptyUpsertViewModel() => new MyContentUpsertViewModel();

    // Saves a new draft against the form's expected version and writes the node id back to the form.
    protected override Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
    {
        var vm = (MyContentUpsertViewModel)model;
        return SaveDraftAsync(_mapper.Map<MyContentDTO>(vm), vm, "Save failed.", ct);
    }

    // A restore-edit form: the historical version, expecting the current draft's version.
    public override Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => MapRestoreAsync(historicalId, _mapper.Map<MyContentUpsertViewModel>, ct);

    // Override DeleteSelfAsync only to delete more than this node (the base deletes it from Store). A delete moves
    // the item to the recycle bin; DeleteSelfAsync runs when it is purged. Override UsesRecycleBin => false to skip the bin.
}

// Its admin screens, which the MCP tools drive too. Every write is delegated to MyContentModel.
public sealed class MyContentAdminHandler : AdminCrudModel<MyContentDTO>
{
    private readonly IMapper _mapper;

    public MyContentAdminHandler(MyContentModel writes, IContentStore<MyContentDTO> store, IMapper mapper,
        IContentVariantScope? variantScope = null)
        : base(writes, store, variantScope)
        => _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));

    public override string IndexViewPath => "~/Views/AdminMyContent/Index.cshtml";
    public override string UpsertViewPath => "~/Views/AdminMyContent/Upsert.cshtml";

    // The admin list reads one page (?skip=/?take=) from the store; the view renders _ListPager under its table.
    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => GetIndexViewModelAsync(QueryCollection.Empty, ct);

    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        var page = await Store.GetCurrentDraftsPageAsync(skip, take, ct);
        return new MyContentIndexViewModel
        {
            Items = page.Items.Select(d => _mapper.Map<MyContentViewModel>(d)).ToList(),
            Paging = ListPaging.Of(page),
        };
    }

    // Override PickerTitle only when the picker should not show the version title. Store is for list reads only.
}
```

### 8. Create Razor views

`MySite/Views/AdminMyContent/Index.cshtml` — list the page's items using the standard admin table partial, with
`<partial name="_ListPager" model="Model.Paging" />` under the table.

`MySite/Views/AdminMyContent/Upsert.cshtml` — the create/edit form. Use `@Html.EditorForModel()` or bind individual fields; the `[FormProperty]` attributes on the ViewModel drive dynamic form generation.

### 9. Register services

In `MySite/Program.cs`, wire everything through the builder callback:

```csharp
builder.Services.AddWebWayCms(builder.Configuration, cms =>
{
    cms.AddApplicationAssembly(typeof(MyContentDTO).Assembly);   // EF configs + seeders + MVC parts
    cms.AddMappingProfile(new MySiteMappingProfile());           // host mappings reach IMapper
    cms.AddContentType<MyContentDTO>("mycontents");              // registers IContentStore<MyContentDTO>
    cms.AddMigrationsContext<MySiteMigrationsDbContext>("__EFMigrationsHistory_MySite");
});

builder.Services.AddContentWriteHandler<MyContentModel>();      // both modes
builder.Services.AddAdminCrudHandler<MyContentAdminHandler>();  // admin mode only
```

`AdminHandlerRegistry` picks up any `IAdminCrudHandler` registered in DI regardless of which project it originates from. `AdminContentController` handles all routes for `mycontents` with no additional controller code needed — and because the MCP toolsets dispatch through the same registry, the new type is also immediately available over MCP with no extra work.

> An admin handler only has an effect in a host that called `AddWebWayCmsAdmin` (or its alias `AddWebWayCms`).
> Admin boot refuses an admin handler whose content type has no write handler.

---

*For architectural reference — `ContentNode`/`ContentVersion` field semantics, versioning internals, DbContext catalog, service method reference, the write handler / admin handler split, and mapping conventions — see [docs/architecture/01-data-tier.md](architecture/01-data-tier.md) and [docs/architecture/05-content-domain-models.md](architecture/05-content-domain-models.md).*

## Images

`images` is a built-in content type (`ImageModel`, `ContentType => "images"`). It holds a
`BlobHash` string pointing at a row in the shared media library, plus `AltText` and `Caption` —
never the image bytes themselves, because the upsert view model is JSON round-tripped on every MCP
update and content-seed apply. Uploading goes through `POST /api/media/upload`, which returns the
hash the field stores. See [architecture/16-media-and-images](architecture/16-media-and-images.md).
