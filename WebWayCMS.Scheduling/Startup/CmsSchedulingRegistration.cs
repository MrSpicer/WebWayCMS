using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Microsoft.Extensions.DependencyInjection.Extensions;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Scheduling;

namespace WebWayCMS.Startup;

/// <summary>
/// Registers scheduled publishing (admin mode only: the runner publishes through the admin handlers). The schedule
/// reads and the status-badge lookup are always registered; the background service honors
/// <c>Scheduling:Enabled</c>.
/// </summary>
internal static class CmsSchedulingRegistration
{
    internal static void ConfigureScheduling(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ScheduledPublishingOptions.SectionName);
        var enabled = section.Get<ScheduledPublishingOptions>()?.Enabled ?? true;

        services.Configure<ScheduledPublishingOptions>(section);
        services.AddSingleton<IValidateOptions<ScheduledPublishingOptions>, ScheduledPublishingOptionsValidator>();
        services.AddOptions<ScheduledPublishingOptions>().ValidateOnStart();

        // A version waiting on its start date is not published early, and one whose end passed is not published.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentPublishRule, ScheduledPublishRule>());
        services.AddScoped<IContentScheduleStore, ContentScheduleStore>();
        services.AddScoped<IContentScheduleLookup, ContentScheduleLookup>();
        services.AddSingleton<IScheduledPublishingRunner, ScheduledPublishingRunner>();

        if (enabled)
            services.AddHostedService<ScheduledPublishingService>();
    }
}
