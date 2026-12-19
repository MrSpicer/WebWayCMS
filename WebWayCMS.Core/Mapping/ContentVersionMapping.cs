using WebWayCMS.Data.Models;
using WebWayCMS.Models;

namespace WebWayCMS.Mapping;

/// <summary>The version row every content type's upsert model maps to.</summary>
public static class ContentVersionMapping
{
    public static ContentVersion NewVersion(BaseContentViewModel s)
        => new()
        {
            Node = new ContentNode
            {
                Id = s.NodeId ?? Guid.Empty,
                IsHidden = s.IsHidden
            },
            Title = s.Title ?? string.Empty,
            Slug = s.Slug ?? string.Empty,
            PublishStartUtc = PubDate(s),
            PublishEndUtc = PubEnd(s)
        };

    private static DateTime? PubDate(BaseContentViewModel s)
        => s.PublicationDate.HasValue
            ? DateTime.SpecifyKind(s.PublicationDate.Value, DateTimeKind.Utc)
            : null;

    private static DateTime? PubEnd(BaseContentViewModel s)
        => s.PublicationEndDate.HasValue
            ? DateTime.SpecifyKind(s.PublicationEndDate.Value, DateTimeKind.Utc)
            : null;
}
