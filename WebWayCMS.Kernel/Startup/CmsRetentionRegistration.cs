using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Retention;
using WebWayCMS.Retention;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Startup;

/// <summary>
/// Data retention: the <c>DataRetention</c> section (checked at startup), the kernel's rules, and the run: on an admin host,
/// or where <see cref="DataRetentionOptions.Enabled"/> says so, that prepares its databases.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsRetentionRegistration
{
    public static void ConfigureRetention(IServiceCollection services, IConfiguration configuration, bool isAdmin, bool preparesDatabases)
    {
        services.AddSingleton<IConfigureOptions<DataRetentionOptions>, DataRetentionOptionsSetup>();
        services.AddSingleton<IValidateOptions<DataRetentionOptions>, DataRetentionOptionsValidator>();
        services.AddOptions<DataRetentionOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDataRetentionRule, RecycleBinRetentionRule>());
        services.TryAddSingleton<IDataRetentionRunner, DataRetentionRunner>();
        // An unreadable value stops the startup in the options' check.
        var enabled = bool.TryParse(configuration[$"{DataRetentionOptions.SectionName}:{DataRetentionOptions.EnabledKey}"], out var set) ? set : isAdmin;
        if (enabled && preparesDatabases)
            services.AddHostedService<DataRetentionService>();
    }
}
