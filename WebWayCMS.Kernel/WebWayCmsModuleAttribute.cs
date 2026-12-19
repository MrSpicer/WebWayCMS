namespace WebWayCMS;

/// <summary>
/// Declares the assembly's <see cref="IWebWayCmsModule"/>, so the CMS finds and configures it at startup:
/// <c>[assembly: WebWayCmsModule(typeof(MyModule))]</c>. The type must implement <see cref="IWebWayCmsModule"/>
/// and have a public parameterless constructor.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class WebWayCmsModuleAttribute : Attribute
{
    public WebWayCmsModuleAttribute(Type moduleType)
    {
        ModuleType = moduleType ?? throw new ArgumentNullException(nameof(moduleType));
    }

    /// <summary>The module type the CMS instantiates and configures.</summary>
    public Type ModuleType { get; }
}
