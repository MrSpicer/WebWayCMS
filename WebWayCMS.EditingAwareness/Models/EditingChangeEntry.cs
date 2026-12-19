namespace WebWayCMS.Models.Editing;

/// <summary>A change made by someone else (or another of the caller's tabs) since the screen loaded.</summary>
/// <param name="Id">The change feed id.</param>
/// <param name="Name">Who made it.</param>
/// <param name="IsSelf">True when the caller made it elsewhere (another tab, MCP).</param>
/// <param name="Via">The channel: <c>Admin</c>, <c>Mcp</c> or <c>Other</c>.</param>
/// <param name="Action">The user action (<c>Save</c>, <c>Publish</c>, …).</param>
/// <param name="Kind">What the write did (<c>Edited</c>, <c>Published</c>, …).</param>
/// <param name="NodeId">The item written.</param>
/// <param name="IsScreenItem">True when the item is the screen's own item (not another item in its tree).</param>
/// <param name="OccurredUtc">When it committed.</param>
/// <param name="MakesStale">True when the screen's loaded content is now behind and should be reloaded before saving.</param>
public sealed record EditingChangeEntry(
    long Id,
    string Name,
    bool IsSelf,
    string Via,
    string Action,
    string Kind,
    Guid NodeId,
    bool IsScreenItem,
    DateTime OccurredUtc,
    bool MakesStale,
    string Variant = "");
