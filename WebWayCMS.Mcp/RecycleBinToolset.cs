using System.ComponentModel;

using ModelContextProtocol.Server;

using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.Mcp;

/// <summary>
/// MCP tools for the recycle bin, answered by <see cref="IContentOperations"/>: a delete
/// (delete_content, delete_child, delete_variant) moves content there, and these list it, bring it back or delete it for good.
/// </summary>
[McpServerToolType]
public sealed class RecycleBinToolset
{
    /// <summary>The most entries one page returns.</summary>
    public const int MaxTake = ContentOperationService.MaxDeletedTake;

    private readonly IContentOperations _content;
    private readonly IMcpCaller _caller;

    public RecycleBinToolset(IContentOperations content, IMcpCaller caller)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
    }

    private ContentOperationCaller Caller => new(_caller.User);

    [McpServerTool(Name = "list_deleted_content", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the recycle bin of the site, newest first: each entry is one delete (an item with what it contained, or one translation), with what you may restore or delete for good. Entries are deleted for good after the host's retention period (30 days by default). Paged: total is the match count.")]
    public async Task<McpRecycleBinPage> ListDeletedContent(
        [Description("Optional: only entries of this content type.")] string? contentType = null,
        [Description("How many to skip (default 0).")] int skip = 0,
        [Description("How many to return (default 50, max 200).")] int take = 50,
        CancellationToken ct = default)
    {
        var page = McpToolHelpers.Answer(await _content.ListDeletedAsync(Caller, contentType, skip, take, ct));
        return new McpRecycleBinPage(
            page.Items.Select(e => new McpRecycleBinEntry(
                e.EntryId, e.NodeId, e.ContentType, e.Title, e.Culture, e.Segment, e.DeletedUtc, e.DeletedBy, e.ItemCount)).ToList(),
            page.Total, page.Skip, page.Take);
    }

    [McpServerTool(Name = "restore_deleted_content", OpenWorld = false)]
    [Description("Brings a recycle bin entry back as unpublished drafts (publish it again to put it live); a translation comes back into its item. A slug another item took meanwhile gets a suffix (the notice says so). If its parent is still in the bin, restore that first; if its parent is gone, pass newParentId (an item of the site its type may sit under) or toTopLevel.")]
    public async Task<McpRestoreDeletedResult> RestoreDeletedContent(
        [Description("The entry id (from list_deleted_content).")] Guid entryId,
        [Description("Optional, when its parent is gone: the item to restore it under.")] Guid? newParentId = null,
        [Description("Optional, when its parent is gone: restore it at the top level (a type that needs no parent).")] bool toTopLevel = false,
        CancellationToken ct = default)
    {
        var restored = McpToolHelpers.Answer(await _content.RestoreDeletedAsync(Caller, entryId, newParentId, toTopLevel, ct));
        return new McpRestoreDeletedResult(restored.NodeId, restored.Notice);
    }

    [McpServerTool(Name = "purge_deleted_content", OpenWorld = false)] // Destructive left at its true default: deletes for good
    [Description("Deletes a recycle bin entry for good: the item, what it contained and their history (or the translation's versions). This cannot be undone. Needs the purge permission, the empty-bin permission, or to have created every item in the entry.")]
    public async Task<McpDeleteResult> PurgeDeletedContent(
        [Description("The entry id (from list_deleted_content).")] Guid entryId,
        CancellationToken ct = default)
        => new(McpToolHelpers.Answer(await _content.PurgeDeletedAsync(Caller, entryId, ct)).Deleted);

    [McpServerTool(Name = "empty_recycle_bin", OpenWorld = false)] // Destructive left at its true default: deletes everything in the bin for good
    [Description("Deletes every entry in the site's recycle bin for good. This cannot be undone. Needs the recyclebin.empty permission. An entry whose content type is not installed stays.")]
    public async Task<McpEmptyRecycleBinResult> EmptyRecycleBin(CancellationToken ct = default)
    {
        var emptied = McpToolHelpers.Answer(await _content.EmptyRecycleBinAsync(Caller, ct));
        return new McpEmptyRecycleBinResult(emptied.Purged, emptied.Kept);
    }
}
