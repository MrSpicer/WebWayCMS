using System.ComponentModel;

using ModelContextProtocol.Server;

using WebWayCMS.Models.Editing;

namespace WebWayCMS.Mcp;

/// <summary>
/// Read-only MCP tool for concurrent editing awareness: who has an admin editor open right now, so an agent can check
/// before it writes. An agent's own writes need no tool: they are recorded like any other and shown to the open
/// editors ("… via MCP").
/// </summary>
[McpServerToolType]
public sealed class EditingToolset
{
    private readonly IEditingAwarenessModel _editing;

    public EditingToolset(IEditingAwarenessModel editing)
    {
        _editing = editing ?? throw new ArgumentNullException(nameof(editing));
    }

    [McpServerTool(Name = "list_active_editors", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the admin editor screens open right now (user, content type, item, its page or page layout, screen, "
        + "when it was opened and last seen). With nodeId, only those on that item or anywhere in its page's zone tree. "
        + "Advisory: an open editor never blocks a write, but a person may be about to save over it. Empty when the "
        + "feature is turned off.")]
    public async Task<IReadOnlyList<EditingSession>> ListActiveEditors(
        [Description("Optional content node id (an item, or a page/page layout to include its zone tree).")] Guid? nodeId = null,
        CancellationToken ct = default)
    {
        if (!_editing.Enabled)
            return [];
        return await _editing.ListActiveAsync(nodeId is { } id && id != Guid.Empty ? id : null, ct);
    }
}
