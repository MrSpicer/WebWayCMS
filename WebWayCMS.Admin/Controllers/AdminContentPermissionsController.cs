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
/// them, and an Explain box. It needs <c>roles.manage</c> and <c>content.view</c> on the item (404 otherwise); each change is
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

    private readonly IAdminHandlerRegistry _registry;
    private readonly IPermissionRuleAdmin _admin;
    private readonly IPermissionRuleService _rules;
    private readonly IItemPermissions _items;
    private readonly IUserAdminService _users;

    public AdminContentPermissionsController(
        IAdminHandlerRegistry registry, IPermissionRuleAdmin admin, IPermissionRuleService rules, IItemPermissions items,
        IUserAdminService users)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _admin = admin ?? throw new ArgumentNullException(nameof(admin));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _users = users ?? throw new ArgumentNullException(nameof(users));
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
