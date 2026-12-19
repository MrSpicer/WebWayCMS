using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Mcp;
using WebWayCMS.Startup;
using WebWayCMS.Media;

namespace WebWayCMS;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWebWayCmsRendering(this IServiceCollection services, IConfiguration configuration)
        => AddWebWayCmsRendering(services, configuration, null);

    public static IServiceCollection AddWebWayCmsRendering(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IWebWayCmsBuilder>? configure)
        => AddCms(services, configuration, configure, CmsHostKinds.Rendering);

    private static IServiceCollection AddCms(
        IServiceCollection services, IConfiguration configuration, Action<IWebWayCmsBuilder>? configure, CmsHostKinds hostKind)
    {
        var builder = new WebWayCmsBuilder(services, configuration, hostKind);

        CmsDatabaseRegistration.ConfigureDatabaseServices(services, configuration);
        // Referenced self-registering modules (e.g. WebWayCMS.Widgets) first, so the host's callback runs last
        // and its registrations win; both before the catalogs, which every seeder and MVC part list read.
        CmsModuleDiscovery.Apply(builder);
        configure?.Invoke(builder);
        builder.RegisterCatalogs();

        CmsHttpInfrastructureRegistration.ConfigureForwardedHeaders(services, configuration);
        CmsHttpInfrastructureRegistration.ConfigurePublicUrl(services, configuration);
        CmsRenderingRegistration.AddRenderingCoreTypes(services, builder.Profiles, builder.Assemblies);
        CmsSiteRegistration.ConfigureSites(services, configuration);
        CmsCachingRegistration.ConfigureCaching(services, configuration);
        CmsIdentityRegistration.ConfigureAuthorization(services, configuration);
        CmsDataProtectionRegistration.ConfigureDataProtection(services, configuration);
        CmsHealthCheckRegistration.ConfigureHealthChecks(services, configuration);
        CmsLoggingRegistration.ConfigureDatabaseLogging(services, configuration);
        CmsHttpInfrastructureRegistration.ConfigureRateLimiting(services, configuration);
        CmsLocalizationRegistration.ConfigureLocalization(services);
        services.Configure<CspOptions>(configuration.GetSection(CspOptions.SectionName));
        services.Configure<MediaOptions>(configuration.GetSection(MediaOptions.SectionName));
        services.AddSingleton(new CmsDeploymentOptions { IsAdminMode = false });
        return services;
    }

    public static IServiceCollection AddWebWayCmsAdmin(this IServiceCollection services, IConfiguration configuration)
        => AddWebWayCmsAdmin(services, configuration, null);

    public static IServiceCollection AddWebWayCmsAdmin(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IWebWayCmsBuilder>? configure)
    {
        AddCms(services, configuration, configure, CmsHostKinds.Admin);
        CmsAdminRegistration.MapAdminTypes(services, configuration);
        CmsSchedulingRegistration.ConfigureScheduling(services, configuration);
        services.AddWebWayCmsMcp(configuration);
        services.AddCmsBootStep(CmsBootPosition.BeforeRegistrations, "MCP seed tokens", McpTokenSeeder.SeedAsync);
        services.AddCmsPipelineStep(CmsPipelinePosition.Endpoints, app => app.MapWebWayCmsMcp());
        // Last registration wins: the admin surface enables the draft preview (/_preview).
        services.AddSingleton(new CmsDeploymentOptions { IsAdminMode = true });
        return services;
    }

    /// <summary>
    /// Back-compatibility/test shim. Registers the rendering core types, Identity, forwarded headers,
    /// rate limiting, and the admin type map against an empty <see cref="IConfiguration"/> — it skips
    /// database and CSP registration and can never enable external-login providers, SMTP email, or
    /// <c>IdentityPasskeyOptions</c> (those are configuration-driven). Hosts should call
    /// <see cref="AddWebWayCms(IServiceCollection, IConfiguration)"/> (or the rendering/admin variants)
    /// instead.
    /// </summary>
    public static IServiceCollection AddWebWayCms(this IServiceCollection services)
    {
        var emptyConfig = new ConfigurationBuilder().Build();
        CmsHttpInfrastructureRegistration.ConfigureForwardedHeaders(services);
        CmsHttpInfrastructureRegistration.ConfigurePublicUrl(services, emptyConfig);
        CmsRenderingRegistration.AddRenderingCoreTypes(services);
        // Sites: the page layout handler (and the zone editor) read the current site's default page layout.
        CmsSiteRegistration.ConfigureSites(services, emptyConfig);
        CmsCachingRegistration.ConfigureCaching(services, emptyConfig);
        CmsIdentityRegistration.ConfigureAuthorization(services, emptyConfig);
        CmsHttpInfrastructureRegistration.ConfigureRateLimiting(services, new ConfigurationBuilder().Build());
        CmsLocalizationRegistration.ConfigureLocalization(services);
        CmsAdminRegistration.MapAdminTypes(services, new ConfigurationBuilder().Build());
        services.AddSingleton(new CmsDeploymentOptions { IsAdminMode = true });
        return services;
    }

    public static IServiceCollection AddWebWayCms(this IServiceCollection services, IConfiguration configuration)
        => AddWebWayCms(services, configuration, null);

    public static IServiceCollection AddWebWayCms(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IWebWayCmsBuilder>? configure)
    {
        return AddWebWayCmsAdmin(services, configuration, configure);
    }
}
