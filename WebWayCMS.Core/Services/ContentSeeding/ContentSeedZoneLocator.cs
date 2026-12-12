namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// Names the zone a seeded zone item goes into: exactly one of <see cref="Page"/>, <see cref="Layout"/> or
/// <see cref="Item"/>, with a <see cref="Slot"/>. Each takes a node id or an <c>@seed:{guid}</c> reference. The zone is
/// created when it does not exist yet, exactly as rendering the page or layout would create it.
/// </summary>
public sealed class ContentSeedZoneLocator
{
    /// <summary>The owning page, for a zone a page template renders.</summary>
    public string? Page { get; set; }

    /// <summary>The owning page layout, for a layout zone (<c>layout: true</c>) its layout file renders.</summary>
    public string? Layout { get; set; }

    /// <summary>The owning zone item, for a nested zone (e.g. a Layout column).</summary>
    public string? Item { get; set; }

    /// <summary>
    /// The retired global (name-based) zone form. Global zones no longer exist: a locator naming one is skipped with a
    /// warning (use <see cref="Layout"/> for content shared by every page).
    /// </summary>
    public string? Name { get; set; }

    /// <summary>The slot name the template renders, e.g. <c>Main</c>. Required.</summary>
    public string? Slot { get; set; }
}
