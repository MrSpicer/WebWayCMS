using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using WebWayCMS.Admin.Slots;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Mcp;
using WebWayCMS.Models.PageHistory;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.PageHistory.PageHistoryModule))]

namespace WebWayCMS.PageHistory;

/// <summary>Page history: records every change of a page with its zones, and lets an admin compare, preview and revert to an entry.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class PageHistoryModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(PageHistoryModule).Assembly);
        cms.AddMigrationsContext<PageHistoryMigrationsDbContext>(PageHistoryMigrationsDbContext.HistoryTable);
        // Hears every page-set change, guards the versions it captured, serves the history preview.
        services.AddScoped<PageHistoryRecorder>();
        services.AddScoped<IPageHistoryRecorder>(sp => sp.GetRequiredService<PageHistoryRecorder>());
        services.AddScoped<IPageSetChangeHandler>(sp => sp.GetRequiredService<PageHistoryRecorder>());
        services.AddScoped<IPageHistoryService, PageHistoryService>();
        services.AddScoped<IPageSetSnapshotSource>(sp => sp.GetRequiredService<IPageHistoryService>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentVersionDeletionHook, PageHistoryVersionHook>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<WebWayCMS.Data.Services.Redaction.IContentRedactionHook, PageHistoryRedactionHook>());

        if (cms.HostKind != CmsHostKinds.Admin)
            return;

        services.AddScoped<IPageHistoryModel, PageHistoryModel>();
        services.AddAdminSlot<PageHistorySlotViewComponent>(AdminSlot.PageEditorActions);
        services.AddMcpToolset<PageHistoryToolset>();
    }
}
