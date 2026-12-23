using WebWayCMS.Data.Services.Editing;
using WebWayCMS.PersonalData;

namespace WebWayCMS.EditingAwareness.PersonalData;

/// <summary>The Editing Awareness module's personal data contributor: the user's editor presence and change feed.</summary>
public sealed class EditingAwarenessPersonalDataContributor : IPersonalDataContributor
{
    private readonly IEditorPresenceStore _presence;
    private readonly IContentActivityStore _activity;

    public EditingAwarenessPersonalDataContributor(IEditorPresenceStore presence, IContentActivityStore activity)
    {
        _presence = presence ?? throw new ArgumentNullException(nameof(presence));
        _activity = activity ?? throw new ArgumentNullException(nameof(activity));
    }

    public string SectionName => "EditingAwareness";

    public PersonalDataStore Store => PersonalDataStore.Tenant;

    public async Task<object?> ExportAsync(string userId, CancellationToken ct = default)
        => new
        {
            Presence = await _presence.ListForUserAsync(userId, ct),
            Activity = await _activity.ListForUserAsync(userId, ct),
        };

    public async Task EraseAsync(string userId, CancellationToken ct = default)
    {
        await _presence.DeleteForUserAsync(userId, ct);
        await _activity.DeleteForUserAsync(userId, ct);
    }
}
