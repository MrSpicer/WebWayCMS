using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Editing;
using WebWayCMS.PersonalData;

namespace WebWayCMS.EditingAwareness.PersonalData;

/// <summary>The Editing Awareness module's personal data contributor: the user's editor presence and change feed.</summary>
public sealed class EditingAwarenessPersonalDataContributor : IPersonalDataContributor
{
    private readonly IEditorPresenceStore _presence;
    private readonly IContentActivityStore _activity;
    private readonly CmsDbContext? _content;

    public EditingAwarenessPersonalDataContributor(IEditorPresenceStore presence, IContentActivityStore activity, CmsDbContext? content = null)
    {
        _presence = presence ?? throw new ArgumentNullException(nameof(presence));
        _activity = activity ?? throw new ArgumentNullException(nameof(activity));
        _content = content;
    }

    public string SectionName => "EditingAwareness";

    public PersonalDataStore Store => PersonalDataStore.Tenant;

    public async Task<object?> ExportAsync(string userId, CancellationToken ct = default)
        => new
        {
            Presence = await _presence.ListForUserAsync(userId, ct),
            Activity = await _activity.ListForUserAsync(userId, ct),
        };

    /// <summary>The sites of the items the user has open or changed; an item purged since names none.</summary>
    public async Task<IReadOnlyCollection<Guid?>> SitesAsync(string userId, CancellationToken ct = default)
    {
        if (_content == null)
            return [];
        var nodeIds = (await _presence.ListForUserAsync(userId, ct)).Select(p => p.NodeId)
            .Concat((await _activity.ListForUserAsync(userId, ct)).Select(a => a.NodeId))
            .Distinct().ToList();
        return await _content.Set<ContentNode>().AsNoTracking()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(n => nodeIds.Contains(n.Id)).Select(n => n.SiteId).Distinct().ToListAsync(ct);
    }

    public async Task EraseAsync(string userId, CancellationToken ct = default)
    {
        await _presence.DeleteForUserAsync(userId, ct);
        await _activity.DeleteForUserAsync(userId, ct);
    }
}
