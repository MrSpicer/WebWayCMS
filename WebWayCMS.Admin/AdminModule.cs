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

using WebWayCMS.Admin.Localization;
using WebWayCMS.Admin.Navigation;
using WebWayCMS.Admin.Slots;
using WebWayCMS.Caching;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Forms.Localization;
using WebWayCMS.Routing;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Startup;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Admin.AdminModule))]

namespace WebWayCMS.Admin;

/// <summary>The admin at <c>/wadmin</c>: the content screens, the zone editor, the preview, the form controls and the role rules for writing content.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class AdminModule : IWebWayCmsModule
{
    public CmsHostKinds HostKinds => CmsHostKinds.Admin;

    public IReadOnlyCollection<Type> DependsOn => [typeof(WebWayCMS.Accounts.AccountsModule)];

    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(AdminModule).Assembly);
        services.AddSingleton(new CmsScriptTexts(AdminScriptTexts.Keys));
        cms.AddCookie(new WebWayCMS.Cookies.CookieDeclaration(
            WebWayCMS.Data.Services.Variants.AdminCultureSelection.CookieName,
            "Remembers the language you chose in the admin.", TimeSpan.FromDays(365), WebWayCMS.Cookies.CookieCategory.Preferences));
        services.Configure<RouteOptions>(o =>
        {
            o.ConstraintMap["notreserved"] = typeof(NotReservedConstraint);
            o.ConstraintMap[AdminContentTypeConstraint.Name] = typeof(AdminContentTypeConstraint);
        });
        services.AddSingleton(new AdminNavLink("/wadmin/apitokens", "API Tokens"));
        services.AddScoped<IAdminHandlerRegistry, AdminHandlerRegistry>();
        // What the MCP tools and the management API do with content, over the admin handlers.
        services.AddScoped<WebWayCMS.Services.ContentOperations.IContentOperations, WebWayCMS.Services.ContentOperations.ContentOperationService>();
        services.AddCmsBootStep(CmsBootPosition.BeforeRegistrations, "Content type and relation checks", CmsRelationValidator.ValidateAsync);
        // The selected-culture cookie sets the request culture and write variant before routing, so the Dashboard and
        // the admin editors load the selected culture (an unknown/disabled tag falls back to default).
        services.AddCmsPipelineStep(CmsPipelinePosition.BeforeRouting, app => app.UseMiddleware<AdminCultureMiddleware>());
        // A signed-in user's safe requests list only the content they may view.
        services.AddCmsPipelineStep(CmsPipelinePosition.BeforeRouting, app => app.UseMiddleware<ContentReadFilterMiddleware>());
        // The declared default permission rules, stored once each; never by a rendering-only host.
        services.AddCmsBootStep(CmsBootPosition.BeforeRegistrations, "Default permission rules",
            WebWayCMS.Data.Services.Permissions.PermissionDefaultsSeeder.RunAsync, CmsBootStepScope.NoSite);
        // The permission rules, asked by the content lifecycle gate before every content action.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<WebWayCMS.Data.Services.Lifecycle.IContentAuthorizationGuard, WebWayCMS.Services.Permissions.PermissionLifecycleGuard>());
        // The constraint's key set, read once instead of building every handler per /wadmin/* request.
        services.AddSingleton<AdminContentTypeKeys>();
        // A CMS route at /wadmin/{registered content type} would be shadowed by AdminContentController.
        services.AddScoped<WebWayCMS.Data.Services.IAdminRouteReservations, AdminContentRouteReservations>();
        // The "inherit from parent" choices of a widget config form: what the item's saved ancestors render.
        services.AddScoped<Services.WidgetInheritance.IWidgetAncestry, Services.WidgetInheritance.WidgetAncestry>();
        services.AddScoped<Services.WidgetInheritance.IWidgetInheritOptionsProvider, Services.WidgetInheritance.WidgetInheritOptionsProvider>();

        // The preview-aware read context; the kernel's published one steps aside.
        services.AddScoped<WebWayCMS.Data.Services.IContentReadContext, PreviewAwareReadContext>();

        // Each content type's admin screens, over the write handler CmsRenderingRegistration registers.
        services.AddAdminCrudHandler<Models.Page.PageAdminHandler>();
        services.AddAdminCrudHandler<Models.PageLayout.PageLayoutAdminHandler>();
        services.AddAdminCrudHandler<Models.ContentZone.ContentZoneAdminHandler>();
        services.AddAdminCrudHandler<Models.ContentZone.ContentZoneItemAdminHandler>();
        services.AddAdminCrudHandler<Models.WidgetRegistration.WidgetRegistrationAdminHandler>();
        services.AddAdminCrudHandler<Models.PageControllerRegistration.PageControllerRegistrationAdminHandler>();
        services.AddAdminCrudHandler<Models.ContentTypeRegistration.ContentTypeRegistrationAdminHandler>();
        services.AddAdminCrudHandler<Models.Route.RouteAdminHandler>();
        // Not content types: they have no store, so no write handler either.
        services.AddAdminCrudHandler<Models.CMSRoute.CMSRouteModel>();
        services.AddAdminCrudHandler<Models.FormComponentRegistration.FormComponentRegistrationModel>();

        // The admin variant switcher: the free culture axis, any paid module's axes, and the filter that turns
        // ?culture=/?segment= into the request's write variant.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<WebWayCMS.Services.Variants.IContentVariantAxis, Variants.CultureAdminVariantAxis>());
        services.AddScoped<Variants.ContentVariantScopeFilter>();
        services.Configure<MvcOptions>(o => o.Filters.Add<Variants.ContentVariantScopeFilter>());
        // Validation errors and JSON { error } replies in the admin's language.
        services.Configure<MvcOptions>(o => o.Filters.Add<Localization.MessageLocalizationFilter>());
        // One batched read for the list rows' "translations" tags.
        services.AddScoped<WebWayCMS.Data.Services.Variants.IContentVariantLookup, WebWayCMS.Data.Services.Variants.ContentVariantLookup>();
    }
}
