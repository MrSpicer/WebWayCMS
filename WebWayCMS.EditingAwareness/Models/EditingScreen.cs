using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.Editing;

/// <summary>What an editor screen reports with its heartbeats, worked out when the screen renders.</summary>
/// <param name="ContentType">The edited item's content type.</param>
/// <param name="NodeId">The edited item (the page or layout of a zone editor, the zone of the single-zone editor).</param>
/// <param name="RootNodeId">The page or page layout whose zone tree holds the item; null when none.</param>
/// <param name="Screen">The kind of screen.</param>
/// <param name="Cursor">The change feed position read before the screen loaded its data.</param>
public sealed record EditingScreen(string ContentType, Guid NodeId, Guid? RootNodeId, EditorScreen Screen, long Cursor);
