using System.ComponentModel;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.PageHistory;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Mcp;

/// <summary>
/// MCP tools for a page's page-set history: every publish of the page together with all of its zone
/// items. Mirrors <c>AdminPageHistoryController</c>.
/// </summary>
[McpServerToolType]
public sealed class PageHistoryToolset
{
    private readonly IPageHistoryModel _model;
    private readonly IMcpCaller _caller;
    private readonly IContentVariantScope? _variantScope;
    private readonly ISiteContext? _siteContext;
    private readonly IEnumerable<IContentVariantAxis>? _variantAxes;
    private readonly IItemPermissions? _items;

    public PageHistoryToolset(IPageHistoryModel model, IMcpCaller caller, IContentVariantScope? variantScope = null,
        ISiteContext? siteContext = null, IEnumerable<IContentVariantAxis>? variantAxes = null, IItemPermissions? items = null)
    {
        _items = items;
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
        _variantScope = variantScope;
        _siteContext = siteContext;
        _variantAxes = variantAxes;
    }

    [McpServerTool(Name = "list_page_history", ReadOnly = true, OpenWorld = false)]
    [Description("Lists a page's history entries, newest first. An entry is recorded after every change to the page or its zone items (kind Draft, with a note such as \"Added ContentBlock to Main\") and after every publish (kind Published: what went live). Each holds the page and every active zone item, nested zones included. Paged: totalCount is the page's entry count, hasOlder says whether to request the next skip. A page layout (pagelayouts) has the same history, for its layout zones.")]
    public async Task<PageHistoryIndexViewModel> ListPageHistory(
        [Description("The page's (or page layout's) nodeId.")] Guid pageNodeId,
        [Description("How many of the newest entries to skip (default 0).")] int skip = 0,
        [Description("How many entries to return (default 50, max 200).")] int take = IPageHistoryService.DefaultPageSize,
        [Description("Optional: the variant culture whose history to list; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        await RequireRestoreAsync(pageNodeId, ct);
        return await _model.GetIndexAsync(pageNodeId, skip, take, ct)
           ?? throw new McpException($"No page or page layout found with nodeId '{pageNodeId}'.");
    }

    [McpServerTool(Name = "get_page_history_entry", ReadOnly = true, OpenWorld = false)]
    [Description("Gets one page history entry. By default its zone items and how they changed relative to the previous entry. With compareWithCurrent, how the page's current drafts changed since the entry (what revert_page_to_entry would undo) plus the stateToken that revert_page_to_entry requires.")]
    public async Task<object> GetPageHistoryEntry(
        [Description("The page's (or page layout's) nodeId.")] Guid pageNodeId,
        [Description("The history entry id (from list_page_history).")] Guid entryId,
        [Description("Compare the entry with the page's current drafts instead of with the previous entry.")] bool compareWithCurrent = false,
        [Description("Optional: the variant culture whose history to read; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        await RequireRestoreAsync(pageNodeId, ct);
        object? vm = compareWithCurrent
            ? await _model.GetCompareAsync(pageNodeId, entryId, ct)
            : await _model.GetEntryAsync(pageNodeId, entryId, ct);
        return vm ?? throw new McpException($"No history entry '{entryId}' found for page '{pageNodeId}'.");
    }

    [McpServerTool(Name = "revert_page_to_entry", Destructive = false, OpenWorld = false)]
    [Description("Reverts a page and all of its zone items to a history entry, as drafts (nothing goes live until publish_content publishes the page). Zone items added since the entry become inactive drafts; nothing is deleted. Requires the stateToken from get_page_history_entry with compareWithCurrent=true; it is refused if the page changed since.")]
    public async Task<McpRevertResult> RevertPageToEntry(
        [Description("The page's (or page layout's) nodeId.")] Guid pageNodeId,
        [Description("The history entry id.")] Guid entryId,
        [Description("The stateToken from get_page_history_entry (compareWithCurrent=true).")] string stateToken,
        [Description("Optional: the variant culture to revert; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        await RequireRestoreAsync(pageNodeId, ct);
        var (success, error) = await _model.RevertAsync(pageNodeId, entryId, stateToken, ct);
        if (!success)
            throw new McpException(error!);
        return new McpRevertResult(true);
    }

    [McpServerTool(Name = "delete_page_history_entry", OpenWorld = false)] // Destructive left at its true default: permanently deletes a history entry
    [Description("Permanently deletes a page history entry. The versions it captured are kept (and can then be deleted on their own).")]
    public async Task<McpDeleteResult> DeletePageHistoryEntry(
        [Description("The page's (or page layout's) nodeId.")] Guid pageNodeId,
        [Description("The history entry id.")] Guid entryId,
        [Description("Optional: the variant culture; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        await RequireRestoreAsync(pageNodeId, ct);
        if (!await _model.DeleteAsync(pageNodeId, entryId, ct))
            throw new McpException($"No history entry '{entryId}' found for page '{pageNodeId}'.");
        return new McpDeleteResult(true);
    }

    /// <summary>Page history is for whoever may restore the page (as on the admin's history screens).</summary>
    private Task RequireRestoreAsync(Guid pageNodeId, CancellationToken ct)
        => McpToolHelpers.RequireOnItemAsync(_caller, _items, ContentPermissions.Restore, pageNodeId, ct);
}
