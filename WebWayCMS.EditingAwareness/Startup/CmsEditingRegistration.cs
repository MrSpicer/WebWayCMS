using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Editing;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsEditingRegistration
{
    /// <summary>
    /// Registers concurrent editing awareness (admin mode only): the presence and change feed stores (with
    /// <c>TryAdd</c>, so a host's own store wins), the request's editor session, the lifecycle handler that feeds
    /// the change feed, the model behind <c>/wadmin/editing</c> and MCP <c>list_active_editors</c>, and, when
    /// <see cref="EditingAwarenessOptions.Enabled"/>, the background prune. An invalid section fails startup.
    /// </summary>
    internal static void AddEditingAwareness(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(EditingAwarenessOptions.SectionName);
        services.AddOptions<EditingAwarenessOptions>()
            .Bind(section)
            .Validate(o => o.IsValid(),
                $"'{EditingAwarenessOptions.SectionName}' is invalid: HeartbeatSeconds must be "
                + $"{EditingAwarenessOptions.MinHeartbeatSeconds}–{EditingAwarenessOptions.MaxHeartbeatSeconds}, "
                + $"PresenceExpirySeconds above HeartbeatSeconds and at most {EditingAwarenessOptions.MaxPresenceExpirySeconds}, "
                + $"ActivityRetention {EditingAwarenessOptions.MinActivityRetention}–{EditingAwarenessOptions.MaxActivityRetention}, "
                + $"PruneInterval {EditingAwarenessOptions.MinPruneInterval}–{EditingAwarenessOptions.MaxPruneInterval}.")
            .ValidateOnStart();

        services.AddHttpContextAccessor();
        services.TryAddScoped<IEditorPresenceStore, EfEditorPresenceStore>();
        services.TryAddScoped<IContentActivityStore, EfContentActivityStore>();
        services.TryAddScoped<IEditorSessionContext, HttpEditorSessionContext>();
        services.TryAddScoped<IContentRootResolver, ContentRootResolver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentLifecycleHandler, ContentActivityLifecycleHandler>());
        services.AddScoped<IEditingAwarenessModel, EditingAwarenessModel>();

        if (section.Get<EditingAwarenessOptions>()?.Enabled ?? true)
            services.AddHostedService<EditingAwarenessPruneService>();
    }
}
