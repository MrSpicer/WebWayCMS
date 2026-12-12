using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>A <see cref="ContentLifecycle"/> over a context, with the given guards and handlers registered.</summary>
internal sealed class LifecycleHarness
{
    public LifecycleHarness(CmsDbContext context, IEnumerable<IContentLifecycleGuard>? guards = null, params IContentLifecycleHandler[] handlers)
    {
        var services = new ServiceCollection();
        foreach (var guard in guards ?? [])
            services.AddSingleton(guard);
        foreach (var handler in handlers)
            services.AddSingleton(handler);
        services.AddSingleton(Recorder);
        services.AddSingleton<IContentLifecycleHandler>(sp => sp.GetRequiredService<RecordingLifecycleHandler>());
        var provider = services.BuildServiceProvider();

        Context = context;
        Lifecycle = new ContentLifecycle(context, new DefaultContentActorContext(), provider, provider.GetRequiredService<IServiceScopeFactory>());
    }

    public CmsDbContext Context { get; }

    public ContentLifecycle Lifecycle { get; }

    public RecordingLifecycleHandler Recorder { get; } = new();

    public List<ContentLifecycleEvent> Events => Recorder.Events;

    public static ContentChange Change(string type = "pages", ContentChangeKind kind = ContentChangeKind.Edited, Guid? nodeId = null)
        => new(nodeId ?? Guid.NewGuid(), type, Guid.NewGuid(), Guid.Empty, kind);
}
