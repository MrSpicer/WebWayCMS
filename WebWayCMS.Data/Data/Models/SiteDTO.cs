namespace WebWayCMS.Data.Models;

/// <summary>
/// A site: the owner of every <see cref="ContentNode"/> and <see cref="CMSRouteDTO"/>. Not versioned and not a
/// content node (nodes point at sites). One site is the default (<see cref="IsDefault"/>, at most one, enforced by
/// a filtered unique index); it is created at boot from a content seed <c>site</c> block, or generated when none
/// exists. Reads are scoped to the current site by the <c>Site</c> query filter.
/// </summary>
public record SiteDTO
{
    /// <summary>The longest <see cref="Name"/>.</summary>
    public const int NameMaxLength = 256;

    public Guid Id { get; set; }

    /// <summary>The tenant that owns the site. Validated by the site service (no foreign key: tenant databases have no Tenants table).</summary>
    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>True for the site a request resolves to when nothing else picks one.</summary>
    public bool IsDefault { get; set; }

    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// The site's default page layout (a <see cref="PageLayoutDTO"/> node): used by a page that picks none, and for the
    /// layout zones of a view that is not a CMS page when it renders this layout's file. Null: no default.
    /// </summary>
    public Guid? DefaultPageLayoutNodeId { get; set; }

    public List<SiteHostnameDTO> Hostnames { get; set; } = new();

    /// <summary>The languages enabled on this site; the default one maps to the <c>""</c> variant.</summary>
    public List<SiteCultureDTO> Cultures { get; set; } = new();
}
