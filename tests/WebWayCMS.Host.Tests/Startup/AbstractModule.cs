namespace WebWayCMS.Host.Tests.Startup;

/// <summary>Not instantiable, so discovery refuses it.</summary>
public abstract class AbstractModule : IWebWayCmsModule
{
    public abstract void Configure(IWebWayCmsBuilder cms);
}
