using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Retention;
using WebWayCMS.Retention;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Startup;

/// <summary>
/// Data retention: the <c>DataRetention</c> section (checked at startup), the kernel's rules, and the run, on an admin host
/// that prepares its databases only.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsRetentionRegistration
{
    public static void ConfigureRetention(IServiceCollection services, bool runs)
    {
        services.AddSingleton<IConfigureOptions<DataRetentionOptions>, DataRetentionOptionsSetup>();
        services.AddSingleton<IValidateOptions<DataRetentionOptions>, DataRetentionOptionsValidator>();
        services.AddOptions<DataRetentionOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDataRetentionRule, RecycleBinRetentionRule>());
        services.TryAddSingleton<IDataRetentionRunner, DataRetentionRunner>();
        if (runs)
            services.AddHostedService<DataRetentionService>();
    }
}
