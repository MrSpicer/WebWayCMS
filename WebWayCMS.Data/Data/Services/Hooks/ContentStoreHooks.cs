using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Hooks;

/// <summary>
/// The registered <see cref="IContentPublishRule"/>s and <see cref="IContentVersionDeletionHook"/>s (scoped), asked in
/// registration order. The first refusal wins.
/// </summary>
public sealed class ContentStoreHooks
{
    /// <summary>No hooks: every publish and delete goes ahead (a store built without the container).</summary>
    public static readonly ContentStoreHooks None = new([], []);

    private readonly IReadOnlyList<IContentPublishRule> _publishRules;
    private readonly IReadOnlyList<IContentVersionDeletionHook> _deletionHooks;

    public ContentStoreHooks(IEnumerable<IContentPublishRule> publishRules, IEnumerable<IContentVersionDeletionHook> deletionHooks)
    {
        _publishRules = (publishRules ?? throw new ArgumentNullException(nameof(publishRules))).ToList();
        _deletionHooks = (deletionHooks ?? throw new ArgumentNullException(nameof(deletionHooks))).ToList();
    }

    /// <summary>Why <paramref name="draft"/> can't go live now, or null.</summary>
    public async Task<ContentPublishRefusal?> CheckPublishAsync(ContentVersion draft, CancellationToken ct = default)
    {
        foreach (var rule in _publishRules)
        {
            if (await rule.CheckAsync(draft, ct) is { } refusal)
                return refusal;
        }
        return null;
    }

    /// <summary>Why a user may not delete the version, or null.</summary>
    public async Task<string?> RefuseVersionDeleteAsync(Guid versionId, CancellationToken ct = default)
    {
        foreach (var hook in _deletionHooks)
        {
            if (await hook.RefuseAsync(versionId, ct) is { } reason)
                return reason;
        }
        return null;
    }

    /// <summary>Lets every hook stage its part of deleting <paramref name="versionIds"/>.</summary>
    public async Task VersionsDeletingAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct = default)
    {
        foreach (var hook in _deletionHooks)
            await hook.DeletingAsync(versionIds, ct);
    }
}
