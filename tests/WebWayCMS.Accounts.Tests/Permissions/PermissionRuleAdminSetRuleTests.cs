using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tests.Permissions;

/// <summary>Setting a rule adds it, or changes the effect of the rule that says the same, checked as the screens check it.</summary>
[TestFixture]
public class PermissionRuleAdminSetRuleTests : PermissionRuleAdminFixture
{
    private List<PermissionRuleDTO> RulesOf(string role) => Rules.Rules.Where(r => r.RoleName == role).ToList();

    private static PermissionRuleDTO Unsaved(PermissionRuleDTO rule) => rule with { Id = Guid.Empty, ScopeId = null };

    [Test]
    public async Task SetRuleAsync_ANewRule_IsAdded_InTheCurrentScope()
    {
        var (success, error, stored) = await Admin().SetRuleAsync(Actor,
            Unsaved(Rule("writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages")));

        Assert.Multiple(() =>
        {
            Assert.That((success, error), Is.EqualTo((true, (string?)null)));
            Assert.That(stored!.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(stored.RoleName, Is.EqualTo("Writers"), "stored as the role is stored");
            Assert.That(RulesOf("Writers").Single(), Is.EqualTo(stored));
            Assert.That(stored.ScopeId, Is.EqualTo(Site));
        });
    }

    [Test]
    public async Task SetRuleAsync_TheSameRule_ChangesNothing()
    {
        var existing = Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages");
        Rules.Rules.Add(existing);

        var (success, _, stored) = await Admin().SetRuleAsync(Actor, Unsaved(existing) with { TargetKey = "PAGES" });

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.True);
            Assert.That(stored, Is.SameAs(existing));
            Assert.That(RulesOf("Writers"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task SetRuleAsync_AnotherEffect_ReplacesTheRule_KeepingItsId()
    {
        var allow = Rule("Writers", ContentPermissions.Publish, PermissionTargetKind.ContentType, "pages");
        var heldDeny = Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny);
        Rules.Rules.AddRange([allow, heldDeny]);

        var toDeny = await Admin().SetRuleAsync(Actor, Unsaved(allow) with { Effect = PermissionEffect.Deny });
        var toAllow = await Admin().SetRuleAsync(Actor, Unsaved(heldDeny) with { Effect = PermissionEffect.Allow });

        Assert.Multiple(() =>
        {
            Assert.That(toDeny.Rule!.Id, Is.EqualTo(allow.Id));
            Assert.That(toAllow.Rule!.Id, Is.EqualTo(heldDeny.Id));
            Assert.That(RulesOf("Writers").Select(r => (r.Permission, r.Effect)), Is.EquivalentTo(new[]
            {
                (ContentPermissions.Publish, PermissionEffect.Deny), (ContentPermissions.Edit, PermissionEffect.Allow),
            }));
        });
    }

    [Test]
    public async Task SetRuleAsync_AGlobalRule_ByASystemAdmin_IsReplacedToo()
    {
        Grants.IsSystemAdminAsync(Arg.Any<System.Security.Claims.ClaimsPrincipal?>(), Arg.Any<CancellationToken>()).Returns(true);
        var global = Rule("Writers", ContentPermissions.Delete, scope: PermissionRuleScope.System);
        Rules.Rules.Add(global);

        var (success, _, stored) = await Admin().SetRuleAsync(SystemAdmin(), global with { Effect = PermissionEffect.Deny });

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.True);
            Assert.That(stored!.Id, Is.EqualTo(global.Id));
            Assert.That(RulesOf("Writers").Single().Effect, Is.EqualTo(PermissionEffect.Deny));
        });
    }

    [Test]
    public async Task SetRuleAsync_AnAllowOverADenyTheUserDoesNotHold_IsRefused_AndTheDenyStays()
    {
        var deny = Rule("Writers", ContentPermissions.Publish, effect: PermissionEffect.Deny);
        Rules.Rules.Add(deny);

        var result = await Admin().SetRuleAsync(Actor, Unsaved(deny) with { Effect = PermissionEffect.Allow });

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((false, (string?)string.Format(PermissionRuleAdmin.NotHeldMessage, "Publish"), (PermissionRuleDTO?)null)));
            Assert.That(RulesOf("Writers").Single(), Is.EqualTo(deny));
        });
    }

    [Test]
    public async Task SetRuleAsync_ARuleThatDiffersInAnything_ButTheEffect_IsAnotherRule()
    {
        var target = Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny)
            with { OwnContentOnly = true, Culture = "fr", Segment = "vip", VersionState = ContentVersionState.Draft };
        Rules.Rules.AddRange(
        [
            target with { Id = Guid.NewGuid(), RoleName = "Managers" },
            target with { Id = Guid.NewGuid(), Permission = ContentPermissions.Publish },
            target with { Id = Guid.NewGuid(), TargetKind = PermissionTargetKind.Widget },
            target with { Id = Guid.NewGuid(), TargetKey = "faqs" },
            target with { Id = Guid.NewGuid(), Scope = PermissionRuleScope.Tenant, ScopeId = Tenant },
            target with { Id = Guid.NewGuid(), ScopeId = Guid.NewGuid() },
            target with { Id = Guid.NewGuid(), OwnContentOnly = false },
            target with { Id = Guid.NewGuid(), Culture = "es" },
            target with { Id = Guid.NewGuid(), Segment = "VIP" },
            target with { Id = Guid.NewGuid(), VersionState = ContentVersionState.Published },
            target with { Id = Guid.NewGuid(), VersionState = null },
        ]);
        var before = Rules.Rules.Count;
        var itemRule = ItemRule("Writers", ContentPermissions.Edit, Page, PermissionEffect.Deny);
        Rules.Rules.Add(itemRule with { Coverage = PermissionItemCoverage.Item });

        var role = await Admin().SetRuleAsync(Actor, Unsaved(target));
        var item = await Admin().SetRuleAsync(Actor, Unsaved(itemRule));

        Assert.Multiple(() =>
        {
            Assert.That((role.Success, item.Success), Is.EqualTo((true, true)));
            Assert.That(Rules.Rules, Has.Count.EqualTo(before + 3), "a new role rule and a new item rule beside the other coverage");
        });
    }

    [Test]
    public async Task SetRuleAsync_RefusesWhatTheUserMayNotDo_OrTheStoreRefuses()
    {
        Items.AllowsAsync(Actor, ContentPermissions.View, Parent, null, Arg.Any<CancellationToken>()).Returns(false);
        var allow = Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages");
        Rules.Rules.Add(allow);

        Assert.Multiple(async () =>
        {
            Assert.That((await Admin().SetRuleAsync(Actor, new PermissionRuleDTO { RoleName = "Writers", Permission = " " })).ErrorMessage,
                Is.EqualTo("A rule needs a permission key of at most 128 characters, without spaces."));
            Assert.That((await Admin().SetRuleAsync(Actor, Rule("Writers", ContentPermissions.Edit, scope: PermissionRuleScope.System))).ErrorMessage,
                Is.EqualTo(PermissionRuleAdmin.GlobalScopeMessage));
            Assert.That((await Admin().SetRuleAsync(Actor, ItemRule("Writers", ContentPermissions.Edit, Parent))).ErrorMessage,
                Is.EqualTo(PermissionRuleAdmin.ItemNotFoundMessage));
        });

        Rules.FailRemoves = "remove failed";
        var removal = await Admin().SetRuleAsync(Actor, Unsaved(allow) with { Effect = PermissionEffect.Deny });
        Rules.FailRemoves = null;
        Rules.FailAdds = "add failed";
        var addition = await Admin().SetRuleAsync(Actor, Rule("Writers", ContentPermissions.Delete, effect: PermissionEffect.Deny));

        Assert.Multiple(() =>
        {
            Assert.That(removal, Is.EqualTo((false, (string?)"remove failed", (PermissionRuleDTO?)null)));
            Assert.That(addition, Is.EqualTo((false, (string?)"add failed", (PermissionRuleDTO?)null)));
            Assert.That(() => Admin().SetRuleAsync(null!, allow), Throws.ArgumentNullException);
            Assert.That(() => Admin().SetRuleAsync(Actor, null!), Throws.ArgumentNullException);
        });
    }
}
