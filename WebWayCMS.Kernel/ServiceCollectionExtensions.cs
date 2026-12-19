using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Startup;

namespace WebWayCMS;

public static class ServiceCollectionExtensions
{
    /// <summary>Adds the CMS to a host that renders the published site: the kernel and every referenced module that applies.</summary>
    public static IServiceCollection AddWebWayCmsRendering(this IServiceCollection services, IConfiguration configuration)
        => AddWebWayCmsRendering(services, configuration, null);

    /// <inheritdoc cref="AddWebWayCmsRendering(IServiceCollection, IConfiguration)"/>
    public static IServiceCollection AddWebWayCmsRendering(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IWebWayCmsBuilder>? configure)
        => CmsHostSetup.AddCms(services, configuration, configure, CmsHostKinds.Rendering);
}
