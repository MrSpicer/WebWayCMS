using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Serilog;
using Serilog.Extensions.Hosting;

using WebWayCMS.Caching;
using WebWayCMS.Mcp;
using WebWayCMS.Routing;

namespace WebWayCMS.Startup;

internal static class CmsMiddlewarePipeline
{
    internal static WebApplication ConfigureRenderingPipeline(this WebApplication app)
    {
        ConfigureSharedMiddleware(app);
        app.MapCmsEndpoints();
        return app;
    }

    internal static WebApplication ConfigureAdminPipeline(this WebApplication app)
    {
        ConfigureSharedMiddleware(app);
        app.MapWebWayCmsMcp();
        app.MapCmsEndpoints();
        return app;
    }

    private static void ConfigureSharedMiddleware(WebApplication app)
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

        var cspOptions = app.Services.GetRequiredService<IOptions<CspOptions>>().Value;
        var cspHeaderName = CspPolicyBuilder.HeaderName(cspOptions);
        var cspHeaderValue = CspPolicyBuilder.Build(cspOptions);
        var previewCspHeaderValue = CspPolicyBuilder.BuildForPreview(cspOptions);
        var modalCspHeaderValue = CspPolicyBuilder.BuildForModal(cspOptions);

        app.Use(async (context, next) =>
        {
            // Two responses may be framed by the same origin: the draft preview (the page zone editor's
            // Preview tab) and a reference-picker modal form. Everything else denies framing.
            var isPreview = context.Request.Path.StartsWithSegments(PreviewConstants.PathPrefix);
            var isModal = context.Request.Query["modal"] == "1"
                          && context.Request.Path.StartsWithSegments("/wadmin");
            var frameable = isPreview || isModal;
            var csp = isPreview ? previewCspHeaderValue : isModal ? modalCspHeaderValue : cspHeaderValue;

            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = frameable ? "SAMEORIGIN" : "DENY";
            context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            context.Response.Headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";
            if (csp.Length > 0)
                context.Response.Headers[cspHeaderName] = csp;

            await next();
        });

        app.UseStaticFiles();

        // Authentication runs BEFORE UseRouting so that HttpContext.User is populated when the
        // DynamicRouteValueTransformer (CMSRouteTransformer) runs. The admin preview-aware read
        // context resolves drafts for requests marked as draft reads (the /_preview route resolution
        // marks them), and the transformer calls into it during endpoint matching — which happens
        // inside UseRouting.
        app.UseAuthentication();

        // After authentication (the policy inspects User) and before routing (a hit skips the route
        // transformer, rate limiting, and authorization — safe because only anonymous 200s are ever
        // stored; a draft/snapshot mark set later by the transformer is re-checked at store time).
        if (app.Services.GetRequiredService<IOptions<CacheOptions>>().Value.Enabled)
            app.UseOutputCache();

        app.UseRouting();

        app.UseRateLimiter();

        app.UseAuthorization();
    }

    private static void MapCmsEndpoints(this WebApplication app)
    {
        app.MapCmsHealthChecks();

        app.MapRazorPages();

        app.MapControllers();

        // Page controllers (no attribute routes) are reached only through the CMS route table. There is no
        // conventional {controller}/{action} route: it would expose every page controller directly, outside the
        // transformer's published/visibility/preview checks.
        app.MapDynamicControllerRoute<CMSRouteTransformer>("{**slug}");

        app.MapPasskeyEndpoints();
    }
}
