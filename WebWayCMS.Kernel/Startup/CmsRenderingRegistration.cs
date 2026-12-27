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
using WebWayCMS.Cookies;
using WebWayCMS.Controllers;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Review;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Interfaces;
using WebWayCMS.Linking;
using WebWayCMS.Mapping;
using WebWayCMS.Models.CMSRoute;
using WebWayCMS.Models.ContentTypeRegistration;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.FormComponentRegistration;
using WebWayCMS.Models.Page;
using WebWayCMS.Models.PageControllerRegistration;
using WebWayCMS.Models.WidgetRegistration;
using WebWayCMS.Pages;
using WebWayCMS.PersonalData;
using WebWayCMS.Routing;
using WebWayCMS.Services;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.RecycleBin;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.Themes;
using WebWayCMS.TagHelpers;
using WebWayCMS.ViewComponents;
using WebWayCMS.ViewComponents.SlotDiscovery;
using WebWayCMS.Views;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsRenderingRegistration
{
    internal static void AddRenderingCoreTypes(
        IServiceCollection services,
        IReadOnlyList<Profile>? hostProfiles = null,
        IReadOnlyList<System.Reflection.Assembly>? hostAssemblies = null,
        IReadOnlyCollection<string>? skippedAssemblies = null,
        bool isAdminHost = false,
        IReadOnlyList<InstalledTheme>? themes = null,
        IReadOnlyList<System.Reflection.Assembly>? themeAssemblies = null)
    {
        services.AddHttpContextAccessor();
        services.TryAddSingleton<ICookieRegistry, CookieRegistry>();
        services.TryAddSingleton<IThemeContext, ThemeContext>();
        services.AddSingleton<IThemeCatalog>(new ThemeCatalog(themes ?? Array.Empty<InstalledTheme>()));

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
        services.AddScoped<IThemeViewDiscovery, ThemeViewDiscovery>();
        services.AddScoped<IPageThemeResolver, PageThemeResolver>();
        // Finds a container widget's zones by rendering it (a view change moves its content along).
        services.AddScoped<IWidgetSlotDiscovery, ViewComponentSlotDiscovery>();
        services.AddScoped<IFormFieldViewResolver, FormFieldViewResolver>();

        services.AddSingleton<IWidgetRegistry, WidgetRegistry>();
        services.AddSingleton<IFormComponentRegistry, FormComponentRegistry>();
        services.AddScoped<IFormComponentResolver, FormComponentResolver>();

        AddContentServices(services);
        AddRoutingServices(services);
        AddDomainModels(services, hostProfiles);
        AddMvcApplicationParts(services, hostAssemblies, skippedAssemblies, isAdminHost, themeAssemblies);
    }

    private static void AddContentServices(IServiceCollection services)
    {
        // TryAdd: the admin registers its preview-aware one.
        services.TryAddScoped<IContentReadContext, PublishedContentReadContext>();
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
        // Nothing changes an item in the recycle bin until it is restored.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentLifecycleGuard, RecycleBinLifecycleGuard>());
        services.AddScoped<IContentLifecycle>(sp => sp.GetRequiredService<ContentLifecycle>());
        services.AddScoped<IContentChangeRecorder>(sp => sp.GetRequiredService<ContentLifecycle>());
        // Changes to roles, users' roles, permission rules and limited tokens: one event per scope, to the access handlers.
        services.TryAddScoped<IAccessChangeRecorder, AccessChangeRecorder>();
        // Personal data redaction of a content item's versions (the admin action runs it through the lifecycle gate).
        services.TryAddScoped<WebWayCMS.Data.Services.Redaction.IContentRedactionService, WebWayCMS.Data.Services.Redaction.ContentRedactionService>();
        // The kernel's part of a user's personal data: content authorship and schedules, in each tenant database.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPersonalDataContributor, ContentPersonalDataContributor>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPersonalDataScheduleSource, ContentPersonalDataContributor>());
        // What every write handler is built from, and the registry the seeder, scheduler and relations write through.
        services.AddScoped<ContentWriteServices>();
        services.AddScoped<IContentWriteHandlerRegistry, ContentWriteHandlerRegistry>();
        // The permissions the kernel, the modules and the host declare (modules add theirs with AddPermission).
        foreach (var permission in KernelPermissions.Definitions)
            services.AddSingleton(permission);
        foreach (var rule in KernelPermissions.DefaultRules)
            services.AddSingleton(rule);
        services.AddScoped<IPermissionCatalogue, PermissionCatalogue>();
        // The rule evaluator: both modes, since the public site checks the Everyone and Signed-in rules too.
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IContentAncestry, ContentAncestry>();
        services.AddScoped<IItemPermissions, ItemPermissions>();
        services.AddScoped<IContentPermissionFilters, ContentPermissionFilters>();
        // Which types need approval (a site setting), and the page draft a widget edit opens on such a type.
        services.AddScoped<IContentReviewPolicy>(sp => new ContentReviewPolicy(sp.GetService<ISiteSettings>()));
        services.AddScoped<IContentDraftOpener, WebWayCMS.Services.Review.ContentDraftOpener>();
        services.AddScoped<IContentReviewLookup, ContentReviewLookup>();
        services.AddScoped<IContentFieldGuard, ContentFieldGuard>();
        services.AddScoped<IContentFieldAccess, ContentFieldAccess>();
        // The components the permission rules can name: a zone item's widget, a page's page type.
        services.AddScoped<IContentComponentDescriber, ZoneItemComponentDescriber>();
        services.AddScoped<IContentComponentDescriber, PageComponentDescriber>();
        // [RequirePermission(key)] in place of role checks: its policies, met by the permission rules.
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, PermissionAuthorizationHandler>();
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
        services.AddScoped<IRecycleBinService, RecycleBinService>();
        // A delete moves the item to the recycle bin, through the same cascade.
        services.AddScoped<IRecycleBinStore, RecycleBinStore>();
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
        // Zones and widgets are delivered only inside their page; the rest describes the installation, not its content.
        AddContentStore<PageLayoutDTO>(services, "pagelayouts", "Page Layout", "Page Layouts", delivered: false);
        AddContentStore<ContentZoneDTO>(services, "contentzones", "Content Zone", "Content Zones", delivered: false);
        AddContentStore<ContentZoneItemDTO>(services, "contentzoneitems", "Content Zone Item", "Content Zone Items", delivered: false);
        AddContentStore<WidgetRegistrationDTO>(services, "widgets", "Widget", "Widgets", ContentTypeScope.Tenant, delivered: false);
        AddContentStore<PageControllerRegistrationDTO>(services, "pagetypes", "Page Type", "Page Types", ContentTypeScope.Tenant, delivered: false);
        AddContentStore<RouteDTO>(services, "routes", "Route", "Routes", delivered: false);
        AddContentStore<ContentTypeRegistrationDTO>(services, ContentTypeRegistrationModel.ContentTypeKey, "Content Type", "Content Types", ContentTypeScope.Tenant, delivered: false);

        // JSON content seeding writes through the write handlers. Every host runs it, so a standalone kernel host has a
        // Home page; hosts that share a database take turns.
        services.AddScoped<WebWayCMS.Data.Services.IContentSeedRecordService, WebWayCMS.Data.Services.ContentSeedRecordService>();
        services.AddScoped<IJsonContentSeeder, JsonContentSeeder>();

        services.AddScoped<ICmsTransaction, CmsTransaction>();
        services.AddScoped<IContentZoneService, ContentZoneService>();
        services.AddScoped<PageZoneTree>();
        // Work on a page set as a whole (pending changes, discard), and where its changes are reported.
        services.AddScoped<IPageSetService, PageSetService>();
        services.AddScoped<IPageSetRecorder, PageSetRecorder>();
        services.AddScoped<ContentStoreHooks>();
        services.AddScoped<IWidgetRegistrationService, WidgetRegistrationService>();
        services.AddScoped<IPageControllerRegistrationService, PageControllerRegistrationService>();
        services.AddScoped<IFormComponentRegistrationService, FormComponentRegistrationService>();
    }

    internal static void AddContentStore<T>(
        IServiceCollection services, string contentTypeKey, string? displayName = null, string? pluralDisplayName = null,
        ContentTypeScope scope = ContentTypeScope.Site, bool delivered = true)
        where T : class, IVersionedContent
    {
        services.AddSingleton(new ContentTypeDescriptor(contentTypeKey, typeof(T), displayName, pluralDisplayName, scope) { IsDelivered = delivered });
        services.AddKeyedScoped<IPublishedContentReader, PublishedContentReader<T>>(IPublishedContentReader.KeyOf(contentTypeKey));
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
            sp.GetRequiredService<IContentTypeRegistry>(),
            scope,
            sp.GetService<IContentPermissionFilters>()));
    }

    private static void AddRoutingServices(IServiceCollection services)
    {
        services.AddSingleton<IPageControllerRegistry, PageControllerRegistry>();
        services.AddSingleton<ICMSRouteRegistry, CMSRouteRegistry>();
        services.AddScoped<ICMSRouteService, CMSRouteService>();
        services.AddScoped<IRouteRegistrationService, RouteRegistrationService>();
        services.AddScoped<ICmsUrlMatcher, CmsUrlMatcher>();
        services.AddScoped<CMSRouteTransformer>();
    }

    private static void AddDomainModels(IServiceCollection services, IReadOnlyList<Profile>? hostProfiles = null)
    {
        // The page <head> (title, SEO, Open Graph) the layouts' <cms-page-head> tag helper emits.
        services.AddScoped<WebWayCMS.Pages.IPageHeadBuilder, WebWayCMS.Pages.PageHeadBuilder>();
        // The page layout a page renders in (its choice, else the site default) and the one whose zones a layout
        // file's layout zones show.
        services.AddScoped<WebWayCMS.Pages.IPageLayoutResolver, WebWayCMS.Pages.PageLayoutResolver>();

        services.AddContentWriteHandler<PageModel>();
        services.AddScoped<IPageReader, PageReader>();
        services.AddScoped<IPageModel>(sp => sp.GetRequiredService<PageModel>());

        services.AddContentWriteHandler<Models.PageLayout.PageLayoutModel>();
        services.AddScoped<Models.PageLayout.IPageLayoutModel>(sp => sp.GetRequiredService<Models.PageLayout.PageLayoutModel>());


        services.AddContentWriteHandler<ContentZoneModel>();
        services.AddContentWriteHandler<Models.ContentZone.ContentZoneItemModel>();
        services.AddScoped<IContentZoneReader, ContentZoneReader>();
        services.AddScoped<IContentZoneModel>(sp => sp.GetRequiredService<ContentZoneModel>());

        services.AddContentWriteHandler<WidgetRegistrationModel>();
        services.AddContentWriteHandler<PageControllerRegistrationModel>();
        services.AddContentWriteHandler<ContentTypeRegistrationModel>();
        services.AddContentWriteHandler<Models.Route.RouteModel>();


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

    private static void AddMvcApplicationParts(
        IServiceCollection services,
        IReadOnlyList<System.Reflection.Assembly>? hostAssemblies,
        IReadOnlyCollection<string>? skippedAssemblies,
        bool isAdminHost,
        IReadOnlyList<System.Reflection.Assembly>? themeAssemblies)
    {
        // A content module's admin screens (e.g. its upload API) need the admin's services.
        if (!isAdminHost)
            services.Configure<MvcOptions>(o => o.Conventions.Add(new AdminHostOnlyConvention()));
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

            // MVC finds every referenced assembly by itself. A module that does not apply to this kind of host
            // registered no services, so its controllers and views must not be reachable.
            foreach (var part in apm.ApplicationParts.Where(p => skippedAssemblies?.Contains(p.Name) == true).ToList())
                apm.ApplicationParts.Remove(part);

            if (themeAssemblies != null)
            {
                foreach (var assembly in themeAssemblies)
                {
                    var name = assembly.GetName().Name;
                    if (apm.ApplicationParts.Any(p => p.Name == name && p is not CompiledRazorAssemblyPart))
                        apm.ApplicationParts.Remove(apm.ApplicationParts.First(p => p.Name == name && p is not CompiledRazorAssemblyPart));
                    if (!apm.ApplicationParts.Any(p => p.Name == name && p is CompiledRazorAssemblyPart))
                        apm.ApplicationParts.Add(new CompiledRazorAssemblyPart(assembly));
                }
            }
        });

        // The pipeline maps Razor Pages on every host: the account pages and a host's own.
        services.AddRazorPages();

        // Theme lookup runs after the built-in expanders, so it prefixes the page locations they add too.
        services.Configure<RazorViewEngineOptions>(options =>
            options.ViewLocationExpanders.Add(new ThemeViewLocationExpander()));
        services.Replace(ServiceDescriptor.Singleton<IRazorViewEngine, ThemeRazorViewEngine>());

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
