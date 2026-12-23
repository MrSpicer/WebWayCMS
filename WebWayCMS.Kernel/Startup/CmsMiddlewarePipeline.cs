using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Serilog;
using Serilog.Extensions.Hosting;

using WebWayCMS.Caching;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Routing;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsMiddlewarePipeline
{
    internal static WebApplication ConfigureCmsPipeline(this WebApplication app)
    {
        ConfigureMiddleware(app);
        app.MapCmsEndpoints();
        return app;
    }

    private static void ApplySteps(WebApplication app, CmsPipelinePosition position)
    {
        foreach (var step in app.Services.GetServices<CmsPipelineStep>().Where(s => s.Position == position))
            step.Configure(app);
    }

    private static void ConfigureMiddleware(WebApplication app)
    {
        app.UseForwardedHeaders();
        app.UseHsts();
        app.UseHttpsRedirection();

        // After the HTTPS redirect (so 307s aren't logged as full requests) and early enough to time the
        // whole pipeline. Serilog's request-logging middleware resolves DiagnosticContext from DI, which
        // only UseCmsSerilog()/AddSerilog registers — a host on the default MS logging providers gets no
        // summary line rather than a startup crash.
        if (app.Services.GetService<DiagnosticContext>() is not null)
            app.UseSerilogRequestLogging();

        // The site comes from the host name, so it is resolved after the forwarded headers and before anything reads
        // content, and what the host name does not serve is refused before any endpoint can match.
        app.UseMiddleware<SiteHostMiddleware>();
        app.UseMiddleware<ThemeSelectionMiddleware>();
        if (app.Services.GetRequiredService<IOptions<TenancyOptions>>().Value.IsIsolated)
        {
            app.Use(async (context, next) =>
            {
                if (context.Request.Path.StartsWithSegments("/Identity", StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                await next();
            });
        }

        var hostCspOptions = app.Services.GetRequiredService<IOptions<CspOptions>>().Value;
        var health = app.Services.GetRequiredService<IOptions<CmsHealthCheckOptions>>().Value;

        app.Use(async (context, next) =>
        {
            // Two responses may be framed by the same origin: the draft preview (the page zone editor's
            // Preview tab) and a reference-picker modal form. Everything else denies framing.
            var isPreview = context.Request.Path.StartsWithSegments(PreviewConstants.PathPrefix);
            var isModal = context.Request.Query["modal"] == "1"
                          && context.Request.Path.StartsWithSegments("/wadmin");
            var frameable = isPreview || isModal;
            var cspOptions = hostCspOptions;
            // A probe must be answered while the database, which holds the site's settings, is down.
            if (!health.IsHealthPath(context.Request.Path.Value) && context.RequestServices.GetService<ISiteSettings>() is { } siteSettings)
            {
                try
                {
                    cspOptions = siteSettings.Bind<CspOptions>(CspOptions.SectionName);
                }
                catch (SiteSettingsUnavailableException ex)
                {
                    Log.ForContext(typeof(CmsMiddlewarePipeline)).Error(ex, "The settings of the requested site can't be read; answering 503.");
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    return;
                }
            }
            var cspHeaderName = CspPolicyBuilder.HeaderName(cspOptions);
            var csp = isPreview ? CspPolicyBuilder.BuildForPreview(cspOptions)
                : isModal ? CspPolicyBuilder.BuildForModal(cspOptions)
                : CspPolicyBuilder.Build(cspOptions);

            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = frameable ? "SAMEORIGIN" : "DENY";
            context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            context.Response.Headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";
            if (csp.Length > 0)
                context.Response.Headers[cspHeaderName] = csp;

            await next();
        });

        // Fallback for files only known at runtime (not in the build-time static asset manifest). Fingerprinted
        // URLs are not on disk, so they pass through to MapStaticAssets' endpoints.
        app.UseStaticFiles();

        // Authentication runs BEFORE UseRouting so that HttpContext.User is populated when the
        // DynamicRouteValueTransformer (CMSRouteTransformer) runs. The admin preview-aware read
        // context resolves drafts for requests marked as draft reads (the /_preview route resolution
        // marks them), and the transformer calls into it during endpoint matching — which happens
        // inside UseRouting. A host with no accounts adds no step here: every request is anonymous.
        ApplySteps(app, CmsPipelinePosition.Authentication);
        ApplySteps(app, CmsPipelinePosition.BeforeRouting);

        // After authentication (the policy inspects User) and before routing (a hit skips the route
        // transformer, rate limiting, and authorization — safe because only anonymous 200s are ever
        // stored; a draft/snapshot mark set later by the transformer is re-checked at store time).
        if (app.Services.GetRequiredService<IOptions<CacheOptions>>().Value.Enabled)
            app.UseOutputCache();

        // After the output cache (a hit is an anonymous page, already checked) and before routing, where the CMS route
        // transformer reads the page: the public site's reads are narrowed to what the visitor may view.
        app.UseMiddleware<PublicContentReadMiddleware>();

        app.UseRouting();
        app.UseMiddleware<ThemePreviewMiddleware>();

        // After routing, so the CMS route transformer has recorded the request culture it found in a URL prefix
        // (or a preview's ?culture=); the provider reads it to make the view language match the content language.
        app.UseRequestLocalization();

        ApplySteps(app, CmsPipelinePosition.AfterRouting);

        app.UseAuthorization();
    }

    private static void MapCmsEndpoints(this WebApplication app)
    {
        app.MapCmsHealthChecks();

        // Build-time static assets (the CMS packages' _content/** and the host's wwwroot) from the
        // {App}.staticwebassets.endpoints.json manifest: fingerprinted URLs (admin.{hash}.css) served with
        // immutable caching, ETags and precompressed variants. Literal routes, so they outrank the CMS catch-all.
        // WithStaticAssets gives the views the asset collection, so asp-append-version resolves to the
        // fingerprinted names. A host without a manifest (MapStaticAssets throws on a missing one) keeps
        // UseStaticFiles alone, and asp-append-version falls back to a runtime ?v= hash.
        var hasStaticAssetManifest = HasStaticAssetManifest(app);
        if (hasStaticAssetManifest)
            app.MapStaticAssets();

        var razorPages = app.MapRazorPages();
        var controllers = app.MapControllers();
        if (hasStaticAssetManifest)
        {
            razorPages.WithStaticAssets();
            controllers.WithStaticAssets();
        }

        // Page controllers (no attribute routes) are reached only through the CMS route table. There is no
        // conventional {controller}/{action} route: it would expose every page controller directly, outside the
        // transformer's published/visibility/preview checks.
        app.MapDynamicControllerRoute<CMSRouteTransformer>("{**slug}");

        ApplySteps(app, CmsPipelinePosition.Endpoints);
    }

    /// <summary>The manifest <c>MapStaticAssets()</c> loads by default: <c>{ApplicationName}.staticwebassets.endpoints.json</c> beside the app.</summary>
    private static bool HasStaticAssetManifest(WebApplication app)
    {
        var manifest = Path.Combine(AppContext.BaseDirectory, $"{app.Environment.ApplicationName}.staticwebassets.endpoints.json");
        if (File.Exists(manifest))
            return true;
        Log.ForContext(typeof(CmsMiddlewarePipeline))
            .Information("No static asset manifest at {Manifest}; serving static files without build-time fingerprints", manifest);
        return false;
    }
}
