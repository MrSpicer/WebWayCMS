using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Editing;

/// <summary>
/// The editor page and the channel behind the current request, so a recorded change can tell which open editor made
/// it (that editor ignores its own changes). The host answers from the request; nothing here knows HTTP.
/// </summary>
public interface IEditorSessionContext
{
    /// <summary>The editor page's session id the request carries; null when it carries none (MCP, other callers).</summary>
    Guid? EditorSessionId { get; }

    /// <summary>The channel of the current request.</summary>
    ContentActivitySource Via { get; }
}
