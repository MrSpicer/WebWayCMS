namespace WebWayCMS.Host.Tests.Startup;

/// <summary>A second, do-nothing module type (discovery orders and de-duplicates by type).</summary>
public sealed class OtherModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
    }
}
