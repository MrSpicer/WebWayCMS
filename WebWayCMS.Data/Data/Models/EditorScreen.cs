namespace WebWayCMS.Data.Models;

/// <summary>The kind of admin editing screen a presence row (<see cref="EditorPresenceDTO"/>) was sent from.</summary>
public enum EditorScreen
{
    /// <summary>The generic edit form of an item (<c>/wadmin/{contentType}/edit/{id}</c>).</summary>
    Form = 0,

    /// <summary>The page zone editor (<c>/wadmin/contentzones/page/{id}</c>).</summary>
    PageZones = 1,

    /// <summary>The page layout zone editor (<c>/wadmin/contentzones/layout/{id}</c>).</summary>
    LayoutZones = 2,

    /// <summary>The single-zone editor (<c>/wadmin/contentzones/zone-edit/{id}</c>).</summary>
    Zone = 3
}
