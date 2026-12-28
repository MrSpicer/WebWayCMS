using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Accounts.Tests.Permissions;

/// <summary>An item's rules as a grid of roles and permissions (<see cref="PermissionRuleAdmin.GetItemGridAsync"/>), and changing its cells.</summary>
[TestFixture]
public class PermissionRuleAdminItemGridTests : PermissionRuleAdminFixture
{
    private static readonly ItemPermissionColumn View = new(ContentPermissions.View, "View", State: ContentVersionState.Published);
    private static readonly ItemPermissionColumn Edit = new(ContentPermissions.Edit, "Edit");

    private static PermissionRuleDTO CellRule(string role, string permission, Guid node, PermissionEffect effect = PermissionEffect.Allow)
        => ItemRule(role, permission, node, effect) with { Coverage = PermissionItemCoverage.ItemAndDescendants };

    private static PermissionMatrixCell Cell(ItemPermissionGrid? grid, string role, string permission)
        => grid!.Rows.Single(r => r.RoleName == role).Cells.Single(c => c.Permission == permission);

    private List<PermissionRuleDTO> OnPage() => Rules.Rules.Where(r => r.NodeId == Page).ToList();

    [Test]
    public async Task GetItemGridAsync_HasARowPerRole_ThenTheReservedHolders_WithTheirOwnAndInheritedResult()
    {
        Rules.Rules.AddRange(
        [
            CellRule("Writers", ContentPermissions.Edit, Page, PermissionEffect.Deny),
            CellRule("Writers", ContentPermissions.Edit, Parent),
            CellRule(PermissionHolders.Everyone, ContentPermissions.View, Page, PermissionEffect.Deny),
        ]);

        var grid = await Admin().GetItemGridAsync(Actor, Page, [View, Edit]);

        Assert.Multiple(() =>
        {
            Assert.That(grid!.Rows.Select(r => r.RoleName),
                Is.EqualTo(new[] { "Admin", "Editor", "Managers", "Writers", PermissionHolders.SignedIn, PermissionHolders.Everyone }));
            Assert.That(grid.Columns, Is.EqualTo(new[] { View, Edit }));
            Assert.That(Cell(grid, "Writers", ContentPermissions.Edit),
                Is.EqualTo(new PermissionMatrixCell(ContentPermissions.Edit, PermissionEffect.Deny, true)), "the parent's rule is inherited");
            Assert.That(Cell(grid, "Managers", ContentPermissions.Edit),
                Is.EqualTo(new PermissionMatrixCell(ContentPermissions.Edit, null, true)), "the content type's rule is inherited");
            Assert.That(Cell(grid, "Editor", ContentPermissions.Edit).InheritedAllowed, Is.False);
            Assert.That(Cell(grid, PermissionHolders.Everyone, ContentPermissions.View),
                Is.EqualTo(new PermissionMatrixCell(ContentPermissions.View, PermissionEffect.Deny, true)), "published content is public");
            Assert.That(Cell(grid, "Editor", ContentPermissions.View),
                Is.EqualTo(new PermissionMatrixCell(ContentPermissions.View, null, false)), "Everyone's rule on the item reaches a role without one");
            Assert.That(grid.OtherRules, Is.Zero, "a parent's rules are not the item's");
        });
    }

    [Test]
    public async Task GetItemGridAsync_CountsTheRulesNoCellShows()
    {
        var rule = CellRule("Writers", ContentPermissions.Edit, Page);
        Rules.Rules.AddRange(
        [
            rule,
            rule with { Id = Guid.NewGuid(), Culture = "fr" },
            rule with { Id = Guid.NewGuid(), Coverage = PermissionItemCoverage.Item },
            rule with { Id = Guid.NewGuid(), Scope = PermissionRuleScope.Tenant, ScopeId = Tenant },
            rule with { Id = Guid.NewGuid(), ScopeId = Guid.NewGuid() },
            rule with { Id = Guid.NewGuid(), Permission = ContentPermissions.Purge },
            rule with { Id = Guid.NewGuid(), RoleName = "Gone" },
        ]);

        var grid = await Admin().GetItemGridAsync(Actor, Page, [Edit]);

        Assert.Multiple(() =>
        {
            Assert.That(Cell(grid, "Writers", ContentPermissions.Edit).Effect, Is.EqualTo(PermissionEffect.Allow));
            Assert.That(grid!.OtherRules, Is.EqualTo(6));
        });
    }

    [Test]
    public async Task GetItemGridAsync_AChildColumn_IsAskedForANewItemInsideTheItem()
    {
        Rules.Rules.AddRange(
        [
            Rule("Editor", ContentPermissions.Create, PermissionTargetKind.ContentType, "contentzoneitems"),
            Rule("Admin", ContentPermissions.Create, PermissionTargetKind.ContentType, "pages"),
            CellRule("Writers", ContentPermissions.Create, Parent),
            CellRule("Managers", ContentPermissions.Create, Page) with { Coverage = PermissionItemCoverage.Item },
        ]);

        var grid = await Admin().GetItemGridAsync(Actor, Page, [new(ContentPermissions.Create, "Add widgets", "contentzoneitems")]);

        Assert.Multiple(() =>
        {
            Assert.That(Cell(grid, "Editor", ContentPermissions.Create).InheritedAllowed, Is.True, "by the child's type");
            Assert.That(Cell(grid, "Admin", ContentPermissions.Create).InheritedAllowed, Is.False, "not by the item's own type");
            Assert.That(Cell(grid, "Writers", ContentPermissions.Create).InheritedAllowed, Is.True, "by a rule on the item's parent");
            Assert.That(Cell(grid, "Managers", ContentPermissions.Create).InheritedAllowed, Is.False, "a rule on the item only covers no child");
        });
    }

    [Test]
    public async Task GetItemGridAsync_IsNull_WithoutManageRoles_ForAnItemTheUserMayNotView_OrAnUnknownOne()
    {
        var hidden = Guid.NewGuid();
        Items.AllowsAsync(Actor, ContentPermissions.View, hidden, null, Arg.Any<CancellationToken>()).Returns(false);

        Assert.Multiple(async () =>
        {
            Assert.That(await Admin().GetItemGridAsync(Member("Writers"), Page, [Edit]), Is.Null);
            Assert.That(await Admin().GetItemGridAsync(Actor, hidden, [Edit]), Is.Null);
            Assert.That(await Admin().GetItemGridAsync(Actor, Guid.NewGuid(), [Edit]), Is.Null);
            Assert.That(() => Admin().GetItemGridAsync(null!, Page, [Edit]), Throws.ArgumentNullException);
            Assert.That(() => Admin().GetItemGridAsync(Actor, Page, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task SetItemCellsAsync_AllowDenyAndInherit_AreStoredAsSiteRulesOnTheItemAndBelow()
    {
        Rules.Rules.AddRange(
        [
            CellRule("Writers", ContentPermissions.Edit, Page, PermissionEffect.Deny),
            CellRule("Editor", ContentPermissions.View, Page),
        ]);

        var result = await Admin().SetItemCellsAsync(Actor, Page,
        [
            new("Writers", ContentPermissions.Edit, PermissionEffect.Allow),
            new("writers", " content.publish ", PermissionEffect.Deny),
            new("Editor", ContentPermissions.View, null),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That((result.Applied, result.Errors.Count), Is.EqualTo((3, 0)));
            Assert.That(OnPage().Select(r => (r.RoleName, r.Permission, r.Effect)), Is.EquivalentTo(new[]
            {
                ("Writers", ContentPermissions.Edit, PermissionEffect.Allow),
                ("Writers", ContentPermissions.Publish, PermissionEffect.Deny),
            }));
            Assert.That(OnPage(), Has.All.Matches<PermissionRuleDTO>(r => r.Scope == PermissionRuleScope.Site && r.ScopeId == Site
                && r.TargetKind == PermissionTargetKind.Item && r.Coverage == PermissionItemCoverage.ItemAndDescendants));
        });
    }

    [Test]
    public async Task SetItemCellsAsync_AnUnchangedCell_IsLeftAlone_AndARuleThatSaysOtherwiseGoes()
    {
        var kept = CellRule("Writers", ContentPermissions.View, Page, PermissionEffect.Deny);
        var other = CellRule("Writers", ContentPermissions.Edit, Page) with { Coverage = PermissionItemCoverage.Item };
        Rules.Rules.AddRange(
        [
            kept, other,
            CellRule("Editor", ContentPermissions.Edit, Page, PermissionEffect.Deny),
            CellRule("Editor", ContentPermissions.Edit, Page),
        ]);

        var result = await Admin().SetItemCellsAsync(Actor, Page,
        [
            new("Writers", ContentPermissions.View, PermissionEffect.Deny),
            new("Writers", ContentPermissions.Edit, null),
            new("Editor", ContentPermissions.Edit, PermissionEffect.Deny),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Applied, Is.EqualTo(1));
            Assert.That(OnPage(), Does.Contain(kept).And.Contain(other));
            Assert.That(OnPage().Where(r => r.RoleName == "Editor").Select(r => r.Effect), Is.EqualTo(new[] { PermissionEffect.Deny }));
        });
    }

    [Test]
    public async Task SetItemCellsAsync_EachRefusalIsToldOnce_AndTheRestIsSaved()
    {
        Rules.Rules.Add(CellRule("Writers", ContentPermissions.Delete, Page, PermissionEffect.Deny));

        var result = await Admin().SetItemCellsAsync(Actor, Page,
        [
            new("Writers", ContentPermissions.Publish, PermissionEffect.Allow),
            new("Editor", ContentPermissions.Publish, PermissionEffect.Allow),
            new("Writers", ContentPermissions.Delete, null),
            new("Managers", ContentPermissions.Edit, PermissionEffect.Allow),
            new("Nobody", ContentPermissions.Edit, PermissionEffect.Deny),
            new("Writers", ContentPermissions.Edit, PermissionEffect.Allow),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Applied, Is.EqualTo(1));
            Assert.That(result.Errors, Is.EqualTo(new[]
            {
                string.Format(PermissionRuleAdmin.NotHeldMessage, "Publish"),
                string.Format(PermissionRuleAdmin.NotHeldMessage, "Delete"),
                string.Format(PermissionRuleAdmin.OwnRoleMessage, "Managers"),
                string.Format(PermissionRuleAdmin.UnknownRoleMessage, "Nobody"),
            }));
            Assert.That(OnPage(), Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task SetItemCellsAsync_IsRefused_WithoutManageRoles_OrForAnItemTheUserMayNotView()
    {
        var hidden = Guid.NewGuid();
        Items.AllowsAsync(Actor, ContentPermissions.View, hidden, null, Arg.Any<CancellationToken>()).Returns(false);
        ItemPermissionCellChange[] deny = [new("Writers", ContentPermissions.View, PermissionEffect.Deny)];

        Assert.Multiple(async () =>
        {
            Assert.That((await Admin().SetItemCellsAsync(Member("Writers"), Page, deny)).Errors, Is.EqualTo(new[] { PermissionRuleAdmin.NotAllowedMessage }));
            Assert.That((await Admin().SetItemCellsAsync(Actor, hidden, deny)).Errors, Is.EqualTo(new[] { PermissionRuleAdmin.ItemNotFoundMessage }));
            Assert.That(() => Admin().SetItemCellsAsync(null!, Page, deny), Throws.ArgumentNullException);
            Assert.That(() => Admin().SetItemCellsAsync(Actor, Page, null!), Throws.ArgumentNullException);
            Assert.That(OnPage(), Is.Empty);
        });
    }
}
