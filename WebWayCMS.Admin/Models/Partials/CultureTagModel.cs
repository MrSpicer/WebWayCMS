namespace WebWayCMS.Admin.Partials;

/// <summary>
/// The tag naming the culture a screen works in (the partial <c>_CultureTag</c>): the header of every list, edit,
/// history, page-history and zone-editor screen, and the Dashboard's recent-changes rows. Renders nothing for the
/// site's default culture, so a one-culture (or default-viewing) admin is unchanged.
/// </summary>
public sealed class CultureTagModel
{
    /// <summary>The selected culture's tag, empty for the site's default culture.</summary>
    public string Culture { get; init; } = string.Empty;
}
