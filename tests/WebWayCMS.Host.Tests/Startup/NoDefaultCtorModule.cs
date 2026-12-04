namespace WebWayCMS.Host.Tests.Startup;

/// <summary>A module without a parameterless constructor, which discovery refuses.</summary>
public sealed class NoDefaultCtorModule : IWebWayCmsModule
{
    public NoDefaultCtorModule(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public void Configure(IWebWayCmsBuilder cms)
    {
    }
}
