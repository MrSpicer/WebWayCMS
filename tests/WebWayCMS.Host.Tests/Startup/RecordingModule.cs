namespace WebWayCMS.Host.Tests.Startup;

/// <summary>A module that records the builders it configured (instances, so tests never share state).</summary>
public sealed class RecordingModule : IWebWayCmsModule
{
    public List<IWebWayCmsBuilder> Configured { get; } = new();

    public void Configure(IWebWayCmsBuilder cms) => Configured.Add(cms);
}
