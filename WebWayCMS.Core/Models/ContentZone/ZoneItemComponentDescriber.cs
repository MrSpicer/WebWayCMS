using Microsoft.EntityFrameworkCore;

using WebWayCMS.ContentZones;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Models.ContentZone;

/// <summary>A zone item's component is its widget; its settings are the widget configuration, relation settings included.</summary>
public sealed class ZoneItemComponentDescriber : IContentComponentDescriber
{
    /// <summary>The zone item content type.</summary>
    public const string ItemContentType = "contentzoneitems";

    private readonly CmsDbContext _context;
    private readonly IWidgetRegistry _widgets;

    public ZoneItemComponentDescriber(CmsDbContext context, IWidgetRegistry widgets)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _widgets = widgets ?? throw new ArgumentNullException(nameof(widgets));
    }

    public string ContentType => ItemContentType;

    public PermissionTargetKind Kind => PermissionTargetKind.Widget;

    // The context, not the content store: the lifecycle guard asks this inside the write gate, and the store depends on the
    // lifecycle (a cycle).
    public async Task<string?> CurrentKeyAsync(Guid nodeId, CancellationToken ct = default)
        => await _context.Set<ContentZoneItemDTO>().AsNoTracking()
            .Where(i => i.Version.NodeId == nodeId && i.Version.IsCurrentDraft)
            .Select(i => i.ComponentName)
            .FirstOrDefaultAsync(ct);

    public async Task<ContentComponent?> DescribeAsync(object rowOrForm, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rowOrForm);
        return rowOrForm switch
        {
            ContentZoneItemDTO row => new ContentComponent(row.ComponentName, WidgetConfigurationJson.HydrateRelations(
                await SettingsTypeAsync(row.ComponentName, ct), row.ComponentPropertiesJson, row.Version.EffectiveRelations())),
            ContentZoneItemUpsertViewModel form => new ContentComponent(form.ComponentName,
                string.IsNullOrWhiteSpace(form.ComponentPropertiesJson) ? "{}" : form.ComponentPropertiesJson),
            _ => null,
        };
    }

    public bool TrySetSettings(object form, string settingsJson)
    {
        ArgumentNullException.ThrowIfNull(settingsJson);
        if (form is not ContentZoneItemUpsertViewModel item)
            return false;
        item.ComponentPropertiesJson = settingsJson;
        return true;
    }

    public Task<Type?> SettingsTypeAsync(string componentKey, CancellationToken ct = default)
        => WidgetConfigurationJson.ResolveConfigurationTypeAsync(_widgets, componentKey, ct);
}
