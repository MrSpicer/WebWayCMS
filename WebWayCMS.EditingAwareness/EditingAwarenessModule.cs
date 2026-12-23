using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
    public CmsHostKinds HostKinds => CmsHostKinds.All;

    public IReadOnlyCollection<Type> DependsOn => [];

    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(EditingAwarenessModule).Assembly);
        cms.AddMigrationsContext<EditingAwarenessMigrationsDbContext>(EditingAwarenessMigrationsDbContext.HistoryTable);
        // The editor stores and the personal data contributor exist on every host that can serve account pages.
        services.TryAddScoped<WebWayCMS.Data.Services.Editing.IEditorPresenceStore, WebWayCMS.Data.Services.Editing.EfEditorPresenceStore>();
        services.TryAddScoped<WebWayCMS.Data.Services.Editing.IContentActivityStore, WebWayCMS.Data.Services.Editing.EfContentActivityStore>();
        cms.AddPersonalDataContributor<PersonalData.EditingAwarenessPersonalDataContributor>();
        if (cms.HostKind != CmsHostKinds.Admin)
            return;

        CmsEditingRegistration.AddEditingAwareness(services, cms.Configuration);
        services.AddScoped<IAdminScreenObserver, EditingScreenObserver>();
        services.AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.Head);
        services.AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.ScreenNotice);
        services.AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.Scripts);
        services.AddSingleton(new CmsScriptTexts(EditingScriptTexts.Keys));
        services.AddMcpToolset<EditingToolset>();
    }
}
