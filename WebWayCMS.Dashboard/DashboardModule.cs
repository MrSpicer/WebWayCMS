using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Models.Dashboard;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Dashboard.DashboardModule))]

namespace WebWayCMS.Dashboard;

/// <summary>The widgets of the admin's Dashboard page.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class DashboardModule : IWebWayCmsModule
{
    public CmsHostKinds HostKinds => CmsHostKinds.Admin;

    public IReadOnlyCollection<Type> DependsOn => [typeof(WebWayCMS.Admin.AdminModule)];

    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(DashboardModule).Assembly);
        // Per-type counts and recent changes over every registered content type.
        services.AddScoped<IContentOverviewService, ContentOverviewService>();
        services.AddScoped<IDashboardModel, DashboardModel>();
    }
}
