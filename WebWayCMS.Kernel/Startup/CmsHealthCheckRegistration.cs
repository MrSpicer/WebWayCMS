using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsHealthCheckRegistration
{
    /// <summary>
    /// Registers the health checks (both modes): the readiness check opens a connection to the CMS database
    /// (<c>AddDbContextCheck</c>, tagged <see cref="CmsHealthCheckOptions.ReadyTag"/>). See
    /// <see cref="CmsHealthCheckOptions"/>. An invalid section fails startup (<c>ValidateOnStart</c>).
    /// </summary>
    internal static void ConfigureHealthChecks(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CmsHealthCheckOptions>()
            .Bind(configuration.GetSection(CmsHealthCheckOptions.SectionName))
            .Validate(o => o.IsValid(),
                $"'{CmsHealthCheckOptions.SectionName}:LivePath' and ':ReadyPath' must be two different local paths starting with '/'.")
            .ValidateOnStart();

        services.AddHealthChecks()
            .AddDbContextCheck<CmsDbContext>("database", tags: [CmsHealthCheckOptions.ReadyTag]);
    }

    /// <summary>
    /// Maps the liveness (no checks) and readiness (the <see cref="CmsHealthCheckOptions.ReadyTag"/> checks)
    /// endpoints, unless <see cref="CmsHealthCheckOptions.Enabled"/> is false. Literal endpoints, so they outrank
    /// the CMS catch-all route. Maps nothing when the health checks were never registered (the configuration-less
    /// <c>AddWebWayCms(IServiceCollection)</c> shim).
    /// </summary>
    internal static void MapCmsHealthChecks(this WebApplication app)
    {
        if (app.Services.GetService<HealthCheckService>() is null)
            return;

        var options = app.Services.GetRequiredService<IOptions<CmsHealthCheckOptions>>().Value;
        if (!options.Enabled)
            return;

        app.MapHealthChecks(options.LivePath, new HealthCheckOptions { Predicate = _ => false })
            .AllowAnonymous();
        app.MapHealthChecks(options.ReadyPath, new HealthCheckOptions
            {
                Predicate = check => check.Tags.Contains(CmsHealthCheckOptions.ReadyTag)
            })
            .AllowAnonymous();
    }
}
