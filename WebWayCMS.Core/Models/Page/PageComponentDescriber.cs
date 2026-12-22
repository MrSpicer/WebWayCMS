using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Pages;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Models.Page;

/// <summary>A page's component is its page type (controller); its settings are the page configuration, relation settings included.</summary>
public sealed class PageComponentDescriber : IContentComponentDescriber
{
    /// <summary>The page content type.</summary>
    public const string PageContentType = "pages";

    private readonly CmsDbContext _context;
    private readonly IPageControllerRegistry _pageTypes;

    public PageComponentDescriber(CmsDbContext context, IPageControllerRegistry pageTypes)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _pageTypes = pageTypes ?? throw new ArgumentNullException(nameof(pageTypes));
    }

    public string ContentType => PageContentType;

    public PermissionTargetKind Kind => PermissionTargetKind.PageType;

    // The context, not the content store: the lifecycle guard asks this inside the write gate, and the store depends on the
    // lifecycle (a cycle).
    public async Task<string?> CurrentKeyAsync(Guid nodeId, CancellationToken ct = default)
        => await _context.Set<PageDTO>().AsNoTracking()
            .Where(p => p.Version.NodeId == nodeId && p.Version.IsCurrentDraft)
            .Select(p => p.ControllerName)
            .FirstOrDefaultAsync(ct);

    public async Task<ContentComponent?> DescribeAsync(object rowOrForm, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rowOrForm);
        return rowOrForm switch
        {
            PageDTO row => new ContentComponent(row.ControllerName, WidgetConfigurationJson.HydrateRelations(
                await SettingsTypeAsync(row.ControllerName, ct), row.ConfigurationJson, row.Version.EffectiveRelations())),
            PageUpsertViewModel form => new ContentComponent(form.ControllerName,
                string.IsNullOrWhiteSpace(form.ConfigurationJson) ? "{}" : form.ConfigurationJson),
            _ => null,
        };
    }

    public bool TrySetSettings(object form, string settingsJson)
    {
        ArgumentNullException.ThrowIfNull(settingsJson);
        if (form is not PageUpsertViewModel page)
            return false;
        page.ConfigurationJson = settingsJson;
        return true;
    }

    public async Task<Type?> SettingsTypeAsync(string componentKey, CancellationToken ct = default)
        => (await _pageTypes.GetByNameAsync(componentKey, ct))?.ConfigurationType;
}
