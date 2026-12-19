using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using WebWayCMS.Admin.Slots;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Routing;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Data.Services;
using WebWayCMS.Media;
using WebWayCMS.Services.ContentWriting;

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
        services.AddCmsBootStep(CmsBootPosition.BeforeRegistrations, "Content type and relation checks", CmsRelationValidator.ValidateAsync);
        services.AddCmsBootStep(CmsBootPosition.BeforeRegistrations, "Roles and first admin", CmsIdentitySeeder.SeedAsync);
        // The selected-culture cookie sets the request culture and write variant before routing, so the Dashboard and
        // the admin editors load the selected culture (an unknown/disabled tag falls back to default).
        services.AddCmsPipelineStep(CmsPipelinePosition.BeforeRouting, app => app.UseMiddleware<AdminCultureMiddleware>());
        // The handlers' role rule, asked by the content lifecycle gate before every content action.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<WebWayCMS.Data.Services.Lifecycle.IContentAuthorizationGuard, RoleLifecycleGuard>());
        // The constraint's key set, read once instead of building every handler per /wadmin/* request.
        services.AddSingleton<AdminContentTypeKeys>();
        // A CMS route at /wadmin/{registered content type} would be shadowed by AdminContentController.
        services.AddScoped<WebWayCMS.Data.Services.IAdminRouteReservations, AdminContentRouteReservations>();
        // Relation declarations of every handler's upsert view model (delete policy, startup validation).
        // The "inherit from parent" choices of a widget config form: what the item's saved ancestors render.
        services.AddScoped<Services.WidgetInheritance.IWidgetAncestry, Services.WidgetInheritance.WidgetAncestry>();
        services.AddScoped<Services.WidgetInheritance.IWidgetInheritOptionsProvider, Services.WidgetInheritance.WidgetInheritOptionsProvider>();
        services.AddScoped<Models.PageHistory.IPageHistoryModel, Models.PageHistory.PageHistoryModel>();
        services.AddAdminSlot<PageHistorySlotViewComponent>(AdminSlot.PageEditorActions);
        // The /wadmin Dashboard: per-type counts and recent changes over every registered content type.
        services.AddScoped<WebWayCMS.Data.Services.ContentTypes.IContentOverviewService, WebWayCMS.Data.Services.ContentTypes.ContentOverviewService>();
        services.AddScoped<Models.Dashboard.IDashboardModel, Models.Dashboard.DashboardModel>();
        // Concurrent editing awareness: presence, the change feed and its lifecycle handler.
        CmsEditingRegistration.AddEditingAwareness(services, configuration);
        services.AddScoped<IAdminScreenObserver, EditingScreenObserver>();
        services.AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.Head);
        services.AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.ScreenNotice);
        services.AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.Scripts);

        // Replace the rendering-only published read context with the preview-aware one.
        services.AddScoped<WebWayCMS.Data.Services.IContentReadContext, PreviewAwareReadContext>();

        // Each content type's admin screens, over the write handler CmsRenderingRegistration registers.
        services.AddAdminCrudHandler<Models.ContentBlock.ContentBlockAdminHandler>();
        services.AddAdminCrudHandler<Models.Image.ImageAdminHandler>();
        services.AddAdminCrudHandler<Models.Page.PageAdminHandler>();
        services.AddAdminCrudHandler<Models.PageLayout.PageLayoutAdminHandler>();
        services.AddAdminCrudHandler<Models.Article.ArticleListAdminHandler>();
        services.AddAdminCrudHandler<Models.Article.ArticleAdminHandler>();
        services.AddAdminCrudHandler<Models.ContentZone.ContentZoneAdminHandler>();
        services.AddAdminCrudHandler<Models.ContentZone.ContentZoneItemAdminHandler>();
        services.AddAdminCrudHandler<Models.WidgetRegistration.WidgetRegistrationAdminHandler>();
        services.AddAdminCrudHandler<Models.PageControllerRegistration.PageControllerRegistrationAdminHandler>();
        services.AddAdminCrudHandler<Models.ContentTypeRegistration.ContentTypeRegistrationAdminHandler>();
        services.AddAdminCrudHandler<Models.Route.RouteAdminHandler>();
        // Not content types: they have no store, so no write handler either.
        services.AddAdminCrudHandler<Models.CMSRoute.CMSRouteModel>();
        services.AddAdminCrudHandler<Models.FormComponentRegistration.FormComponentRegistrationModel>();

        // User management: the Users / User Roles widgets' actions and the MCP user tools.
        services.AddScoped<WebWayCMS.Users.IUserAccountLinks, WebWayCMS.Users.UserAccountLinks>();
        services.AddScoped<WebWayCMS.Users.IUserAccountEmails, WebWayCMS.Users.UserAccountEmails>();
        services.AddScoped<WebWayCMS.Users.IUserManagementModel, WebWayCMS.Users.UserManagementModel>();

        // MCP personal access tokens (Identity → Manage → API tokens, /wadmin/apitokens, the /mcp scheme).
        services.AddScoped<WebWayCMS.Data.Services.IApiTokenService, WebWayCMS.Data.Services.ApiTokenService>();

        // The admin variant switcher: the free culture axis, any paid module's axes, and the filter that turns
        // ?culture=/?segment= into the request's write variant.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<WebWayCMS.Services.Variants.IContentVariantAxis, Admin.Variants.CultureAdminVariantAxis>());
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
