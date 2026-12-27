using System.ComponentModel;

using ModelContextProtocol.Server;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.Mcp;

/// <summary>
/// MCP tools for the version history of top-level content types. Mirrors the version routes on
/// <c>AdminContentController</c>, including the <c>SupportsVersionHistory</c> guard.
/// </summary>
[McpServerToolType]
public sealed class VersionToolset
{
    private readonly IContentOperations _content;
    private readonly IMcpCaller _caller;

    public VersionToolset(IContentOperations content, IMcpCaller caller)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
    }

    private ContentOperationCaller Caller(string? culture, string? segment) => new(_caller.User, culture, segment);

    [McpServerTool(Name = "list_versions", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the version history for a content item, identified by its nodeId (shared across all versions).")]
    public async Task<VersionHistoryViewModel> ListVersions(
        [Description("The content type.")] string contentType,
        [Description("The nodeId shared by every version of the item.")] Guid nodeId,
        [Description("Optional: the variant culture whose history to list; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.ListVersionsAsync(Caller(culture, segment), contentType, nodeId, ct));

    [McpServerTool(Name = "get_version", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the editable view model for a single historical version, identified by that version's id.")]
    public async Task<object> GetVersion(
        [Description("The content type.")] string contentType,
        [Description("The id of the historical version.")] Guid versionId,
        [Description("Optional: the variant culture; a version id already names its variant when omitted.")] string? culture = null,
        [Description("Optional: the variant segment.")] string? segment = null,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.GetVersionAsync(Caller(culture, segment), contentType, versionId, ct));

    [McpServerTool(Name = "restore_version", Destructive = false, OpenWorld = false)]
    [Description("Restores a historical version as a new draft of the item in a single step. The new version is attributed to your token's user.")]
    public async Task<AdminSaveResult> RestoreVersion(
        [Description("The content type.")] string contentType,
        [Description("The id of the historical version to restore.")] Guid versionId,
        [Description("Optional: the item's current version number as you last read it; the restore is refused if it has changed since.")] int? expectedVersionNumber = null,
        [Description("Optional: the variant culture; the version id already names its variant when omitted.")] string? culture = null,
        [Description("Optional: the variant segment.")] string? segment = null,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.RestoreVersionAsync(Caller(culture, segment), contentType, versionId, expectedVersionNumber, ct));

    [McpServerTool(Name = "delete_version", OpenWorld = false)] // Destructive left at its true default: permanently deletes a version
    [Description("Permanently deletes a single historical version by its id. The latest version is never deleted (deleted: false). A page version that is part of a page history entry is refused with an error naming the entry; delete that entry first (delete_page_history_entry).")]
    public async Task<McpDeleteResult> DeleteVersion(
        [Description("The content type.")] string contentType,
        [Description("The id of the version to delete.")] Guid versionId,
        [Description("Optional: the variant culture; a version id already names its variant when omitted.")] string? culture = null,
        [Description("Optional: the variant segment.")] string? segment = null,
        CancellationToken ct = default)
        => new(McpToolHelpers.Answer(await _content.DeleteVersionAsync(Caller(culture, segment), contentType, versionId, ct)).Deleted);
}
