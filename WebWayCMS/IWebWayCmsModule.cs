namespace WebWayCMS;

/// <summary>
/// A self-registering extension package: an assembly that declares one with
/// <see cref="WebWayCmsModuleAttribute"/> is discovered at startup (<c>AddWebWayCms*</c>) and configured before
/// the host's own builder callback, so referencing the package is all a host does. A host whose entry assembly
/// is not the app (e.g. a test host) adds one explicitly with <see cref="IWebWayCmsBuilder.AddModule{TModule}"/>.
/// </summary>
public interface IWebWayCmsModule
{
    /// <summary>The kinds of host the module applies to; on any other it is skipped. Every host by default.</summary>
    CmsHostKinds HostKinds => CmsHostKinds.All;

    /// <summary>
    /// The module types this one builds on. They are configured first, so their migrations, boot steps and pipeline
    /// steps run first. A dependency that is not installed, or a cycle, stops the startup. None by default.
    /// </summary>
    IReadOnlyCollection<Type> DependsOn => [];

    /// <summary>Registers the module's assemblies, content types, mapping profiles and services.</summary>
    void Configure(IWebWayCmsBuilder cms);
}
