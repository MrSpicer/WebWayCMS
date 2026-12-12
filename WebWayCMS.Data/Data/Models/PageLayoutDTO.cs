namespace WebWayCMS.Data.Models;

/// <summary>
/// A page layout: a versioned content item naming an MVC layout file (<see cref="ViewName"/>, e.g. <c>_Layout</c>, a
/// <c>/Views/Shared/_Layout*.cshtml</c> file) and owning the content zones that file renders as layout zones. Pages
/// choose one through their configuration (<c>PageConfiguration.PageLayoutNodeId</c>); the site names a default
/// (<see cref="SiteDTO.DefaultPageLayoutNodeId"/>). Its zones are drafts until the layout is published, like a page's.
/// </summary>
public record PageLayoutDTO : IVersionedContent
{
    /// <summary>The longest <see cref="ViewName"/>.</summary>
    public const int ViewNameMaxLength = 256;

    public Guid VersionId { get; set; }
    public ContentVersion Version { get; set; } = new();

    /// <summary>The layout file's name without extension, e.g. <c>_Layout</c> or <c>_LayoutAdmin</c>.</summary>
    public string ViewName { get; set; } = string.Empty;
}
