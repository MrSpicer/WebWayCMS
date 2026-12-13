using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>One committed store write, as an event reports it.</summary>
/// <param name="NodeId">The item written.</param>
/// <param name="ContentTypeKey">Its content type.</param>
/// <param name="VersionId">The version written (the deleted version for <see cref="ContentChangeKind.VersionDeleted"/>; empty for <see cref="ContentChangeKind.Deleted"/>).</param>
/// <param name="ChangeSetId">The change set the write belongs to (empty when none was open).</param>
/// <param name="Kind">What the write did.</param>
public sealed record ContentChange(
    Guid NodeId,
    string ContentTypeKey,
    Guid VersionId,
    Guid ChangeSetId,
    ContentChangeKind Kind,
    ContentVariant Variant = default);
