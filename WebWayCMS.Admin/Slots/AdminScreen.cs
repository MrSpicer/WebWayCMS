using WebWayCMS.Data.Models;

namespace WebWayCMS.Admin.Slots;

/// <summary>An admin screen that edits one item.</summary>
public sealed record AdminScreen(string ContentType, Guid NodeId, EditorScreen Screen);
