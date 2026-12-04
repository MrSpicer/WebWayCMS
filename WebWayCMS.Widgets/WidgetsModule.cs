using Microsoft.Extensions.DependencyInjection;

using WebWayCMS;
using WebWayCMS.Interfaces;
using WebWayCMS.Widgets;
using WebWayCMS.Widgets.ViewComponents;

[assembly: WebWayCmsModule(typeof(WidgetsModule))]

namespace WebWayCMS.Widgets;

/// <summary>
/// Registers the built-in content widgets. Discovered at startup through the assembly's
/// <see cref="WebWayCmsModuleAttribute"/>, so a host that references this package gets them with no code.
/// </summary>
public sealed class WidgetsModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);

        // The widget seeder scan, the MVC parts (view components + compiled views) and the EF scan (nothing here).
        cms.AddApplicationAssembly(typeof(WidgetsModule).Assembly);

        // The Article widget owns its {slug} route (registered when its page publishes).
        cms.Services.AddScoped<ArticleViewComponent>();
        cms.Services.AddScoped<IRoutableViewComponent>(sp => sp.GetRequiredService<ArticleViewComponent>());
    }
}
