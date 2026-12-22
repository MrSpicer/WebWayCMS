using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tests.Permissions;

/// <summary>Matrix cells and single rules changed under the delegation rules.</summary>
[TestFixture]
public class PermissionRuleAdminChangeTests : PermissionRuleAdminFixture
{
    private static PermissionCellChange Cell(
        string permission, PermissionEffect? effect, PermissionTargetKind kind = PermissionTargetKind.ContentType, string? key = "pages")
        => new(permission, kind, key, effect);

    private List<PermissionRuleDTO> RulesOf(string role) => Rules.Rules.Where(r => r.RoleName == role).ToList();

    [Test]
    public async Task SetCellsAsync_AllowsWhatTheUserHolds_DeniesAnything_AndInheritRemoves()
    {
        Rules.Rules.Add(Rule("Writers", ContentPermissions.View, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Publish, PermissionTargetKind.ContentType, "pages"));

        var result = await Admin().SetCellsAsync(Actor, " Writers ", PermissionRuleScope.Site,
        [
            Cell(ContentPermissions.Edit, PermissionEffect.Allow),
            Cell(ContentPermissions.Delete, PermissionEffect.Deny),
            Cell(ContentPermissions.Publish, null),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(new PermissionChangeResult(3, [])).Using<PermissionChangeResult>(SameResult));
            Assert.That(RulesOf("Writers").Select(r => (r.Permission, r.Effect)), Is.EquivalentTo(new[]
            {
                (ContentPermissions.View, PermissionEffect.Deny), (ContentPermissions.Edit, PermissionEffect.Allow),
                (ContentPermissions.Delete, PermissionEffect.Deny),
            }));
            Assert.That(RulesOf("Writers").All(r => r.Scope == PermissionRuleScope.Site && r.ScopeId == Site && r.TargetKey == "pages"));
        });
    }

    [Test]
    public async Task SetCellsAsync_WhatTheUserDoesNotHold_IsRefused_AsIsRemovingADeny()
    {
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Delete, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny));

        var result = await Admin().SetCellsAsync(Actor, "Writers", PermissionRuleScope.Site,
        [
            Cell(ContentPermissions.Publish, PermissionEffect.Allow),
            Cell(ContentPermissions.Delete, null),
            Cell(ContentPermissions.Edit, null),
        ]);

        var refused = string.Format(PermissionRuleAdmin.NotHeldMessage, "Publish");
        Assert.Multiple(() =>
        {
            Assert.That(result.Applied, Is.EqualTo(1));
            Assert.That(result.Errors, Is.EqualTo(new[] { refused, string.Format(PermissionRuleAdmin.NotHeldMessage, "Delete") }));
            Assert.That(RulesOf("Writers").Select(r => r.Permission), Is.EqualTo(new[] { ContentPermissions.Delete }));
        });
    }

    [Test]
    public async Task SetCellsAsync_ARoleTheUserBelongsTo_OrEveryone_CannotBeWidened_ButMayBeNarrowed()
    {
        var result = await Admin().SetCellsAsync(Actor, "managers", PermissionRuleScope.Site,
            [Cell(ContentPermissions.Edit, PermissionEffect.Allow, PermissionTargetKind.Everything, null), Cell(ContentPermissions.View, PermissionEffect.Deny)]);
        var everyone = await Admin().SetCellsAsync(Actor, " everyone ", PermissionRuleScope.Site,
            [Cell(ContentPermissions.Edit, PermissionEffect.Allow)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Applied, Is.EqualTo(1));
            Assert.That(result.Errors, Is.EqualTo(new[] { string.Format(PermissionRuleAdmin.OwnRoleMessage, "Managers") }), "named as the role is stored");
            Assert.That(everyone.Errors, Is.EqualTo(new[] { string.Format(PermissionRuleAdmin.OwnRoleMessage, PermissionHolders.Everyone) }));
        });
    }

    [Test]
    public async Task SetCellsAsync_AReservedHolder_IsStoredByItsDeclaredName()
    {
        var result = await Admin().SetCellsAsync(Actor, " SIGNED-IN USERS ", PermissionRuleScope.Site,
            [Cell(ContentPermissions.Delete, PermissionEffect.Deny)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Applied, Is.EqualTo(1));
            Assert.That(RulesOf(PermissionHolders.SignedIn), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task SetCellsAsync_ASystemAdmin_MayGrantAnything_AtAnyScope()
    {
        Grants.IsSystemAdminAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<CancellationToken>()).Returns(true);
        Grants.IsTenantAdminAsync(Arg.Any<ClaimsPrincipal?>(), Tenant, Arg.Any<CancellationToken>()).Returns(true);
        var root = SystemAdmin();

        var global = await Admin().SetCellsAsync(root, "Admin", PermissionRuleScope.System,
            [Cell(ContentPermissions.All, PermissionEffect.Allow, PermissionTargetKind.Everything, null)]);
        var tenant = await Admin().SetCellsAsync(root, "Writers", PermissionRuleScope.Tenant, [Cell(ContentPermissions.Publish, PermissionEffect.Allow)]);

        Assert.Multiple(() =>
        {
            Assert.That((global.Applied, tenant.Applied), Is.EqualTo((1, 1)));
            Assert.That(Rules.Rules.Single(r => r.RoleName == "Admin").ScopeId, Is.Null);
            Assert.That(Rules.Rules.Single(r => r.RoleName == "Writers").ScopeId, Is.EqualTo(Tenant));
        });
    }

    [Test]
    public async Task SetCellsAsync_GrantingEverything_NeedsItOnEveryTypeAndComponent()
    {
        Rules.Rules.Add(Rule("Managers", ContentPermissions.View));
        Rules.Rules.Add(Rule("Managers", ContentPermissions.Edit));
        Rules.Rules.Add(Rule("Managers", ContentPermissions.View, PermissionTargetKind.Widget, "RichText", PermissionEffect.Deny));

        var result = await Admin().SetCellsAsync(Actor, "Writers", PermissionRuleScope.Site,
        [
            Cell(ContentPermissions.View, PermissionEffect.Allow, PermissionTargetKind.Everything, null),
            Cell(ContentPermissions.Edit, PermissionEffect.Allow, PermissionTargetKind.Everything, null),
            Cell("settings.manage", PermissionEffect.Allow, PermissionTargetKind.Everything, null),
            Cell(AccountsPermissions.ManageRoles, PermissionEffect.Allow, PermissionTargetKind.Everything, null),
            Cell(ContentPermissions.All, PermissionEffect.Allow, PermissionTargetKind.Everything, null),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Errors, Is.EqualTo(new[]
            {
                string.Format(PermissionRuleAdmin.NotHeldMessage, "View"),
                string.Format(PermissionRuleAdmin.NotHeldMessage, ManageSettings.DisplayName),
                string.Format(PermissionRuleAdmin.NotHeldMessage, PermissionRuleAdmin.AllPermissionsName),
            }));
            Assert.That(RulesOf("Writers").Select(r => r.Permission),
                Is.EqualTo(new[] { ContentPermissions.Edit, AccountsPermissions.ManageRoles }));
        });
    }

    [Test]
    public async Task SetCellsAsync_FieldAndComponentCells_AreCheckedOnTheirTarget()
    {
        Rules.Rules.Add(Rule("Managers", ContentPermissions.Edit, PermissionTargetKind.Widget, "RichText"));

        var result = await Admin().SetCellsAsync(Actor, "Writers", PermissionRuleScope.Site,
        [
            Cell(ContentPermissions.Edit, PermissionEffect.Allow, PermissionTargetKind.Field, "pages/title"),
            Cell(ContentPermissions.Edit, PermissionEffect.Allow, PermissionTargetKind.Field, "RichText/html"),
            Cell(ContentPermissions.Edit, PermissionEffect.Allow, PermissionTargetKind.PageType, "Standard"),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Applied, Is.EqualTo(2));
            Assert.That(result.Errors, Is.EqualTo(new[] { string.Format(PermissionRuleAdmin.NotHeldMessage, "Edit") }));
        });
    }

    [Test]
    public async Task SetCellsAsync_UnchangedCells_AreLeftAlone_AndDuplicatesBecomeOne()
    {
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Delete, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.View, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.View, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny));

        var result = await Admin().SetCellsAsync(Actor, "Writers", PermissionRuleScope.Site,
        [
            Cell(ContentPermissions.Delete, PermissionEffect.Deny),
            Cell(ContentPermissions.Publish, null),
            Cell(ContentPermissions.View, PermissionEffect.Deny),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Applied, Is.EqualTo(1));
            Assert.That(RulesOf("Writers").Count(r => r.Permission == ContentPermissions.View), Is.EqualTo(1));
            Assert.That(RulesOf("Writers"), Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task SetCellsAsync_BadCells_AndAFailedSave_AreReported()
    {
        Rules.FailAdds = "Disk full.";

        var result = await Admin().SetCellsAsync(Actor, "Writers", PermissionRuleScope.Site,
        [
            Cell(ContentPermissions.Edit, PermissionEffect.Deny, PermissionTargetKind.Item, null),
            Cell(" ", PermissionEffect.Deny),
            Cell(ContentPermissions.Edit, PermissionEffect.Deny, PermissionTargetKind.Everything, "pages"),
            Cell(ContentPermissions.Edit, PermissionEffect.Deny),
        ]);

        Assert.That(result.Errors, Is.EqualTo(new[]
        {
            PermissionRuleAdmin.NotACellMessage, PermissionRuleAdmin.NotACellMessage,
            "A rule on everything or on an item has no target key.", "Disk full.",
        }));
    }

    [Test]
    public async Task SetCellsAsync_IsRefusedWhole_WithoutManageRoles_ForAnUnknownRole_OrAScopeTheUserMayNotManage()
    {
        var change = new[] { Cell(ContentPermissions.Edit, PermissionEffect.Deny) };

        Assert.Multiple(async () =>
        {
            Assert.That((await Admin().SetCellsAsync(Member("Writers"), "Writers", PermissionRuleScope.Site, change)).Errors,
                Is.EqualTo(new[] { PermissionRuleAdmin.NotAllowedMessage }));
            Assert.That((await Admin().SetCellsAsync(Actor, " Ghosts ", PermissionRuleScope.Site, change)).Errors,
                Is.EqualTo(new[] { string.Format(PermissionRuleAdmin.UnknownRoleMessage, "Ghosts") }));
            Assert.That((await Admin().SetCellsAsync(Actor, "Writers", PermissionRuleScope.System, change)).Errors,
                Is.EqualTo(new[] { PermissionRuleAdmin.GlobalScopeMessage }));
            Assert.That((await Admin().SetCellsAsync(Actor, "Writers", PermissionRuleScope.Tenant, change)).Errors,
                Is.EqualTo(new[] { PermissionRuleAdmin.TenantScopeMessage }));
            Assert.That((await Admin(withContexts: false).SetCellsAsync(Actor, "Writers", PermissionRuleScope.Tenant, change)).Errors,
                Is.EqualTo(new[] { PermissionRuleAdmin.TenantScopeMessage }));
            Assert.That((await Admin(withContexts: false).SetCellsAsync(Actor, "Writers", PermissionRuleScope.Site, change)).Errors,
                Is.EqualTo(new[] { PermissionRuleAdmin.SiteScopeMessage }));
            Assert.That(RulesOf("Writers"), Is.Empty);
        });
        Assert.Multiple(() =>
        {
            Assert.That(() => Admin().SetCellsAsync(null!, "Writers", PermissionRuleScope.Site, change), Throws.ArgumentNullException);
            Assert.That(() => Admin().SetCellsAsync(Actor, " ", PermissionRuleScope.Site, change), Throws.ArgumentException);
            Assert.That(() => Admin().SetCellsAsync(Actor, "Writers", PermissionRuleScope.Site, null!), Throws.ArgumentNullException);
        });
    }

    // ─── Single rules ─────────────────────────────────────────────────────────

    [Test]
    public async Task AddRuleAsync_AddsAConditionalOrItemRule_InTheCurrentScope()
    {
        var conditional = await Admin().AddRuleAsync(Actor, new PermissionRuleDTO
        {
            RoleName = "Writers", Permission = ContentPermissions.Edit, TargetKind = PermissionTargetKind.ContentType,
            TargetKey = "pages", OwnContentOnly = true, Scope = PermissionRuleScope.Site,
        });
        var item = await Admin().AddRuleAsync(Actor, new PermissionRuleDTO
        {
            RoleName = "Writers", Permission = ContentPermissions.Edit, TargetKind = PermissionTargetKind.Item, NodeId = Page,
            Scope = PermissionRuleScope.Site, VersionState = ContentVersionState.Draft,
        });

        Assert.Multiple(() =>
        {
            Assert.That((conditional, item), Is.EqualTo(((true, (string?)null), (true, (string?)null))));
            Assert.That(RulesOf("Writers").Select(r => r.ScopeId), Is.EqualTo(new[] { (Guid?)Site, Site }));
        });
        await Items.Received().RequestForAsync(ContentPermissions.Edit, Page, ContentVersionState.Draft, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task AddRuleAsync_RefusesWhatTheUserMayNotDo()
    {
        Items.AllowsAsync(Actor, ContentPermissions.View, Parent, null, Arg.Any<CancellationToken>()).Returns(false);
        var unknownItem = Guid.NewGuid();

        Assert.Multiple(async () =>
        {
            Assert.That(await Admin().AddRuleAsync(Actor, new PermissionRuleDTO { RoleName = "Writers", Permission = " " }),
                Is.EqualTo((false, (string?)"A rule needs a permission key of at most 128 characters, without spaces.")));
            Assert.That(await Admin().AddRuleAsync(Actor, Rule("Writers", ContentPermissions.Edit, scope: PermissionRuleScope.System)),
                Is.EqualTo((false, (string?)PermissionRuleAdmin.GlobalScopeMessage)));
            Assert.That(await Admin().AddRuleAsync(Actor, ItemRule("Writers", ContentPermissions.Edit, Parent, PermissionEffect.Deny)),
                Is.EqualTo((false, (string?)PermissionRuleAdmin.ItemNotFoundMessage)));
            Assert.That(await Admin().AddRuleAsync(Actor, ItemRule("Writers", ContentPermissions.Edit, unknownItem)),
                Is.EqualTo((false, (string?)PermissionRuleAdmin.ItemNotFoundMessage)));
            Assert.That(await Admin().AddRuleAsync(Actor, Rule("Writers", ContentPermissions.Publish)),
                Is.EqualTo((false, (string?)string.Format(PermissionRuleAdmin.NotHeldMessage, "Publish"))));
            Assert.That(await Admin().AddRuleAsync(Actor, Rule("Writers", ContentPermissions.Publish, effect: PermissionEffect.Deny)),
                Is.EqualTo((true, (string?)null)));
        });
        Assert.Multiple(() =>
        {
            Assert.That(() => Admin().AddRuleAsync(null!, Rule("Writers", ContentPermissions.Edit)), Throws.ArgumentNullException);
            Assert.That(() => Admin().AddRuleAsync(Actor, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task RemoveRuleAsync_RemovesAllows_ButADenyOnlyWhenTheUserHoldsIt()
    {
        var allow = Rule("Writers", ContentPermissions.Publish, PermissionTargetKind.ContentType, "pages");
        var heldDeny = Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny);
        var deny = Rule("Writers", ContentPermissions.Publish, effect: PermissionEffect.Deny);
        var itemDeny = ItemRule("Writers", ContentPermissions.Edit, Page, PermissionEffect.Deny);
        Rules.Rules.AddRange([allow, heldDeny, deny, itemDeny]);

        Assert.Multiple(async () =>
        {
            Assert.That(await Admin().RemoveRuleAsync(Actor, allow.Id), Is.EqualTo((true, (string?)null)));
            Assert.That(await Admin().RemoveRuleAsync(Actor, heldDeny.Id), Is.EqualTo((true, (string?)null)));
            Assert.That(await Admin().RemoveRuleAsync(Actor, deny.Id),
                Is.EqualTo((false, (string?)string.Format(PermissionRuleAdmin.NotHeldMessage, "Publish"))));
            Assert.That(await Admin().RemoveRuleAsync(Actor, itemDeny.Id),
                Is.EqualTo((false, (string?)PermissionRuleAdmin.RuleNotFoundMessage)), "an item rule is removed through its item");
            Assert.That(await Admin().RemoveRuleAsync(Actor, itemDeny.Id, Page), Is.EqualTo((true, (string?)null)));
            Assert.That(RulesOf("Writers"), Is.EqualTo(new[] { deny }));
        });
    }

    [Test]
    public async Task RemoveRuleAsync_RefusesAnItemTheUserMayNotView_AndAScopeTheyMayNotManage()
    {
        var global = Rule("Writers", ContentPermissions.Edit, scope: PermissionRuleScope.System);
        Rules.Rules.Add(global);
        Items.AllowsAsync(Actor, ContentPermissions.View, Parent, null, Arg.Any<CancellationToken>()).Returns(false);

        Assert.Multiple(async () =>
        {
            Assert.That(await Admin().RemoveRuleAsync(Actor, Guid.NewGuid(), Parent), Is.EqualTo((false, (string?)PermissionRuleAdmin.ItemNotFoundMessage)));
            Assert.That(await Admin().RemoveRuleAsync(Actor, global.Id), Is.EqualTo((false, (string?)PermissionRuleAdmin.GlobalScopeMessage)));
            Assert.That(() => Admin().RemoveRuleAsync(null!, global.Id), Throws.ArgumentNullException);
        });
    }

    private static bool SameResult(PermissionChangeResult a, PermissionChangeResult b)
        => a.Applied == b.Applied && a.Errors.SequenceEqual(b.Errors);
}
