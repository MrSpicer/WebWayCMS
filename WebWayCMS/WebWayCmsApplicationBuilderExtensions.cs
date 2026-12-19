using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Caching;
using WebWayCMS.Startup;

namespace WebWayCMS;

public static class WebWayCmsApplicationBuilderExtensions
{
    /// <summary>
    /// Applies pending migrations, seeds the code-based registrations (content types, widgets, form components, page types), and configures the rendering
    /// middleware pipeline. Seeds no content (the admin host sharing the database seeds the pages), and
    /// no admin roles/user or MCP.
    /// </summary>
    public static WebApplication UseWebWayCmsRendering(this WebApplication app, bool throwOnError = true)
    {
        return app.UseCms(seedContent: false, throwOnError);
    }

    /// <summary>
    /// Applies pending migrations, seeds roles/admin user and the JSON content seed (which includes the
    /// CMS's own Home, Dashboard, Users and Roles pages), and configures the full admin middleware pipeline including MCP.
    /// </summary>
    public static WebApplication UseWebWayCmsAdmin(this WebApplication app, bool throwOnError = true)
    {
        return app.UseCms(seedContent: true, throwOnError);
    }

    /// <summary>
    /// Backwards-compatible entry point. Delegates to <see cref="UseWebWayCmsAdmin"/>.
    /// </summary>
    public static WebApplication UseWebWayCms(this WebApplication app, bool throwOnError = true)
    {
        return UseWebWayCmsAdmin(app, throwOnError);
    }

    private static WebApplication UseCms(this WebApplication app, bool seedContent, bool throwOnError)
    {
        // Singletons are lazy: resolving the invalidation subscriber at startup is what runs its
        // constructor and subscribes it to the generation's Changed event (nothing else resolves it).
        app.Services.GetRequiredService<CmsCacheInvalidation>();
        // One host at a time, for the whole sequence: hosts that start together must not migrate or seed twice.
        app.RunProvisioning(throwOnError, () =>
        {
            app.ApplyCmsPendingMigrations(throwOnError);
            app.EnsureDefaultSite(throwOnError);
            app.RunBootSteps(CmsBootPosition.BeforeRegistrations, throwOnError);
            app.EnsureContentTypeRegistrationsSeeded(throwOnError);
            app.EnsureWidgetRegistrationsSeeded(throwOnError);
            app.EnsureFormComponentRegistrationsSeeded(throwOnError);
            app.EnsurePageControllerRegistrationsSeeded(throwOnError);
            app.EnsureCodeBasedRoutesSeeded(throwOnError);
            app.RunBootSteps(CmsBootPosition.BeforeContent, throwOnError);
            if (seedContent)
                app.EnsureJsonContentSeeded(throwOnError);
            app.RunBootSteps(CmsBootPosition.AfterContent, throwOnError);
        });
        return app.ConfigureCmsPipeline();
    }
}
