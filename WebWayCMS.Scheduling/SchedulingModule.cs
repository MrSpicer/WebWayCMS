using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Startup;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Scheduling.SchedulingModule))]

namespace WebWayCMS.Scheduling;

/// <summary>Scheduled publishing: content goes live and offline at its dates.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class SchedulingModule : IWebWayCmsModule
{
    public CmsHostKinds HostKinds => CmsHostKinds.Admin;

    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        CmsSchedulingRegistration.ConfigureScheduling(services, cms.Configuration);
    }
}
