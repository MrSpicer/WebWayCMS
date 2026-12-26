using System.Diagnostics.CodeAnalysis;

using System.Reflection;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Caching;
using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.Startup;

/// <summary>The one way a host is put together, whatever its kind: the public entry points only name the kind.</summary>
[ExcludeFromCodeCoverage]
internal static class CmsHostSetup
{
    /// <param name="withDatabase">False when the caller registers the database contexts itself.</param>
    /// <param name="moduleAssemblies">Where to look for modules; null for everything the running app references.</param>
    internal static IServiceCollection AddCms(
        IServiceCollection services,
        IConfiguration configuration,
        Action<IWebWayCmsBuilder>? configure,
        CmsHostKinds hostKind,
        bool withDatabase = true,
        IEnumerable<Assembly>? moduleAssemblies = null)
    {
        var tenancy = configuration.GetSection(WebWayCMS.TenancyOptions.SectionName).Get<WebWayCMS.TenancyOptions>();
        if (tenancy is { IsIsolated: true } && hostKind == CmsHostKinds.Admin)
            throw new InvalidOperationException("Tenancy:Mode=Isolated is only valid on a rendering-only host.");
        if (tenancy?.Validate() is { } invalid)
            throw new InvalidOperationException(invalid);
        var builder = new WebWayCmsBuilder(services, configuration, hostKind, withDatabase);

        if (withDatabase)
            CmsDatabaseRegistration.ConfigureDatabaseServices(services, configuration);
        // Referenced self-registering modules first, so the host's callback runs last and its registrations win; both
        // before the catalogs, which every seeder and MVC part list read, and before the kernel's TryAdd defaults.
        if (moduleAssemblies == null)
            CmsModuleDiscovery.Apply(builder);
        else
            CmsModuleDiscovery.Apply(builder, moduleAssemblies);
        configure?.Invoke(builder);
        builder.RegisterCatalogs();

        CmsHttpInfrastructureRegistration.ConfigureForwardedHeaders(services, configuration);
        CmsHttpInfrastructureRegistration.ConfigurePublicUrl(services, configuration);
        CmsRenderingRegistration.AddRenderingCoreTypes(
            services, builder.Profiles, builder.Assemblies, builder.SkippedAssemblies, hostKind == CmsHostKinds.Admin,
            builder.Themes, builder.ThemeAssemblies);
        CmsSiteRegistration.ConfigureSites(services, configuration);
        CmsCachingRegistration.ConfigureCaching(services, configuration);
        if (withDatabase)
        {
            CmsDataProtectionRegistration.ConfigureDataProtection(services, configuration);
            CmsHealthCheckRegistration.ConfigureHealthChecks(services, configuration);
            // Old data goes on the admin host that prepares the databases, or a standalone host told to; never on an isolated one.
            CmsRetentionRegistration.ConfigureRetention(services, configuration, hostKind == CmsHostKinds.Admin,
                (tenancy ?? new WebWayCMS.TenancyOptions()).PreparesDatabases);
        }

        CmsLocalizationRegistration.ConfigureLocalization(services);
        services.Configure<CspOptions>(configuration.GetSection(CspOptions.SectionName));
        services.Configure<ThemesOptions>(configuration.GetSection(ThemesOptions.SectionName));
        services.AddSiteSettings();
        services.AddSiteOptions<CspOptions>(CspOptions.SectionName);
        services.AddSiteOptions<WebWayCMS.Hosting.PublicUrlOptions>(WebWayCMS.Hosting.PublicUrlOptions.SectionName);
        // The admin surface enables the draft preview (/_preview).
        services.AddSingleton(new CmsDeploymentOptions { IsAdminMode = hostKind == CmsHostKinds.Admin });
        return services;
    }

    internal static WebApplication UseCms(WebApplication app, bool throwOnError)
    {
        // Singletons are lazy: resolving the invalidation subscriber at startup is what runs its
        // constructor and subscribes it to the generation's Changed event (nothing else resolves it).
        app.Services.GetRequiredService<CmsCacheInvalidation>();
        if (app.Services.GetRequiredService<IOptions<TenancyOptions>>().Value.PreparesDatabases)
            PrepareDatabases(app, throwOnError);
        else
            Log.ForContext(typeof(CmsHostSetup)).Information(
                "This host prepares no database (Tenancy); it is not ready until another host has prepared them.");
        PublicUrlCheck.Run(app.Services);
        return app.ConfigureCmsPipeline();
    }

    private static void PrepareDatabases(WebApplication app, bool throwOnError)
    {
        // One host at a time, for the whole sequence: hosts that start together must not migrate or seed twice.
        app.RunProvisioning(throwOnError, () =>
        {
            app.ApplyCmsPendingMigrations(throwOnError);
            app.ProtectStoredKeys(throwOnError);
            if (!CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_MIGRATIONS"))
                app.Services.GetRequiredService<Data.Services.Tenancy.ITenantProvisioner>()
                    .ProvisionActiveAsync(app.Lifetime.ApplicationStopping).GetAwaiter().GetResult();
            app.EnsureSites(throwOnError);
            app.RepairTenantScopedContent(throwOnError);
            app.RunBootSteps(CmsBootPosition.BeforeRegistrations, throwOnError);
            SeedSites(app, throwOnError);
        });
    }

    /// <summary>What the boot does for each site, for sites added while the host runs (<see cref="SitePreparer"/>).</summary>
    internal static void PrepareSites(IHost host, bool throwOnError)
    {
        host.RunBootSteps(CmsBootPosition.BeforeRegistrations, throwOnError);
        SeedSites(host, throwOnError);
    }

    private static void SeedSites(IHost host, bool throwOnError)
    {
        host.EnsureContentTypeRegistrationsSeeded(throwOnError);
        host.EnsureWidgetRegistrationsSeeded(throwOnError);
        host.EnsureFormComponentRegistrationsSeeded(throwOnError);
        host.EnsurePageControllerRegistrationsSeeded(throwOnError);
        host.EnsureCodeBasedRoutesSeeded(throwOnError);
        host.RunBootSteps(CmsBootPosition.BeforeContent, throwOnError);
        host.EnsureJsonContentSeeded(throwOnError);
        host.RunBootSteps(CmsBootPosition.AfterContent, throwOnError);
    }
}
