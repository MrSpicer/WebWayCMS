using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Routing;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Data.Services;
using WebWayCMS.Media;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsAdminRegistration
{
    internal static void MapAdminTypes(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RouteOptions>(o =>
        {
            o.ConstraintMap["notreserved"] = typeof(NotReservedConstraint);
            o.ConstraintMap[AdminContentTypeConstraint.Name] = typeof(AdminContentTypeConstraint);
        });
        services.AddScoped<IAdminHandlerRegistry, AdminHandlerRegistry>();
        // The handlers' role rule, asked by the content lifecycle gate before every content action.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<WebWayCMS.Data.Services.Lifecycle.IContentLifecycleGuard, RoleLifecycleGuard>());
        // The constraint's key set, read once instead of building every handler per /wadmin/* request.
        services.AddSingleton<AdminContentTypeKeys>();
        // A CMS route at /wadmin/{registered content type} would be shadowed by AdminContentController.
        services.AddScoped<WebWayCMS.Data.Services.IAdminRouteReservations, AdminContentRouteReservations>();
        // Relation declarations of every handler's upsert view model (delete policy, startup validation).
        services.AddScoped<Services.Relations.ContentRelationRegistry>();
        // The "inherit from parent" choices of a widget config form: what the item's saved ancestors render.
        services.AddScoped<Services.WidgetInheritance.IWidgetAncestry, Services.WidgetInheritance.WidgetAncestry>();
        services.AddScoped<Services.WidgetInheritance.IWidgetInheritOptionsProvider, Services.WidgetInheritance.WidgetInheritOptionsProvider>();
        services.AddScoped<Models.PageHistory.IPageHistoryModel, Models.PageHistory.PageHistoryModel>();
        // The /wadmin Dashboard: per-type counts and recent changes over every registered content type.
        services.AddScoped<WebWayCMS.Data.Services.ContentTypes.IContentOverviewService, WebWayCMS.Data.Services.ContentTypes.ContentOverviewService>();
        services.AddScoped<Models.Dashboard.IDashboardModel, Models.Dashboard.DashboardModel>();
        // Concurrent editing awareness: presence, the change feed and its lifecycle handler.
        CmsEditingRegistration.AddEditingAwareness(services, configuration);

        // Replace the rendering-only published read context with the preview-aware one.
        services.AddScoped<WebWayCMS.Data.Services.IContentReadContext, PreviewAwareReadContext>();

        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.ContentBlock.ContentBlockModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.Image.ImageModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.Page.PageModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.PageLayout.PageLayoutModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.Article.ArticleListModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.Article.ArticleModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.ContentZone.ContentZoneModel>());
        services.AddScoped<Models.ContentZone.ContentZoneItemModel>();
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.ContentZone.ContentZoneItemModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.WidgetRegistration.WidgetRegistrationModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.PageControllerRegistration.PageControllerRegistrationModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.ContentTypeRegistration.ContentTypeRegistrationModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.CMSRoute.CMSRouteModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.FormComponentRegistration.FormComponentRegistrationModel>());
        services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<Models.Route.RouteModel>());

        // User management: the Users / User Roles widgets' actions and the MCP user tools.
        services.AddScoped<WebWayCMS.Users.IUserAccountLinks, WebWayCMS.Users.UserAccountLinks>();
        services.AddScoped<WebWayCMS.Users.IUserAccountEmails, WebWayCMS.Users.UserAccountEmails>();
        services.AddScoped<WebWayCMS.Users.IUserManagementModel, WebWayCMS.Users.UserManagementModel>();

        // MCP personal access tokens (Identity → Manage → API tokens, /wadmin/apitokens, the /mcp scheme).
        services.AddScoped<WebWayCMS.Data.Services.IApiTokenService, WebWayCMS.Data.Services.ApiTokenService>();

        // JSON content seeding (admin mode only — a rendering-only host has no IAdminHandlerRegistry).
        // The seed sources and ContentSeedOptions are registered in both modes (CmsSiteRegistration), which read
        // the seed's site block.
        services.AddScoped<WebWayCMS.Data.Services.IContentSeedRecordService, WebWayCMS.Data.Services.ContentSeedRecordService>();
        // Lets a seed file ship an image beside it via an @media:{path} token.
        services.AddScoped(sp => new SeedMediaResolver(
            sp.GetRequiredService<IMediaLibrary>(),
            sp.GetRequiredService<IOptions<MediaOptions>>().Value.MaxUploadBytes));
        services.AddScoped<IJsonContentSeeder, JsonContentSeeder>();

        // The admin variant switcher: the free culture axis, any paid module's axes, and the filter that turns
        // ?culture=/?segment= into the request's write variant.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<WebWayCMS.Services.Variants.IAdminVariantAxis, Admin.Variants.CultureAdminVariantAxis>());
        services.AddScoped<Admin.Variants.ContentVariantScopeFilter>();
        services.Configure<MvcOptions>(o => o.Filters.Add<Admin.Variants.ContentVariantScopeFilter>());
        // Validation errors and JSON { error } replies in the admin's language.
        services.Configure<MvcOptions>(o => o.Filters.Add<Admin.Localization.MessageLocalizationFilter>());
        // One batched read for the list rows' "translations" tags.
        services.AddScoped<WebWayCMS.Data.Services.Variants.IContentVariantLookup, WebWayCMS.Data.Services.Variants.ContentVariantLookup>();

        services.Configure<MvcOptions>(_ => { });
        services.AddControllersWithViews().ConfigureApplicationPartManager(apm =>
        {
            var adminAsm = typeof(AdminContentController).Assembly;
            if (!apm.ApplicationParts.Any(p => p.Name == adminAsm.GetName().Name))
            {
                apm.ApplicationParts.Add(new AssemblyPart(adminAsm));
                apm.ApplicationParts.Add(new CompiledRazorAssemblyPart(adminAsm));
            }
        });
    }
}
