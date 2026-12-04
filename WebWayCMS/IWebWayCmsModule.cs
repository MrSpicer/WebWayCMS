namespace WebWayCMS;

/// <summary>
/// A self-registering extension package: an assembly that declares one with
/// <see cref="WebWayCmsModuleAttribute"/> is discovered at startup (<c>AddWebWayCms*</c>) and configured before
/// the host's own builder callback, so referencing the package is all a host does. A host whose entry assembly
/// is not the app (e.g. a test host) adds one explicitly with <see cref="IWebWayCmsBuilder.AddModule{TModule}"/>.
/// </summary>
public interface IWebWayCmsModule
{
    /// <summary>Registers the module's assemblies, content types, mapping profiles and services.</summary>
    void Configure(IWebWayCmsBuilder cms);
}
