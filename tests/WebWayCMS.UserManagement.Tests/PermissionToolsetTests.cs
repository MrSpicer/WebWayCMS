using System.Security.Claims;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts;
using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Tests.Shared;

namespace WebWayCMS.Mcp.Tests;

/// <summary>The permission rule tools: they need roles.manage and do what the permission screens do.</summary>
[TestFixture]
public class PermissionToolsetTests
{
    private static readonly Guid Page = Guid.NewGuid();
    private static readonly Guid Hidden = Guid.NewGuid();

    private IPermissionRuleAdmin _admin = null!;
    private IPermissionRuleService _rules = null!;
    private IPermissionCatalogue _catalogue = null!;
    private IItemPermissions _items = null!;
    private IUserAdminService _users = null!;
    private PermissionToolset _tools = null!;

    private static PermissionRuleDTO Rule(string role, string permission, Guid? node = null) => new()
    {
        Id = Guid.NewGuid(), RoleName = role, Permission = permission, Effect = PermissionEffect.Allow,
        Scope = PermissionRuleScope.Site, ScopeId = Guid.NewGuid(),
        TargetKind = node == null ? PermissionTargetKind.Everything : PermissionTargetKind.Item, NodeId = node,
    };

    [SetUp]
    public void SetUp()
    {
        _admin = Substitute.For<IPermissionRuleAdmin>();
        _rules = Substitute.For<IPermissionRuleService>();
        _rules.ListRoleRulesAsync(Arg.Any<CancellationToken>()).Returns([]);
        _rules.ListItemRulesOfRoleAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([]);
        _catalogue = Substitute.For<IPermissionCatalogue>();
        _items = Substitute.For<IItemPermissions>();
        _items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Arg.Any<Guid>(), null, Arg.Any<CancellationToken>())
            .Returns(c => c.ArgAt<Guid>(2) != Hidden);
        _users = Substitute.For<IUserAdminService>();
        _users.ListRolesAsync(Arg.Any<CancellationToken>()).Returns([new RoleSummary("Editor", 0, true), new RoleSummary("Writers", 0, false)]);
        _tools = new PermissionToolset(_admin, _rules, _catalogue, _items, _users, TestCaller.Admin, new RolePermissions());
    }

    [Test]
    public void EveryTool_NeedsManageRoles()
    {
        var tools = new PermissionToolset(_admin, _rules, _catalogue, _items, _users, TestCaller.Editor, new RolePermissions());
        var message = $"This action requires the '{AccountsPermissions.ManageRoles}' permission.";

        Assert.Multiple(() =>
        {
            Assert.That(() => tools.ListPermissions(), Throws.InstanceOf<McpException>().With.Message.EqualTo(message));
            Assert.That(() => tools.ListPermissionRules("Editor"), Throws.InstanceOf<McpException>());
            Assert.That(() => tools.SetPermissionRule("Editor", "content.view", "allow"), Throws.InstanceOf<McpException>());
            Assert.That(() => tools.RemovePermissionRule(Guid.NewGuid()), Throws.InstanceOf<McpException>());
            Assert.That(() => tools.ExplainPermission("content.view", "Editor"), Throws.InstanceOf<McpException>());
            Assert.That(() => new PermissionToolset(_admin, _rules, _catalogue, _items, _users, TestCaller.Admin)
                .ListPermissions(), Throws.InstanceOf<McpException>(), "without the permission service nothing is allowed");
        });
    }

    [Test]
    public void Constructor_NullDependency_Throws()
    {
        var caller = TestCaller.Admin;
        Assert.Multiple(() =>
        {
            Assert.That(() => new PermissionToolset(null!, _rules, _catalogue, _items, _users, caller), Throws.ArgumentNullException);
            Assert.That(() => new PermissionToolset(_admin, null!, _catalogue, _items, _users, caller), Throws.ArgumentNullException);
            Assert.That(() => new PermissionToolset(_admin, _rules, null!, _items, _users, caller), Throws.ArgumentNullException);
            Assert.That(() => new PermissionToolset(_admin, _rules, _catalogue, null!, _users, caller), Throws.ArgumentNullException);
            Assert.That(() => new PermissionToolset(_admin, _rules, _catalogue, _items, null!, caller), Throws.ArgumentNullException);
            Assert.That(() => new PermissionToolset(_admin, _rules, _catalogue, _items, _users, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ListPermissions_ListsThePermissionsAndTheTargets()
    {
        _catalogue.Permissions.Returns(
        [
            new PermissionDefinition(ContentPermissions.View, "View", PermissionKind.ContentAction, "Kernel"),
            new PermissionDefinition("logs.view", "View logs", PermissionKind.Named, "Logging"),
        ]);
        _catalogue.GetTargetsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new PermissionTarget(PermissionTargetKind.Everything, null, "Everything"),
            new PermissionTarget(PermissionTargetKind.Field, "faqs/question", "Question", "faqs"),
        ]);

        var result = await _tools.ListPermissions();

        Assert.Multiple(() =>
        {
            Assert.That(result.Permissions, Is.EqualTo(new[]
            {
                new McpPermissionInfo(ContentPermissions.View, "View", "content action", "Kernel"),
                new McpPermissionInfo("logs.view", "View logs", "named", "Logging"),
            }));
            Assert.That(result.Targets, Is.EqualTo(new[]
            {
                new McpPermissionTarget("everything", null, "Everything", null),
                new McpPermissionTarget("field", "faqs/question", "Question", "faqs"),
            }));
        });
    }

    [Test]
    public async Task ListPermissionRules_OfARole_HasItsRoleRules_AndItsRulesOnItemsTheCallerMayView()
    {
        var own = Rule("Writers", ContentPermissions.Edit);
        var onPage = Rule("Writers", ContentPermissions.View, Page);
        var onPageToo = Rule("Writers", ContentPermissions.Edit, Page);
        _rules.ListRoleRulesAsync(Arg.Any<CancellationToken>()).Returns([own, Rule("Editor", ContentPermissions.Edit)]);
        _rules.ListItemRulesOfRoleAsync("Writers", Arg.Any<CancellationToken>())
            .Returns([onPage, Rule("Writers", ContentPermissions.View, Hidden), onPageToo]);

        var listed = await _tools.ListPermissionRules(role: " writers ");
        var reserved = await _tools.ListPermissionRules(role: PermissionHolders.Everyone);

        Assert.Multiple(() =>
        {
            Assert.That(listed.Select(r => r.Id), Is.EqualTo(new[] { own.Id, onPage.Id, onPageToo.Id }));
            Assert.That(reserved, Is.Empty);
        });
        await _items.Received(1).AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Page, null, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ListPermissionRules_OfAnItem_NeedsAView_AndOneOfRoleOrItem()
    {
        var onPage = Rule("Writers", ContentPermissions.View, Page);
        _rules.ListItemRulesAsync(Page, Arg.Any<CancellationToken>()).Returns([onPage]);

        Assert.Multiple(async () =>
        {
            Assert.That((await _tools.ListPermissionRules(nodeId: Page)).Single(), Is.EqualTo(McpPermissionRule.From(onPage)));
            Assert.That(() => _tools.ListPermissionRules(nodeId: Hidden),
                Throws.InstanceOf<McpException>().With.Message.EqualTo($"No item found with id '{Hidden}'."));
            Assert.That(() => _tools.ListPermissionRules(),
                Throws.InstanceOf<McpException>().With.Message.EqualTo(PermissionToolset.RoleOrItemMessage));
            Assert.That(() => _tools.ListPermissionRules("Writers", Page), Throws.InstanceOf<McpException>());
            Assert.That(() => _tools.ListPermissionRules("Nobody"),
                Throws.InstanceOf<McpException>().With.Message.EqualTo(string.Format(PermissionRuleAdmin.UnknownRoleMessage, "Nobody")));
        });
    }

    [Test]
    public async Task SetPermissionRule_PassesTheRule_AndReturnsItAsStored()
    {
        PermissionRuleDTO? asked = null;
        _admin.SetRuleAsync(Arg.Any<ClaimsPrincipal>(), Arg.Do<PermissionRuleDTO>(r => asked = r), Arg.Any<CancellationToken>())
            .Returns(c => (true, (string?)null, (PermissionRuleDTO?)(c.Arg<PermissionRuleDTO>() with { Id = Page })));

        var stored = await _tools.SetPermissionRule("Writers", " content.edit ", "Deny", "contenttype", " faqs ", scope: "tenant",
            ownContentOnly: true, culture: " fr ", segment: " ", versionState: "inreview");

        Assert.Multiple(() =>
        {
            Assert.That(asked, Is.EqualTo(new PermissionRuleDTO
            {
                RoleName = "Writers", Permission = ContentPermissions.Edit, Effect = PermissionEffect.Deny, Scope = PermissionRuleScope.Tenant,
                TargetKind = PermissionTargetKind.ContentType, TargetKey = "faqs", OwnContentOnly = true, Culture = "fr",
                VersionState = ContentVersionState.InReview,
            }));
            Assert.That(stored, Is.EqualTo(new McpPermissionRule(Page, "Writers", ContentPermissions.Edit, "deny", "tenant", "contenttype",
                "faqs", null, null, true, "fr", null, "InReview")));
        });
    }

    [Test]
    public async Task SetPermissionRule_OnAnItem_IsASiteRuleOnThatItem()
    {
        PermissionRuleDTO? asked = null;
        _admin.SetRuleAsync(Arg.Any<ClaimsPrincipal>(), Arg.Do<PermissionRuleDTO>(r => asked = r), Arg.Any<CancellationToken>())
            .Returns(c => (true, (string?)null, (PermissionRuleDTO?)c.Arg<PermissionRuleDTO>()));

        var stored = await _tools.SetPermissionRule(null!, "content.view", "allow", "widget", "RichText", Page, "descendants", "global");
        await _tools.SetPermissionRule("Writers", null!, "allow", nodeId: Page, coverage: "item");
        var defaults = asked;
        await _tools.SetPermissionRule("Writers", "content.view", "allow", nodeId: Page);

        Assert.Multiple(() =>
        {
            Assert.That((stored.Target, stored.TargetKey, stored.NodeId, stored.Coverage, stored.Scope, stored.Role),
                Is.EqualTo(("item", (string?)null, (Guid?)Page, (string?)"descendants", "site", "")));
            Assert.That((defaults!.Permission, defaults.Coverage), Is.EqualTo((string.Empty, PermissionItemCoverage.Item)));
            Assert.That(asked!.Coverage, Is.EqualTo(PermissionItemCoverage.ItemAndDescendants));
        });
    }

    [TestCase("maybe", "everything", "site", null, null, "Unknown effect 'maybe': use allow or deny.")]
    [TestCase(null, "everything", "site", null, null, "Unknown effect '': use allow or deny.")]
    [TestCase("allow", "planet", "site", null, null, "Unknown target 'planet': use everything, contenttype, field, widget or pagetype (or give a nodeId).")]
    [TestCase("allow", "everything", "planet", null, null, "Unknown scope 'planet': use site, tenant or global.")]
    [TestCase("allow", "everything", "site", "Gone", null, "Unknown version state 'Gone': use Draft, InReview, Approved or Published.")]
    [TestCase("allow", "everything", "site", "1", null, "Unknown version state '1': use Draft, InReview, Approved or Published.")]
    [TestCase("allow", "everything", "site", null, "all", "Unknown coverage 'all': use itemanddescendants, item or descendants.")]
    public void SetPermissionRule_AnUnknownName_IsRefused(string? effect, string target, string scope, string? state, string? coverage, string message)
        => Assert.That(() => _tools.SetPermissionRule("Writers", "content.view", effect!, target, scope: scope, versionState: state,
                nodeId: coverage == null ? null : Page, coverage: coverage),
            Throws.InstanceOf<McpException>().With.Message.EqualTo(message));

    [Test]
    public async Task SetPermissionRule_AcceptsEveryTargetAndScopeName()
    {
        _admin.SetRuleAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PermissionRuleDTO>(), Arg.Any<CancellationToken>())
            .Returns(c => (true, (string?)null, (PermissionRuleDTO?)c.Arg<PermissionRuleDTO>()));

        var everything = await _tools.SetPermissionRule("Writers", "content.view", "allow", "", scope: "");
        var blank = await _tools.SetPermissionRule("Writers", "content.view", "allow", null!, scope: null!);
        var widget = await _tools.SetPermissionRule("Writers", "content.view", "allow", "Widget", "RichText");
        var field = await _tools.SetPermissionRule("Writers", "content.view", "allow", "field", "faqs/q");
        var page = await _tools.SetPermissionRule("Writers", "content.view", "allow", "pagetype", "Standard", scope: "global");
        var item = await _tools.SetPermissionRule("Writers", "content.view", "allow", nodeId: Page, coverage: " ItemAndDescendants ");

        Assert.Multiple(() =>
        {
            Assert.That((everything.Target, everything.Scope), Is.EqualTo(("everything", "site")));
            Assert.That((blank.Target, blank.Scope), Is.EqualTo(("everything", "site")));
            Assert.That(widget.Target, Is.EqualTo("widget"));
            Assert.That(field.Target, Is.EqualTo("field"));
            Assert.That((page.Target, page.Scope), Is.EqualTo(("pagetype", "global")));
            Assert.That(item.Coverage, Is.EqualTo("itemanddescendants"));
        });
    }

    [Test]
    public void SetPermissionRule_ARefusal_IsTheError()
    {
        _admin.SetRuleAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PermissionRuleDTO>(), Arg.Any<CancellationToken>())
            .Returns((false, (string?)"Not yours.", (PermissionRuleDTO?)null), (false, (string?)null, (PermissionRuleDTO?)null));

        Assert.Multiple(() =>
        {
            Assert.That(() => _tools.SetPermissionRule("Writers", "content.view", "allow"),
                Throws.InstanceOf<McpException>().With.Message.EqualTo("Not yours."));
            Assert.That(() => _tools.SetPermissionRule("Writers", "content.view", "allow"),
                Throws.InstanceOf<McpException>().With.Message.EqualTo(PermissionRuleAdmin.NotAllowedMessage));
        });
    }

    [Test]
    public async Task RemovePermissionRule_RemovesIt_OrSaysWhy()
    {
        var id = Guid.NewGuid();
        _admin.RemoveRuleAsync(Arg.Any<ClaimsPrincipal>(), id, Page, Arg.Any<CancellationToken>()).Returns((true, (string?)null));
        _admin.RemoveRuleAsync(Arg.Any<ClaimsPrincipal>(), id, null, Arg.Any<CancellationToken>())
            .Returns((false, (string?)"Held."), (false, (string?)null));

        Assert.Multiple(async () =>
        {
            Assert.That(await _tools.RemovePermissionRule(id, Page), Is.EqualTo(new McpDeleteResult(true)));
            Assert.That(() => _tools.RemovePermissionRule(id), Throws.InstanceOf<McpException>().With.Message.EqualTo("Held."));
            Assert.That(() => _tools.RemovePermissionRule(id),
                Throws.InstanceOf<McpException>().With.Message.EqualTo(PermissionRuleAdmin.RuleNotFoundMessage));
        });
    }

    [Test]
    public async Task ExplainPermission_OnATarget_OrAnItem_NamesTheDecidingRule()
    {
        var rule = Rule("Writers", ContentPermissions.Edit, Page);
        var onType = new PermissionRequest(ContentPermissions.Edit) { ContentType = "faqs" };
        var onItem = new PermissionRequest(ContentPermissions.Edit) { NodeId = Page };
        _admin.RequestForAsync(ContentPermissions.Edit, PermissionTargetKind.ContentType, "faqs", Arg.Any<CancellationToken>()).Returns(onType);
        _items.RequestForAsync(ContentPermissions.Edit, Page, null, Arg.Any<CancellationToken>()).Returns(onItem);
        _admin.ExplainAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PermissionExplainSubject>(), onType, Arg.Any<CancellationToken>())
            .Returns(new PermissionExplanation(new PermissionDecision(false, PermissionDecisionReason.NoRule)));
        _admin.ExplainAsync(Arg.Any<ClaimsPrincipal>(), new PermissionExplainSubject(null, "a@example.com"), onItem, Arg.Any<CancellationToken>())
            .Returns(new PermissionExplanation(new PermissionDecision(true, PermissionDecisionReason.Rule, rule),
                new ContentItemLabel("pages", "Parent page"), RuleOnParent: true));

        var type = await _tools.ExplainPermission(" content.edit ", role: "Writers", target: "contenttype", targetKey: "faqs");
        var item = await _tools.ExplainPermission("content.edit", userEmail: "a@example.com", nodeId: Page);

        Assert.Multiple(() =>
        {
            Assert.That(type, Is.EqualTo(new McpPermissionExplanation(false, "NoRule", null, null, false)));
            Assert.That(item, Is.EqualTo(new McpPermissionExplanation(true, "Rule", McpPermissionRule.From(rule), "Parent page", true)));
        });
    }

    [Test]
    public void ExplainPermission_RefusesWhatItCanNotExplain()
    {
        _admin.ExplainAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PermissionExplainSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(PermissionExplanation.Failed("No such user."), new PermissionExplanation(null));
        _items.RequestForAsync(Arg.Any<string>(), Page, null, Arg.Any<CancellationToken>()).Returns((PermissionRequest?)null);

        Assert.Multiple(() =>
        {
            Assert.That(() => _tools.ExplainPermission("content.view"),
                Throws.InstanceOf<McpException>().With.Message.EqualTo(PermissionToolset.WhoMessage));
            Assert.That(() => _tools.ExplainPermission("content.view", "Writers", "a@example.com"), Throws.InstanceOf<McpException>());
            Assert.That(() => _tools.ExplainPermission(" ", "Writers"),
                Throws.InstanceOf<McpException>().With.Message.EqualTo("Give a permission key."));
            Assert.That(() => _tools.ExplainPermission("content.view", "Writers", nodeId: Hidden),
                Throws.InstanceOf<McpException>().With.Message.EqualTo($"No item found with id '{Hidden}'."));
            Assert.That(() => _tools.ExplainPermission("content.view", "Writers", nodeId: Page),
                Throws.InstanceOf<McpException>().With.Message.EqualTo($"No item found with id '{Page}'."));
            Assert.That(() => _tools.ExplainPermission("content.view", "Writers"),
                Throws.InstanceOf<McpException>().With.Message.EqualTo("No such user."));
            Assert.That(() => _tools.ExplainPermission("content.view", "Writers"),
                Throws.InstanceOf<McpException>().With.Message.EqualTo(PermissionRuleAdmin.NotAllowedMessage));
        });
    }

    [Test]
    public void McpPermissionRule_From_NamesEverything()
    {
        var rule = Rule("Writers", ContentPermissions.Edit) with { Scope = PermissionRuleScope.System, ScopeId = null };

        Assert.Multiple(() =>
        {
            Assert.That(McpPermissionRule.From(rule).Scope, Is.EqualTo("global"));
            Assert.That(McpPermissionRule.From(rule).Coverage, Is.Null);
            Assert.That(McpPermissionRule.From(rule).VersionState, Is.Null);
            Assert.That(() => McpPermissionRule.From(null!), Throws.ArgumentNullException);
        });
    }
}
