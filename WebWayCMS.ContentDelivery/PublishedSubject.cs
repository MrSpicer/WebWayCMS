using WebWayCMS.Data.Models;

namespace WebWayCMS.ContentDelivery;

/// <summary>
/// The published version a field question is about; with a component (a widget or page type), the field is one of its settings.
/// </summary>
internal sealed record PublishedSubject(
    Guid NodeId, string Culture, string Segment, PermissionTargetKind? ComponentKind = null, string? ComponentKey = null)
{
    public static PublishedSubject Of(IVersionedContent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new PublishedSubject(item.Version.NodeId, item.Version.Culture, item.Version.Segment);
    }
}
