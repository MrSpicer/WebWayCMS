namespace WebWayCMS.Data.Models;

/// <summary>
/// A CMS route row. Routes are not versioned — they are written by Publish and hard-deleted/replaced.
/// </summary>
public record CMSRouteDTO
{
    public Guid Id { get; set; }

    public string Pattern { get; set; } = string.Empty;

    /// <summary>
    /// Maximum stored length of <see cref="NavigationName"/>. Mirrored by the EF configuration —
    /// callers that derive a navigation name from longer text (a page title) must truncate to it.
    /// </summary>
    public const int NavigationNameMaxLength = 256;

    /// <summary>
    /// Human-readable link text for this route in navigation widgets. Routes without one are not shown.
    /// </summary>
    public string? NavigationName { get; set; }

    public string DefaultsJson { get; set; } = "{}";

    public string ConstraintsJson { get; set; } = "{}";

    public string DataTokensJson { get; set; } = "{}";

    public int Order { get; set; }

    public Guid? OwningContentNodeId { get; set; }

    /// <summary>
    /// The <see cref="SiteDTO"/> the row belongs to: its owning node's site, else the current site. Set when the
    /// row is written.
    /// </summary>
    public Guid SiteId { get; set; }

    /// <summary>
    /// The language this row belongs to (the route item's variant culture); <c>""</c> is the site's default culture.
    /// The pattern is unique per culture, so one page can have a different URL in each language.
    /// </summary>
    public string Culture { get; set; } = string.Empty;

    /// <summary>The longest stored culture tag.</summary>
    public const int CultureMaxLength = 32;

    public string? OwningContentType { get; set; }

    /// <summary>
    /// The route item this row was projected from; null for widget, code-based and manual rows.
    /// Projected rows are read-only in the admin and edited through their owner.
    /// </summary>
    public Guid? RouteNodeId { get; set; }

    public bool IsReserved { get; set; }
}
