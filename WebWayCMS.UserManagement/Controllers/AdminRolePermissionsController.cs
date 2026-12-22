using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Accounts;
using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Users;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Controllers.Admin;

/// <summary>
/// The form posts of a role's permission matrix (User Roles widget): copy a role, save changed cells, add and remove a
/// conditional rule. Each runs through <see cref="IPermissionRuleAdmin"/>, which checks delegation and scope, flashes the
/// outcome and redirects back (<c>returnUrl</c>, local URLs only; else the seeded Roles page).
/// </summary>
[RequirePermission(AccountsPermissions.ManageRoles)]
[Route(UserManagementRoutes.ActionBase)]
public class AdminRolePermissionsController : Controller
{
    public const string CopiedMessage = "Created '{0}' with {1} rules copied from '{2}'.";
    public const string CopiedLeftOutMessage = "Created '{0}' with {1} rules copied from '{2}'; {3} rules you may not grant were left out.";
    public const string SavedMessage = "Saved {0} changes.";
    public const string RuleAddedMessage = "Rule added.";
    public const string RuleRemovedMessage = "Rule removed.";
    public const string BadTargetMessage = "Choose what the rule is on.";
    public const string NoRoleMessage = "Choose a role.";

    private readonly IPermissionRuleAdmin _rules;

    public AdminRolePermissionsController(IPermissionRuleAdmin rules)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
    }

    [HttpPost("roles/copy")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CopyRole(string? name, string? copyName, string? returnUrl, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Finish(false, NoRoleMessage, returnUrl);
        var result = await _rules.CopyRoleAsync(User, name, copyName ?? string.Empty, ct);
        var message = !result.Success ? result.ErrorMessage
            : result.LeftOut > 0 ? string.Format(CopiedLeftOutMessage, copyName!.Trim(), result.Copied, name.Trim(), result.LeftOut)
            : string.Format(CopiedMessage, copyName!.Trim(), result.Copied, name.Trim());
        return Finish(result.Success, message, returnUrl);
    }

    /// <summary>
    /// Saves the matrix cells whose choice (<paramref name="cells"/>) differs from what the form showed (<paramref name="was"/>),
    /// each as <see cref="PermissionCellValues.Cell"/>. The first refusal, if any, is flashed; the rest are saved.
    /// </summary>
    [HttpPost("roles/permissions")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveCells(
        string? role, string? scope, string[]? cells, string[]? was, string? returnUrl, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(role))
            return Finish(false, NoRoleMessage, returnUrl);
        var before = (was ?? []).Select(PermissionCellValues.TryParseCell).OfType<PermissionCellChange>()
            .GroupBy(Key).ToDictionary(g => g.Key, g => g.First().Effect);
        var changes = (cells ?? []).Select(PermissionCellValues.TryParseCell).OfType<PermissionCellChange>()
            .Where(c => !before.TryGetValue(Key(c), out var effect) || effect != c.Effect)
            .ToList();
        var result = await _rules.SetCellsAsync(User, role, UserManagementRoutes.ParseScope(scope), changes, ct);
        return result.Errors.Count > 0
            ? Finish(false, result.Errors[0], returnUrl)
            : Finish(true, string.Format(SavedMessage, result.Applied), returnUrl);
    }

    [HttpPost("roles/rules/add")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddRule(
        string? role, string? scope, string? permission, string? target, PermissionEffect effect, bool ownContentOnly,
        string? culture, string? segment, ContentVersionState? state, string? returnUrl, CancellationToken ct)
    {
        if (!PermissionCellValues.TryParseTarget(target, out var kind, out var key) || kind == PermissionTargetKind.Item)
            return Finish(false, BadTargetMessage, returnUrl);
        var (added, error) = await _rules.AddRuleAsync(User, new PermissionRuleDTO
        {
            RoleName = role ?? string.Empty,
            Permission = permission?.Trim() ?? string.Empty,
            Effect = effect,
            Scope = UserManagementRoutes.ParseScope(scope),
            TargetKind = kind,
            TargetKey = key,
            OwnContentOnly = ownContentOnly,
            Culture = string.IsNullOrWhiteSpace(culture) ? null : culture.Trim(),
            Segment = string.IsNullOrWhiteSpace(segment) ? null : segment.Trim(),
            VersionState = state,
        }, ct);
        return Finish(added, added ? RuleAddedMessage : error, returnUrl);
    }

    [HttpPost("roles/rules/remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveRule(Guid ruleId, string? returnUrl, CancellationToken ct)
    {
        var (removed, error) = await _rules.RemoveRuleAsync(User, ruleId, null, ct);
        return Finish(removed, removed ? RuleRemovedMessage : error, returnUrl);
    }

    private static string Key(PermissionCellChange cell)
        => $"{cell.Permission}|{PermissionCellValues.Target(cell.Kind, cell.Key)}".ToLowerInvariant();

    private IActionResult Finish(bool success, string? message, string? returnUrl)
    {
        TempData.Flash(success, message);
        return LocalRedirect(Url.LocalOrDefault(returnUrl, UserManagementRoutes.RolesPagePath)!);
    }
}
