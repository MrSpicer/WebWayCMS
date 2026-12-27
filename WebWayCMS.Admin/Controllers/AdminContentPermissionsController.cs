using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Accounts;
using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Permissions;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Controllers.Admin;

/// <summary>
/// An item's Permissions screen (<c>/wadmin/{type}/permissions/{id}</c>): the rules set on the item, forms to add and remove
/// them, and an Explain box; and the same rules as a grid of roles and permissions, for the zone editor's dialog. It needs <c>roles.manage</c> and <c>content.view</c> on the item (404 otherwise); each change is
/// checked by <see cref="IPermissionRuleAdmin"/> (delegation), which says why it refused.
/// </summary>
[RequirePermission(KernelPermissions.UseAdmin)]
[RequirePermission(AccountsPermissions.ManageRoles)]
[Route("wadmin")]
public class AdminContentPermissionsController : Controller
{
    public const string ViewPath = "~/Views/AdminContentPermissions/Index.cshtml";
    public const string RuleAddedMessage = "Rule added.";
    public const string RuleRemovedMessage = "Rule removed.";
    public const string GridViewPath = "~/Views/Shared/_ItemPermissionGrid.cshtml";
    public const string BadCellsMessage = "The permission changes could not be read.";

    private readonly IAdminHandlerRegistry _registry;
    private readonly IPermissionRuleAdmin _admin;
    private readonly IPermissionRuleService _rules;
    private readonly IItemPermissions _items;
    private readonly IUserAdminService _users;
    private readonly IContentAncestry _ancestry;

    public AdminContentPermissionsController(
        IAdminHandlerRegistry registry, IPermissionRuleAdmin admin, IPermissionRuleService rules, IItemPermissions items,
        IUserAdminService users, IContentAncestry ancestry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _admin = admin ?? throw new ArgumentNullException(nameof(admin));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
    }

    [HttpGet("{contentType:admincontenttype}/permissions/{nodeId:guid}")]
    public async Task<IActionResult> Index(
        string contentType, Guid nodeId, string? explainRole, string? explainUser, string? explainPermission, CancellationToken ct)
    {
        if (await LabelAsync(contentType, nodeId, ct) is not { } label)
            return NotFound();

        PermissionExplanation? explanation = null;
        if (!string.IsNullOrWhiteSpace(explainPermission)
            && await _items.RequestForAsync(explainPermission.Trim(), nodeId, null, ct) is { } request)
            explanation = await _admin.ExplainAsync(User, new PermissionExplainSubject(explainRole, explainUser), request, ct);

        var roles = (await _users.ListRolesAsync(ct)).Select(r => r.Name);
        return View(ViewPath, new ItemPermissionsViewModel
        {
            ContentType = contentType,
            NodeId = nodeId,
            Title = label.Title,
            Rules = await _rules.ListItemRulesAsync(nodeId, ct),
            Holders = [.. roles, PermissionHolders.SignedIn, PermissionHolders.Everyone],
            ExplainRole = explainRole,
            ExplainUser = explainUser,
            ExplainPermission = explainPermission,
            Explanation = explanation,
            CurrentUrl = Request.Path + Request.QueryString,
        });
    }

    [HttpPost("{contentType:admincontenttype}/permissions/{nodeId:guid}/add")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(
        string contentType, Guid nodeId, string? roleName, string? permission, PermissionEffect effect,
        PermissionItemCoverage coverage, bool ownContentOnly, CancellationToken ct,
        string? culture = null, string? segment = null, ContentVersionState? state = null)
    {
        if (await LabelAsync(contentType, nodeId, ct) == null)
            return NotFound();
        var (added, error) = await _admin.AddRuleAsync(User, new PermissionRuleDTO
        {
            RoleName = roleName ?? string.Empty,
            Permission = permission?.Trim() ?? string.Empty,
            Effect = effect,
            Scope = PermissionRuleScope.Site,
            TargetKind = PermissionTargetKind.Item,
            NodeId = nodeId,
            Coverage = coverage,
            OwnContentOnly = ownContentOnly,
            Culture = string.IsNullOrWhiteSpace(culture) ? null : culture.Trim(),
            Segment = string.IsNullOrWhiteSpace(segment) ? null : segment.Trim(),
            VersionState = state,
        }, ct);
        TempData.Flash(added, added ? RuleAddedMessage : error);
        return RedirectToAction(nameof(Index), new { contentType, nodeId });
    }

    [HttpPost("{contentType:admincontenttype}/permissions/{nodeId:guid}/remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(string contentType, Guid nodeId, Guid ruleId, CancellationToken ct)
    {
        if (await LabelAsync(contentType, nodeId, ct) == null)
            return NotFound();
        var (removed, error) = await _admin.RemoveRuleAsync(User, ruleId, nodeId, ct);
        TempData.Flash(removed, removed ? RuleRemovedMessage : error);
        return RedirectToAction(nameof(Index), new { contentType, nodeId });
    }

    /// <summary>The item's rules as a grid of roles and permissions (a partial).</summary>
    [HttpGet("{contentType:admincontenttype}/permissions/{nodeId:guid}/grid")]
    public async Task<IActionResult> Grid(string contentType, Guid nodeId, CancellationToken ct)
        => await LabelAsync(contentType, nodeId, ct) == null ? NotFound() : await GridAsync(contentType, nodeId, null, ct);

    /// <summary>Saves the changed cells, live at once, and answers with the grid as it now is, what was saved and what was refused.</summary>
    [HttpPost("{contentType:admincontenttype}/permissions/{nodeId:guid}/grid")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveGrid(
        string contentType, Guid nodeId, [FromBody] ItemPermissionCellsRequest? request, CancellationToken ct)
    {
        if (await LabelAsync(contentType, nodeId, ct) == null)
            return NotFound();
        if (ChangesOf(request) is not { } changes)
            return BadRequest(new { error = BadCellsMessage });
        return await GridAsync(contentType, nodeId, await _admin.SetItemCellsAsync(User, nodeId, changes, ct), ct);
    }

    private async Task<IActionResult> GridAsync(string contentType, Guid nodeId, PermissionChangeResult? result, CancellationToken ct)
    {
        var hasChildren = (await _ancestry.DescendantsAsync([nodeId], ct)).Count > 0;
        var grid = await _admin.GetItemGridAsync(User, nodeId, ItemPermissionColumns.For(contentType, hasChildren), ct);
        return grid == null
            ? NotFound()
            : PartialView(GridViewPath, new ItemPermissionGridViewModel { ContentType = contentType, NodeId = nodeId, Grid = grid, Result = result });
    }

    /// <summary>The posted cells; null when there are none or one can't be read.</summary>
    private static List<ItemPermissionCellChange>? ChangesOf(ItemPermissionCellsRequest? request)
    {
        if (request?.Cells is not { Count: > 0 } cells)
            return null;
        var changes = new List<ItemPermissionCellChange>();
        foreach (var cell in cells)
        {
            if (string.IsNullOrWhiteSpace(cell?.Role) || string.IsNullOrWhiteSpace(cell.Permission))
                return null;
            PermissionEffect? effect = cell.Effect switch
            {
                nameof(PermissionEffect.Allow) => PermissionEffect.Allow,
                nameof(PermissionEffect.Deny) => PermissionEffect.Deny,
                _ => null,
            };
            if (effect == null && !string.IsNullOrEmpty(cell.Effect))
                return null;
            changes.Add(new ItemPermissionCellChange(cell.Role, cell.Permission, effect));
        }
        return changes;
    }

    /// <summary>The item's label when it is an item of <paramref name="contentType"/> the user may view; else null.</summary>
    private async Task<ContentItemLabel?> LabelAsync(string contentType, Guid nodeId, CancellationToken ct)
    {
        if (_registry.GetHandler(contentType) is not { IsContentType: true })
            return null;
        if (!await _items.AllowsAsync(User, ContentPermissions.View, nodeId, null, ct))
            return null;
        return (await _items.LabelsAsync([nodeId], ct)).TryGetValue(nodeId, out var label)
            && string.Equals(label.ContentType, contentType, StringComparison.OrdinalIgnoreCase)
                ? label
                : null;
    }
}
