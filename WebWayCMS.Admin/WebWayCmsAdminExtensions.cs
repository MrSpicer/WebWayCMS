using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Startup;

namespace WebWayCMS;

/// <summary>The entry points of an admin host: the site, the admin and every referenced module.</summary>
public static class WebWayCmsAdminExtensions
{
    /// <summary>Adds the CMS with its admin.</summary>
    public static IServiceCollection AddWebWayCms(this IServiceCollection services, IConfiguration configuration)
        => AddWebWayCmsAdmin(services, configuration, null);

    /// <inheritdoc cref="AddWebWayCms(IServiceCollection, IConfiguration)"/>
    public static IServiceCollection AddWebWayCms(
        this IServiceCollection services, IConfiguration configuration, Action<IWebWayCmsBuilder>? configure)
        => AddWebWayCmsAdmin(services, configuration, configure);

    /// <summary>
    /// Adds the CMS without a configuration, for a test or a tool that registers the database contexts itself: none is
    /// added here, nor data protection or health checks. Everything that is off without configuration stays off.
    /// </summary>
    public static IServiceCollection AddWebWayCms(this IServiceCollection services)
        => CmsHostSetup.AddCms(services, new ConfigurationBuilder().Build(), null, CmsHostKinds.Admin, withDatabase: false);

    /// <inheritdoc cref="AddWebWayCms(IServiceCollection, IConfiguration)"/>
    public static IServiceCollection AddWebWayCmsAdmin(this IServiceCollection services, IConfiguration configuration)
        => AddWebWayCmsAdmin(services, configuration, null);

    /// <inheritdoc cref="AddWebWayCms(IServiceCollection, IConfiguration)"/>
    public static IServiceCollection AddWebWayCmsAdmin(
        this IServiceCollection services, IConfiguration configuration, Action<IWebWayCmsBuilder>? configure)
        => CmsHostSetup.AddCms(services, configuration, configure, CmsHostKinds.Admin);

    /// <summary>
    /// Prepares the database (migrations, the default site, roles and the first admin, the code-declared registrations
    /// and the content seed of every installed module) and configures the request pipeline.
    /// </summary>
    public static WebApplication UseWebWayCms(this WebApplication app, bool throwOnError = true)
        => UseWebWayCmsAdmin(app, throwOnError);

    /// <inheritdoc cref="UseWebWayCms"/>
    public static WebApplication UseWebWayCmsAdmin(this WebApplication app, bool throwOnError = true)
        => CmsHostSetup.UseCms(app, throwOnError);
}
