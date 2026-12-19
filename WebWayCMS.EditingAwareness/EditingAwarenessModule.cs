using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Admin.Slots;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.EditingAwareness.Localization;
using WebWayCMS.Forms.Localization;
using WebWayCMS.Mcp;
using WebWayCMS.Startup;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.EditingAwareness.EditingAwarenessModule))]

namespace WebWayCMS.EditingAwareness;

/// <summary>Concurrent editing awareness: who else has the same content open, and what changed meanwhile.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class EditingAwarenessModule : IWebWayCmsModule
{
    public CmsHostKinds HostKinds => CmsHostKinds.Admin;

    public IReadOnlyCollection<Type> DependsOn => [typeof(WebWayCMS.Admin.AdminModule)];

    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(EditingAwarenessModule).Assembly);
        cms.AddMigrationsContext<EditingAwarenessMigrationsDbContext>(EditingAwarenessMigrationsDbContext.HistoryTable);
        CmsEditingRegistration.AddEditingAwareness(services, cms.Configuration);
        services.AddScoped<IAdminScreenObserver, EditingScreenObserver>();
        services.AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.Head);
        services.AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.ScreenNotice);
        services.AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.Scripts);
        services.AddSingleton(new CmsScriptTexts(EditingScriptTexts.Keys));
        services.AddMcpToolset<EditingToolset>();
    }
}
