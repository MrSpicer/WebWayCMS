using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Accounts.Tests.Permissions;

/// <summary>Copying a role with the rules the user may grant, and explaining who may do what.</summary>
[TestFixture]
public class PermissionRuleAdminCopyExplainTests : PermissionRuleAdminFixture
{
    [Test]
    public async Task CopyRoleAsync_CreatesTheRole_WithTheRulesTheUserMayGrant()
    {
        var item = ItemRule("Writers", ContentPermissions.Edit, Page);
        var otherSite = ItemRule("Writers", ContentPermissions.Edit, Parent);
        Rules.SiteItems.Add(Page);
        Rules.Rules.AddRange(
        [
            Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages"),
            Rule("Writers", ContentPermissions.Delete, effect: PermissionEffect.Deny),
            Rule("Writers", ContentPermissions.Publish),
            Rule("Writers", ContentPermissions.View, scope: PermissionRuleScope.System, effect: PermissionEffect.Deny),
            item, otherSite,
        ]);

        var result = await Admin().CopyRoleAsync(Actor, " writers ", " Authors ");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(new PermissionCopyResult(true, null, 3, 2)));
            var copies = Rules.Rules.Where(r => r.RoleName == "Authors").ToList();
            Assert.That(copies.Select(r => (r.Permission, r.TargetKind, r.Effect)), Is.EqualTo(new[]
            {
                (ContentPermissions.Edit, PermissionTargetKind.ContentType, PermissionEffect.Allow),
                (ContentPermissions.Delete, PermissionTargetKind.Everything, PermissionEffect.Deny),
                (ContentPermissions.Edit, PermissionTargetKind.Item, PermissionEffect.Allow),
            }));
            Assert.That(copies.Select(r => r.Id), Has.None.EqualTo(Guid.Empty).And.None.EqualTo(item.Id));
        });
        await Users.Received(1).CreateRoleAsync(" Authors ", ActorId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CopyRoleAsync_LeavesOutTheRulesOfAnItemTheUserMayNotView()
    {
        Rules.SiteItems.Add(Page);
        Rules.Rules.Add(ItemRule("Writers", ContentPermissions.Edit, Page));
        Rules.Rules.Add(ItemRule("Writers", ContentPermissions.Delete, Page, PermissionEffect.Deny));
        Items.AllowsAsync(Actor, ContentPermissions.View, Page, null, Arg.Any<CancellationToken>()).Returns(false);

        var result = await Admin().CopyRoleAsync(Actor, "Writers", "Authors");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(new PermissionCopyResult(true, null, 0, 2)));
            Assert.That(Rules.Rules.Where(r => r.RoleName == "Authors"), Is.Empty);
        });
    }

    [Test]
    public async Task CopyRoleAsync_AnActorWithoutAUserId_CreatesTheRoleAsNobody()
    {
        var root = new ClaimsPrincipal(new ClaimsIdentity([new Claim(PermissionSubject.SystemAdminClaim, "true")], "Test"));

        Assert.That((await Admin().CopyRoleAsync(root, "Writers", "Authors")).Success, Is.True);
        await Users.Received(1).CreateRoleAsync("Authors", string.Empty, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CopyRoleAsync_ARuleThatFailsToSave_IsLeftOut()
    {
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Delete, effect: PermissionEffect.Deny));
        Rules.FailAdds = "Disk full.";

        Assert.That(await Admin().CopyRoleAsync(Actor, "Writers", "Authors"), Is.EqualTo(new PermissionCopyResult(true, null, 0, 1)));
    }

    [Test]
    public async Task CopyRoleAsync_IsRefused_WithoutManageRoles_ForAnUnknownOrReservedSource_OrWhenTheRoleIsNotCreated()
    {
        Users.CreateRoleAsync("Taken", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(UserAdminResult.Fail("That role exists."));

        Assert.Multiple(async () =>
        {
            Assert.That(await Admin().CopyRoleAsync(Member("Writers"), "Writers", "Authors"),
                Is.EqualTo(new PermissionCopyResult(false, PermissionRuleAdmin.NotAllowedMessage)));
            Assert.That(await Admin().CopyRoleAsync(Actor, "Ghosts", "Authors"),
                Is.EqualTo(new PermissionCopyResult(false, string.Format(PermissionRuleAdmin.UnknownRoleMessage, "Ghosts"))));
            Assert.That(await Admin().CopyRoleAsync(Actor, PermissionHolders.Everyone, "Authors"),
                Is.EqualTo(new PermissionCopyResult(false, string.Format(PermissionRuleAdmin.UnknownRoleMessage, PermissionHolders.Everyone))));
            Assert.That(await Admin().CopyRoleAsync(Actor, "Writers", "Taken"), Is.EqualTo(new PermissionCopyResult(false, "That role exists.")));
            Assert.That(await Admin().CopyRoleAsync(new ClaimsPrincipal(new ClaimsIdentity()), "Writers", "Authors"),
                Is.EqualTo(new PermissionCopyResult(false, PermissionRuleAdmin.NotAllowedMessage)));
        });
        await Users.Received(1).CreateRoleAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Multiple(() =>
        {
            Assert.That(() => Admin().CopyRoleAsync(null!, "Writers", "Authors"), Throws.ArgumentNullException);
            Assert.That(() => Admin().CopyRoleAsync(Actor, " ", "Authors"), Throws.ArgumentException);
        });
    }

    [Test]
    public async Task CopyRoleAsync_ANullNewName_IsLeftToTheRoleService()
    {
        Users.CreateRoleAsync("", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(UserAdminResult.Fail("A role needs a name."));

        Assert.That(await Admin().CopyRoleAsync(Actor, "Writers", null!), Is.EqualTo(new PermissionCopyResult(false, "A role needs a name.")));
    }

    // ─── Explain ──────────────────────────────────────────────────────────────

    [Test]
    public async Task ExplainAsync_ARole_NamesTheDecidingRule()
    {
        var deny = Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny);
        Rules.Rules.Add(deny);

        var explained = await Admin().ExplainAsync(Actor, new PermissionExplainSubject(" writers ", null),
            new PermissionRequest(ContentPermissions.Edit) { ContentType = "pages" });
        var reserved = await Admin().ExplainAsync(Actor, new PermissionExplainSubject(PermissionHolders.Everyone, "ignored@example.com"),
            new PermissionRequest(ContentPermissions.Edit));

        Assert.Multiple(() =>
        {
            Assert.That(explained.Decision, Is.EqualTo(new PermissionDecision(false, PermissionDecisionReason.Rule, deny)));
            Assert.That(explained.Rule, Is.EqualTo(deny));
            Assert.That((explained.RuleItem, explained.RuleOnParent, explained.ErrorMessage), Is.EqualTo(((ContentItemLabel?)null, false, (string?)null)));
            Assert.That(reserved.Decision!.Reason, Is.EqualTo(PermissionDecisionReason.NoRule));
            Assert.That(reserved.Rule, Is.Null);
        });
    }

    [Test]
    public async Task ExplainAsync_AUser_IsJudgedWithTheirRolesOnThisSite()
    {
        var bob = Guid.NewGuid();
        Users.FindIdByEmailAsync("bob@example.com", Arg.Any<CancellationToken>()).Returns(bob.ToString());
        Principals.FindAsync(bob, Arg.Any<CancellationToken>()).Returns(Member("Managers"));

        var explained = await Admin().ExplainAsync(Actor, new PermissionExplainSubject(" ", " bob@example.com "),
            new PermissionRequest(ContentPermissions.Edit) { ContentType = "pages" });

        Assert.That(explained.Decision!.Allowed, Is.True);
    }

    [Test]
    public async Task ExplainAsync_AnItemRule_NamesItsItem_WhenTheUserMayViewIt()
    {
        var onParent = ItemRule("Writers", ContentPermissions.View, Parent, PermissionEffect.Deny);
        Rules.Rules.Add(onParent);
        Items.LabelsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(Parent)), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContentItemLabel> { [Parent] = new("pages", "About") });
        var request = new PermissionRequest(ContentPermissions.View) { ContentType = "pages", NodeId = Page, Ancestors = [Parent] };
        var who = new PermissionExplainSubject("Writers", null);

        var named = await Admin().ExplainAsync(Actor, who, request);
        var onItself = await Admin().ExplainAsync(Actor, who, request with { NodeId = Parent, Ancestors = [] });
        Items.AllowsAsync(Actor, ContentPermissions.View, Parent, null, Arg.Any<CancellationToken>()).Returns(false);
        var hidden = await Admin().ExplainAsync(Actor, who, request);

        Assert.Multiple(() =>
        {
            Assert.That((named.RuleItem, named.RuleOnParent), Is.EqualTo((new ContentItemLabel("pages", "About"), true)));
            Assert.That(onItself.RuleOnParent, Is.False);
            Assert.That((hidden.RuleItem, hidden.Rule), Is.EqualTo(((ContentItemLabel?)null, onParent)));
        });
    }

    [Test]
    public async Task ExplainAsync_AnItemWithoutALabel_IsNamedByNothing()
    {
        Rules.Rules.Add(ItemRule("Writers", ContentPermissions.View, Page));
        Items.LabelsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, ContentItemLabel>());

        var explained = await Admin().ExplainAsync(Actor, new PermissionExplainSubject("Writers", null),
            new PermissionRequest(ContentPermissions.View) { NodeId = Page });

        Assert.That((explained.Decision!.Allowed, explained.RuleItem), Is.EqualTo((true, (ContentItemLabel?)null)));
    }

    [Test]
    public async Task ExplainAsync_WhoCannotBeFound_IsAnError()
    {
        var request = new PermissionRequest(ContentPermissions.View);
        Users.FindIdByEmailAsync("gone@example.com", Arg.Any<CancellationToken>()).Returns(Guid.NewGuid().ToString());
        Users.FindIdByEmailAsync("odd@example.com", Arg.Any<CancellationToken>()).Returns("not-a-guid");

        Assert.Multiple(async () =>
        {
            Assert.That((await Admin().ExplainAsync(Member("Writers"), new("Writers", null), request)).ErrorMessage,
                Is.EqualTo(PermissionRuleAdmin.NotAllowedMessage));
            Assert.That((await Admin().ExplainAsync(Actor, new(" Ghosts ", null), request)).ErrorMessage,
                Is.EqualTo(string.Format(PermissionRuleAdmin.UnknownRoleMessage, "Ghosts")));
            Assert.That((await Admin().ExplainAsync(Actor, new(null, "nobody@example.com"), request)).ErrorMessage,
                Is.EqualTo(string.Format(PermissionRuleAdmin.UnknownUserMessage, "nobody@example.com")));
            Assert.That((await Admin().ExplainAsync(Actor, new(null, "gone@example.com"), request)).ErrorMessage,
                Is.EqualTo(string.Format(PermissionRuleAdmin.UserCannotSignInMessage, "gone@example.com")));
            Assert.That((await Admin().ExplainAsync(Actor, new(null, "odd@example.com"), request)).ErrorMessage,
                Is.EqualTo(string.Format(PermissionRuleAdmin.UserCannotSignInMessage, "odd@example.com")));
            var none = await Admin().ExplainAsync(Actor, new(null, " "), request);
            Assert.That((none.ErrorMessage, none.Decision, none.Rule), Is.EqualTo((PermissionRuleAdmin.ExplainWhoMessage, (PermissionDecision?)null, (PermissionRuleDTO?)null)));
        });
        Assert.Multiple(() =>
        {
            Assert.That(() => Admin().ExplainAsync(null!, new("Writers", null), request), Throws.ArgumentNullException);
            Assert.That(() => Admin().ExplainAsync(Actor, null!, request), Throws.ArgumentNullException);
            Assert.That(() => Admin().ExplainAsync(Actor, new("Writers", null), null!), Throws.ArgumentNullException);
        });
    }
}
