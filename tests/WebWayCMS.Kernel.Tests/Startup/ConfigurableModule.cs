namespace WebWayCMS.Host.Tests.Startup;

/// <summary>A module whose host kinds and dependencies a test sets; each closed type is its own module type.</summary>
public sealed class ConfigurableModule<TMarker> : IWebWayCmsModule
{
    public CmsHostKinds HostKinds { get; init; } = CmsHostKinds.All;

    public IReadOnlyCollection<Type> DependsOn { get; init; } = [];

    public bool NeedsCatalog { get; init; }

    public int Configured { get; private set; }

    public void Configure(IWebWayCmsBuilder cms) => Configured++;
}
