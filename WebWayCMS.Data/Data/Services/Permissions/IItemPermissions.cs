using System.Security.Claims;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>Whether a user may use a content permission on one existing item, with its type, creator and parents looked up.</summary>
public interface IItemPermissions
{
    /// <summary>
    /// Whether <paramref name="user"/> may use <paramref name="permission"/> on <paramref name="nodeId"/> in the
    /// selected variant (<c>IContentVariantScope</c>), its version in <paramref name="state"/> (the item's current draft's state when null); false for an unknown item.
    /// </summary>
    Task<bool> AllowsAsync(ClaimsPrincipal? user, string permission, Guid nodeId, ContentVersionState? state = null, CancellationToken ct = default);

    /// <summary>
    /// Whether <paramref name="user"/> may use <paramref name="permission"/> on the item of the version
    /// <paramref name="versionId"/>, in that version's state, variant and component; false for an unknown version.
    /// </summary>
    Task<bool> AllowsVersionAsync(ClaimsPrincipal? user, string permission, Guid versionId, CancellationToken ct = default);

    /// <summary>The item the version <paramref name="versionId"/> belongs to; null for an unknown version.</summary>
    Task<Guid?> NodeOfVersionAsync(Guid versionId, CancellationToken ct = default);

    /// <summary>The language and segment of the version <paramref name="versionId"/>; null for an unknown version.</summary>
    Task<ContentVariant?> VariantOfVersionAsync(Guid versionId, CancellationToken ct = default);

    /// <summary>
    /// The request <see cref="AllowsAsync"/> asks for <paramref name="permission"/> on <paramref name="nodeId"/>: its type,
    /// parents, creator, component, selected variant and state (the current draft's when <paramref name="state"/> is null); null for an unknown item.
    /// </summary>
    Task<PermissionRequest?> RequestForAsync(
        string permission, Guid nodeId, ContentVersionState? state = null, CancellationToken ct = default);

    /// <summary>The content type and current draft title (the default variant's, else another's) of each known item of <paramref name="nodeIds"/>.</summary>
    Task<IReadOnlyDictionary<Guid, ContentItemLabel>> LabelsAsync(IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default);
}
