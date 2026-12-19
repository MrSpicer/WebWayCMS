using System.Diagnostics.CodeAnalysis;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.PageNavigation.PageNavigationModule))]

namespace WebWayCMS.PageNavigation;

/// <summary>The Page Navigation widget.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class PageNavigationModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        cms.AddApplicationAssembly(typeof(PageNavigationModule).Assembly);
    }
}
