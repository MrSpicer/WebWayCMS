using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using WebWayCMS.ContentZones;
using WebWayCMS.Controllers;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Interfaces;
using WebWayCMS.Linking;
using WebWayCMS.Mapping;
using WebWayCMS.Media;
using WebWayCMS.Models.Article;
using WebWayCMS.Models.CMSRoute;
using WebWayCMS.Models.ContentBlock;
using WebWayCMS.Models.ContentTypeRegistration;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Image;
using WebWayCMS.Models.FormComponentRegistration;
using WebWayCMS.Models.Page;
using WebWayCMS.Models.PageControllerRegistration;
using WebWayCMS.Models.WidgetRegistration;
using WebWayCMS.Pages;
using WebWayCMS.Routing;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services;
using WebWayCMS.Services.Relations;
using WebWayCMS.TagHelpers;
using WebWayCMS.ViewComponents;
using WebWayCMS.ViewComponents.SlotDiscovery;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsRenderingRegistration
{
    internal static void AddRenderingCoreTypes(
        IServiceCollection services,
        IReadOnlyList<Profile>? hostProfiles = null,
        IReadOnlyList<System.Reflection.Assembly>? hostAssemblies = null)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<UserService>();

        // View discovery caches each component's scan for the instance's lifetime and now runs on
        // every widget render. Outside Development views are compiled and fixed, so one shared
        // instance caches for the app lifetime; in Development a per-request instance keeps
        // freshly-added .cshtml files (runtime compilation) visible without a restart.
        services.AddSingleton<ViewDiscoveryService>();
        services.AddScoped<IViewDiscoveryService>(sp =>
            sp.GetRequiredService<IWebHostEnvironment>().IsDevelopment()
                ? ActivatorUtilities.CreateInstance<ViewDiscoveryService>(sp)
                : sp.GetRequiredService<ViewDiscoveryService>());
        services.AddScoped<IWidgetViewResolver, WidgetViewResolver>();
        // Finds a container widget's zones by rendering it (a view change moves its content along).
        services.AddScoped<IWidgetSlotDiscovery, ViewComponentSlotDiscovery>();
        services.AddScoped<IFormFieldViewResolver, FormFieldViewResolver>();

        services.AddSingleton<IWidgetRegistry, WidgetRegistry>();
        services.AddSingleton<IFormComponentRegistry, FormComponentRegistry>();
        services.AddScoped<IFormComponentResolver, FormComponentResolver>();

        AddContentServices(services);
        AddRoutingServices(services);
        AddDomainModels(services, hostProfiles);
        AddMvcApplicationParts(services, hostAssemblies);
    }

    private static void AddContentServices(IServiceCollection services)
    {
        services.AddScoped<IContentReadContext, PublishedContentReadContext>();
        services.AddScoped<IContentUserContext, HttpContentUserContext>();
        services.AddScoped<IChangeSetScope, ChangeSetScope>();
        // The variant chain every read falls back through: the request's culture, its enabled parents, the default.
        // TryAdd so a paid module's resolver (segments, A/B) wins.
        services.TryAddScoped<IContentVariantResolver, CultureVariantResolver>();
        // The write variant every store stamps: opened by the admin variant switcher / MCP / seeder, else default.
        services.TryAddScoped<IContentVariantScope, ContentVariantScope>();
        // Which DTO members the default variant owns, read by the store's overlay and the admin save guard.
        // Built from the registered content types, so a rendering-only host overlays translations too.
        // A page's layout is an invariant configuration relation (PageConfiguration.PageLayoutNodeId), overlaid from
        // the default page when a translation renders; a host adds its own InvariantRelation singletons the same way.
        foreach (var relation in InvariantConfigRelations.Of(typeof(PageDTO), typeof(PageConfiguration)))
            services.AddSingleton(relation);
        services.TryAddSingleton<InvariantFieldMap>(sp =>
            InvariantFieldMap.FromRegistry(
                sp.GetRequiredService<IContentTypeRegistry>(),
                sp.GetServices<InvariantRelation>()));

        // The content lifecycle gate (both modes: the registration sync and zone creation write on either host):
        // guards before every content action, handlers after it committed. It is also every store's recorder.
        services.TryAddScoped<IContentActorContext, HttpContentActorContext>();
        services.AddScoped<ContentLifecycle>();
        // Fails closed: with no authorization guard (no admin, none from the host) only the system may write.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentLifecycleGuard, AuthorizationLifecycleGuard>());
        services.AddScoped<IContentLifecycle>(sp => sp.GetRequiredService<ContentLifecycle>());
        services.AddScoped<IContentChangeRecorder>(sp => sp.GetRequiredService<ContentLifecycle>());
        // What every write handler is built from, and the registry the seeder, scheduler and relations write through.
        services.AddScoped<ContentWriteServices>();
        services.AddScoped<IContentWriteHandlerRegistry, ContentWriteHandlerRegistry>();
        services.AddScoped<ContentRelationRegistry>();

        // Content relations: one containment filter per request (shared by every store, so each node's
        // visibility is looked up once), the cross-type queries, save-time validation and the delete
        // cascade. Registered in both modes because every write handler depends on the last two.
        services.AddScoped<ContainmentVisibility>();
        // One URL builder for the public links that move with a culture prefix (navigation, article/widget links,
        // the page head's canonical and hreflang alternates).
        services.AddScoped<ICmsLinkBuilder, CmsLinkBuilder>();
        services.AddScoped<IContentRelations, ContentRelations>();
        services.AddScoped<IRelationBinder, RelationBinder>();
        services.AddSingleton<WebWayCMS.Forms.IRelationTargets, InstalledRelationTargets>();
        services.AddScoped<IContentDeleteService, ContentDeleteService>();
        // Zones and their items are containment children of pages and container items; items' write handler only
        // removes, so the cascade gets their deleter explicitly (zones' is ContentZoneModel).
        services.AddScoped<IContentDeleter, ZoneItemDeleter>();
        // Fills widget config fields bound to "inherit from parent" from what the item's ancestors render.
        // It reads only relation rows at the read context, so a rendering-only host resolves bindings too.
        services.AddScoped<Services.WidgetInheritance.IWidgetInheritanceResolver, Services.WidgetInheritance.WidgetInheritanceResolver>();

        // Every content store also registers its content type (IContentTypeRegistry). The names are the
        // registrations' starting names, matching the admin's labels; admins can change them.
        services.TryAddSingleton<IContentTypeRegistry, ContentTypeRegistry>();
        services.AddScoped<IContentTypeRegistrationService, ContentTypeRegistrationService>();
        AddContentStore<PageDTO>(services, "pages", "Page", "Pages");
        AddContentStore<PageLayoutDTO>(services, "pagelayouts", "Page Layout", "Page Layouts");
        AddContentStore<ArticleDTO>(services, "articles", "Article", "Articles");
        AddContentStore<ArticleListDTO>(services, "articlelists", "Article List", "Article Lists");
        AddContentStore<ContentBlockDTO>(services, "contentblocks", "Content Block", "Content Blocks");
        AddContentStore<ImageDTO>(services, "images", "Image", "Images");
        AddContentStore<ContentZoneDTO>(services, "contentzones", "Content Zone", "Content Zones");
        AddContentStore<ContentZoneItemDTO>(services, "contentzoneitems", "Content Zone Item", "Content Zone Items");
        AddContentStore<WidgetRegistrationDTO>(services, "widgets", "Widget", "Widgets");
        AddContentStore<PageControllerRegistrationDTO>(services, "pagetypes", "Page Type", "Page Types");
        AddContentStore<RouteDTO>(services, "routes", "Route", "Routes");
        AddContentStore<ContentTypeRegistrationDTO>(services, ContentTypeRegistrationModel.ContentTypeKey, "Content Type", "Content Types");

        // Registered for both deployment modes: a rendering-only host still serves media bytes.
        services.TryAddScoped<IMediaBlobStore, MediaBlobStore>();
        services.AddScoped<IMediaLibrary, MediaLibrary>();

        // Database logging's store (both modes; TryAdd, so a host's own ILogEntryStore wins). The writer side
        // (queue + flush service) is CmsLoggingRegistration's; the Log Viewer widget and MCP only read.
        services.TryAddScoped<WebWayCMS.Data.Services.Logging.ILogEntryStore, WebWayCMS.Data.Services.Logging.EfLogEntryStore>();

        // JSON content seeding writes through the write handlers. Both modes can resolve it; the admin host runs it
        // (a rendering-only host shares the admin host's database).
        services.AddScoped<WebWayCMS.Data.Services.IContentSeedRecordService, WebWayCMS.Data.Services.ContentSeedRecordService>();
        // Lets a seed file ship an image beside it via an @media:{path} token.
        services.AddScoped(sp => new SeedMediaResolver(
            sp.GetRequiredService<IMediaLibrary>(),
            sp.GetRequiredService<IOptions<MediaOptions>>().Value.MaxUploadBytes));
        services.AddScoped<IJsonContentSeeder, JsonContentSeeder>();

        services.AddScoped<ICmsTransaction, CmsTransaction>();
        services.AddScoped<IContentZoneService, ContentZoneService>();
        services.AddScoped<PageZoneTree>();
        // Work on a page set as a whole (pending changes, discard), and where its changes are reported.
        services.AddScoped<IPageSetService, PageSetService>();
        services.AddScoped<IPageSetRecorder, PageSetRecorder>();
        services.AddScoped<ContentStoreHooks>();
        // Page history: hears every page-set change, guards the versions it captured, serves the history preview.
        services.AddScoped<PageHistoryRecorder>();
        services.AddScoped<IPageHistoryRecorder>(sp => sp.GetRequiredService<PageHistoryRecorder>());
        services.AddScoped<IPageSetChangeHandler>(sp => sp.GetRequiredService<PageHistoryRecorder>());
        services.AddScoped<IPageHistoryService, PageHistoryService>();
        services.AddScoped<IPageSetSnapshotSource>(sp => sp.GetRequiredService<IPageHistoryService>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentVersionDeletionHook, PageHistoryVersionHook>());
        services.AddScoped<IWidgetRegistrationService, WidgetRegistrationService>();
        services.AddScoped<IPageControllerRegistrationService, PageControllerRegistrationService>();
        services.AddScoped<IFormComponentRegistrationService, FormComponentRegistrationService>();
    }

    internal static void AddContentStore<T>(
        IServiceCollection services, string contentTypeKey, string? displayName = null, string? pluralDisplayName = null)
        where T : class, IVersionedContent
    {
        services.AddSingleton(new ContentTypeDescriptor(contentTypeKey, typeof(T), displayName, pluralDisplayName));
        services.AddScoped<IContentStore<T>>(sp => new ContentStore<T>(
            sp.GetRequiredService<CmsDbContext>(),
            sp.GetRequiredService<IContentReadContext>(),
            sp.GetRequiredService<IChangeSetScope>(),
            sp.GetRequiredService<IContentUserContext>(),
            contentTypeKey,
            sp.GetRequiredService<ContainmentVisibility>(),
            sp.GetRequiredService<IContentReadCache>(),
            sp.GetRequiredService<IContentChangeRecorder>(),
            sp.GetRequiredService<IContentVariantScope>(),
            sp.GetRequiredService<IContentLifecycle>(),
            sp.GetRequiredService<InvariantFieldMap>(),
            sp.GetRequiredService<ContentStoreHooks>(),
            sp.GetRequiredService<IContentTypeRegistry>()));
    }

    private static void AddRoutingServices(IServiceCollection services)
    {
        services.AddSingleton<IPageControllerRegistry, PageControllerRegistry>();
        services.AddSingleton<ICMSRouteRegistry, CMSRouteRegistry>();
        services.AddScoped<ICMSRouteService, CMSRouteService>();
        services.AddScoped<IRouteRegistrationService, RouteRegistrationService>();
        services.AddScoped<CMSRouteTransformer>();
    }

    private static void AddDomainModels(IServiceCollection services, IReadOnlyList<Profile>? hostProfiles = null)
    {
        services.AddContentWriteHandler<ImageModel>();
        services.AddScoped<IImageReader, ImageReader>();
        // The page <head> (title, SEO, Open Graph) the layouts' <cms-page-head> tag helper emits.
        services.AddScoped<WebWayCMS.Pages.IPageHeadBuilder, WebWayCMS.Pages.PageHeadBuilder>();
        // The page layout a page renders in (its choice, else the site default) and the one whose zones a layout
        // file's layout zones show.
        services.AddScoped<WebWayCMS.Pages.IPageLayoutResolver, WebWayCMS.Pages.PageLayoutResolver>();
        services.AddContentWriteHandler<ContentBlockModel>();
        services.AddScoped<IContentBlockReader, ContentBlockReader>();

        services.AddContentWriteHandler<PageModel>();
        services.AddScoped<IPageReader, PageReader>();
        services.AddScoped<IPageModel>(sp => sp.GetRequiredService<PageModel>());

        services.AddContentWriteHandler<Models.PageLayout.PageLayoutModel>();
        services.AddScoped<Models.PageLayout.IPageLayoutModel>(sp => sp.GetRequiredService<Models.PageLayout.PageLayoutModel>());

        services.AddContentWriteHandler<ArticleListModel>();

        services.AddContentWriteHandler<ContentZoneModel>();
        services.AddContentWriteHandler<Models.ContentZone.ContentZoneItemModel>();
        services.AddScoped<IContentZoneReader, ContentZoneReader>();
        services.AddScoped<IContentZoneModel>(sp => sp.GetRequiredService<ContentZoneModel>());

        services.AddContentWriteHandler<WidgetRegistrationModel>();
        services.AddContentWriteHandler<PageControllerRegistrationModel>();
        services.AddContentWriteHandler<ContentTypeRegistrationModel>();
        services.AddContentWriteHandler<Models.Route.RouteModel>();

        // The Users widget owns its edit/{userId:guid} management route (registered when its page publishes).
        services.AddScoped<UsersViewComponent>();
        services.AddScoped<IRoutableViewComponent>(sp => sp.GetRequiredService<UsersViewComponent>());

        services.AddContentWriteHandler<ArticleModel>();
        services.AddScoped<IArticleReader, ArticleReader>();

        var mapperConfig = new MapperConfiguration(cfg =>
        {
            cfg.AddProfile(new MappingProfile());
            if (hostProfiles != null)
            {
                foreach (var profile in hostProfiles)
                    cfg.AddProfile(profile);
            }
        });
        services.AddSingleton<IMapper>(mapperConfig.CreateMapper());
    }

    private static void AddMvcApplicationParts(IServiceCollection services, IReadOnlyList<System.Reflection.Assembly>? hostAssemblies = null)
    {
        services.Configure<MvcOptions>(_ => { });
        // WebWayCMS.Admin carries compiled views, so it registers itself as an application part in
        // every host that references it (ProvideApplicationPartFactoryAttribute) — a rendering-only
        // host discovers AdminContentController's {contentType:admincontenttype} routes too. The
        // constraint resolves to false there (no handler registry), so the routes never match; it
        // still must be in the constraint map or the route matcher throws on first request.
        services.Configure<RouteOptions>(o =>
            o.ConstraintMap[AdminContentTypeConstraint.Name] = typeof(AdminContentTypeConstraint));
        services.AddControllersWithViews().ConfigureApplicationPartManager(apm =>
        {
            AddAssemblyPart(apm, typeof(GenericPageController).Assembly, includeCompiledRazor: false);

            AddAssemblyPart(apm, typeof(FormFieldsTagHelper).Assembly, includeCompiledRazor: false);

            AddAssemblyPart(apm, typeof(ContentZoneViewComponent).Assembly, includeCompiledRazor: true);

            if (hostAssemblies != null)
            {
                foreach (var assembly in hostAssemblies)
                    AddAssemblyPart(apm, assembly, includeCompiledRazor: true);
            }
        });

        DecorateRazorPageActivator(services);
    }

    /// <summary>
    /// Wraps MVC's <see cref="IRazorPageActivator"/> in <see cref="WebWayCMS.Pages.CmsLayoutPageActivator"/>, which puts a
    /// page controller's view in its page layout. Idempotent (both deployment modes' registrations call it).
    /// </summary>
    private static void DecorateRazorPageActivator(IServiceCollection services)
    {
        var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(IRazorPageActivator));
        if (descriptor == null || services.Any(d => d.ServiceType == typeof(WebWayCMS.Pages.CmsLayoutPageActivator)))
            return;

        services.Remove(descriptor);
        services.Add(new ServiceDescriptor(
            typeof(IRazorPageActivator),
            sp => new WebWayCMS.Pages.CmsLayoutPageActivator(
                descriptor.ImplementationInstance as IRazorPageActivator
                ?? (IRazorPageActivator)(descriptor.ImplementationFactory?.Invoke(sp)
                    ?? ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!))),
            descriptor.Lifetime));
        // Also the marker that the decoration is in place.
        services.Add(new ServiceDescriptor(typeof(WebWayCMS.Pages.CmsLayoutPageActivator),
            sp => (WebWayCMS.Pages.CmsLayoutPageActivator)sp.GetRequiredService<IRazorPageActivator>(), descriptor.Lifetime));
    }

    private static void AddAssemblyPart(ApplicationPartManager apm, System.Reflection.Assembly assembly, bool includeCompiledRazor)
    {
        if (!apm.ApplicationParts.Any(p => p.Name == assembly.GetName().Name))
        {
            apm.ApplicationParts.Add(new AssemblyPart(assembly));
            if (includeCompiledRazor)
                apm.ApplicationParts.Add(new CompiledRazorAssemblyPart(assembly));
        }
    }
}
