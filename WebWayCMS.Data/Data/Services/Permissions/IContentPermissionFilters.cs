using System.Linq.Expressions;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// A content permission for the current user over a whole content type, worked out once per request
/// (<see cref="ContentPermissionFilter"/>): as a database predicate for the admin's list, picker and count reads, and in
/// memory for the buttons of a list's rows.
/// </summary>
public interface IContentPermissionFilters
{
    /// <summary>Whether reads are filtered now.</summary>
    bool IsActive { get; }

    /// <summary>
    /// Filters reads of current drafts to what the user may view until the result is disposed; scopes nest. Safe admin
    /// requests and read tools open it. Inside a gated action (a write and its cascades) nothing is filtered.
    /// </summary>
    IDisposable Use();

    /// <summary>
    /// The read filter for <paramref name="contentType"/> (<see cref="ContentPermissions.View"/> in the current variant);
    /// <see cref="ContentPermissionFilter.All"/> outside <see cref="Use"/>, inside a gated action, for the system and for
    /// a system Admin.
    /// </summary>
    Task<ContentPermissionFilter> ForReadsAsync(string contentType, CancellationToken ct = default);

    /// <summary>
    /// The filter for <paramref name="permission"/> on <paramref name="contentType"/> in the current variant;
    /// <see cref="ContentPermissionFilter.All"/> for the system and for a system Admin.
    /// </summary>
    Task<ContentPermissionFilter> ForAsync(string contentType, string permission, CancellationToken ct = default);

    /// <summary>
    /// Whether the current user may use <paramref name="permission"/> on the item <paramref name="nodeId"/> of
    /// <paramref name="contentType"/>, decided from <see cref="ForAsync"/>: its creator and current draft's state are read
    /// only when the type's rules depend on them.
    /// </summary>
    Task<bool> AllowsAsync(string contentType, string permission, Guid nodeId, CancellationToken ct = default);

    /// <summary>
    /// The items of <paramref name="nodeIds"/>, of any content type, the current user may use <paramref name="permission"/>
    /// on, from one read of their types, creators and current drafts' states; unknown items are left out.
    /// </summary>
    Task<IReadOnlySet<Guid>> AllowedAsync(string permission, IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default);

    /// <summary>
    /// The current drafts of <paramref name="contentTypes"/> the user may view, as one predicate on versions for a query
    /// over several types (a type left out matches nothing); null when reads are not filtered (see <see cref="ForReadsAsync"/>).
    /// </summary>
    Task<Expression<Func<ContentVersion, bool>>?> ReadPredicateAsync(IReadOnlyCollection<string> contentTypes, CancellationToken ct = default);
}
