using System.ComponentModel;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Mcp;

/// <summary>
/// MCP tools for the recycle bin, over the same <see cref="IRecycleBinService"/> as the admin's Recycle bin page: a delete
/// (delete_content, delete_child, delete_variant) moves content there, and these list it, bring it back or delete it for good.
/// </summary>
[McpServerToolType]
public sealed class RecycleBinToolset
{
    /// <summary>The most entries one page returns.</summary>
    public const int MaxTake = 200;

    private readonly IRecycleBinService _bin;
    private readonly IMcpCaller _caller;
    private readonly IPermissionService? _permissions;

    public RecycleBinToolset(IRecycleBinService bin, IMcpCaller caller, IPermissionService? permissions = null)
    {
        _bin = bin ?? throw new ArgumentNullException(nameof(bin));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
        _permissions = permissions;
    }

    [McpServerTool(Name = "list_deleted_content", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the recycle bin of the site, newest first: each entry is one delete (an item with what it contained, or one translation), with what you may restore or delete for good. Entries are deleted for good after the host's retention period (30 days by default). Paged: total is the match count.")]
    public async Task<McpRecycleBinPage> ListDeletedContent(
        [Description("Optional: only entries of this content type.")] string? contentType = null,
        [Description("How many to skip (default 0).")] int skip = 0,
        [Description("How many to return (default 50, max 200).")] int take = 50,
        CancellationToken ct = default)
    {
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, MaxTake);
        var page = await _bin.ListAsync(new RecycleBinListQuery(string.IsNullOrWhiteSpace(contentType) ? null : contentType, skip, take), ct);
        return new McpRecycleBinPage(
            page.Entries.Select(e => new McpRecycleBinEntry(
                e.Id, e.NodeId, e.ContentTypeKey, e.Title, e.Culture, e.Segment, e.DeletedUtc, e.DeletedBy, Math.Max(1, e.Members.Count))).ToList(),
            page.Total, skip, take);
    }

    [McpServerTool(Name = "restore_deleted_content", OpenWorld = false)]
    [Description("Brings a recycle bin entry back as unpublished drafts (publish it again to put it live); a translation comes back into its item. A slug another item took meanwhile gets a suffix (the notice says so). If its parent is still in the bin, restore that first; if its parent is gone, pass newParentId (an item of the site its type may sit under) or toTopLevel.")]
    public async Task<McpRestoreDeletedResult> RestoreDeletedContent(
        [Description("The entry id (from list_deleted_content).")] Guid entryId,
        [Description("Optional, when its parent is gone: the item to restore it under.")] Guid? newParentId = null,
        [Description("Optional, when its parent is gone: restore it at the top level (a type that needs no parent).")] bool toTopLevel = false,
        CancellationToken ct = default)
    {
        RestoredParent? parent = newParentId is { } chosen ? new RestoredParent(chosen) : toTopLevel ? new RestoredParent(null) : null;
        var result = await _bin.RestoreAsync(entryId, parent, ct);
        if (result.NeedsParent)
            throw new McpException($"{result.ErrorMessage} Pass newParentId (or toTopLevel when its type needs no parent).");
        if (!result.Success)
            throw new McpException(result.ErrorMessage ?? "It could not be restored.");
        return new McpRestoreDeletedResult(result.NodeId ?? Guid.Empty, result.Notice);
    }

    [McpServerTool(Name = "purge_deleted_content", OpenWorld = false)] // Destructive left at its true default: deletes for good
    [Description("Deletes a recycle bin entry for good: the item, what it contained and their history (or the translation's versions). This cannot be undone. Needs the purge permission, the empty-bin permission, or to have created every item in the entry.")]
    public async Task<McpDeleteResult> PurgeDeletedContent(
        [Description("The entry id (from list_deleted_content).")] Guid entryId,
        CancellationToken ct = default)
    {
        var (success, error) = await _bin.PurgeAsync(entryId, ct);
        if (!success)
            throw new McpException(error ?? RecycleBinStore.PurgeFailedMessage);
        return new McpDeleteResult(true);
    }

    [McpServerTool(Name = "empty_recycle_bin", OpenWorld = false)] // Destructive left at its true default: deletes everything in the bin for good
    [Description("Deletes every entry in the site's recycle bin for good. This cannot be undone. Needs the recyclebin.empty permission. An entry whose content type is not installed stays.")]
    public async Task<McpEmptyRecycleBinResult> EmptyRecycleBin(CancellationToken ct = default)
    {
        await McpToolHelpers.RequirePermissionAsync(_caller, _permissions, KernelPermissions.EmptyRecycleBin, ct);
        var (purged, kept) = await _bin.EmptyAsync(ct: ct);
        return new McpEmptyRecycleBinResult(purged, kept);
    }
}
