using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tests.Permissions;

/// <summary>The scopes a user may manage, a role's matrix, and the request a target stands for.</summary>
[TestFixture]
public class PermissionRuleAdminMatrixTests : PermissionRuleAdminFixture
{
    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PermissionRuleAdmin(null!, Permissions, Catalogue, Grants, Items, Users, Principals), Throws.ArgumentNullException);
            Assert.That(() => new PermissionRuleAdmin(Rules, null!, Catalogue, Grants, Items, Users, Principals), Throws.ArgumentNullException);
            Assert.That(() => new PermissionRuleAdmin(Rules, Permissions, null!, Grants, Items, Users, Principals), Throws.ArgumentNullException);
            Assert.That(() => new PermissionRuleAdmin(Rules, Permissions, Catalogue, null!, Items, Users, Principals), Throws.ArgumentNullException);
            Assert.That(() => new PermissionRuleAdmin(Rules, Permissions, Catalogue, Grants, null!, Users, Principals), Throws.ArgumentNullException);
            Assert.That(() => new PermissionRuleAdmin(Rules, Permissions, Catalogue, Grants, Items, null!, Principals), Throws.ArgumentNullException);
            Assert.That(() => new PermissionRuleAdmin(Rules, Permissions, Catalogue, Grants, Items, Users, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ScopesAsync_TheSite_ThenTheTenantForATenantAdmin_ThenGlobalForASystemAdmin()
    {
        Assert.That(await Admin().ScopesAsync(Actor), Is.EqualTo(new[] { PermissionRuleScope.Site }));

        Grants.IsTenantAdminAsync(Actor, Tenant, Arg.Any<CancellationToken>()).Returns(true);
        Grants.IsSystemAdminAsync(Actor, Arg.Any<CancellationToken>()).Returns(true);

        Assert.Multiple(async () =>
        {
            Assert.That(await Admin().ScopesAsync(Actor),
                Is.EqualTo(new[] { PermissionRuleScope.Site, PermissionRuleScope.Tenant, PermissionRuleScope.System }));
            Assert.That(await Admin(withContexts: false).ScopesAsync(Actor), Is.EqualTo(new[] { PermissionRuleScope.System }));
            Assert.That(() => Admin().ScopesAsync(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task GetMatrixAsync_ContentTypes_ShowsTheScopesRules_AndWhatTheRoleInherits()
    {
        Rules.Rules.Add(Rule("Writers", ContentPermissions.View, scope: PermissionRuleScope.System));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages"));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.View, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Delete, PermissionTargetKind.ContentType, "pages", PermissionEffect.Deny)
            with { ScopeId = Guid.NewGuid() });

        var matrix = await Admin().GetMatrixAsync(Actor, " Writers ", PermissionMatrixTab.ContentTypes, PermissionRuleScope.Site);

        Assert.Multiple(() =>
        {
            Assert.That(matrix.RoleName, Is.EqualTo("Writers"));
            Assert.That(matrix.Scope, Is.EqualTo(PermissionRuleScope.Site));
            Assert.That(matrix.Columns.Select(c => c.Permission),
                Is.EqualTo(new[] { ContentPermissions.All }.Concat(ContentPermissions.Definitions.Select(d => d.Key))));
            Assert.That(matrix.Rows.Select(r => (r.Kind, r.Key)), Is.EqualTo(new[]
            {
                (PermissionTargetKind.Everything, (string?)null), (PermissionTargetKind.ContentType, "pages"),
            }));
            var everything = matrix.Rows[0].Cells.ToDictionary(c => c.Permission);
            Assert.That(everything[ContentPermissions.View], Is.EqualTo(new PermissionMatrixCell(ContentPermissions.View, null, true)));
            Assert.That(everything[ContentPermissions.Edit].InheritedAllowed, Is.False);
            var pages = matrix.Rows[1].Cells.ToDictionary(c => c.Permission);
            Assert.That(pages[ContentPermissions.Edit], Is.EqualTo(new PermissionMatrixCell(ContentPermissions.Edit, PermissionEffect.Allow, false)));
            Assert.That(pages[ContentPermissions.View], Is.EqualTo(new PermissionMatrixCell(ContentPermissions.View, PermissionEffect.Deny, true)));
            Assert.That(pages[ContentPermissions.Delete].Effect, Is.Null, "another site's rule is not this scope's");
            Assert.That(matrix.Rows[1].Group, Is.Null);
            Assert.That(matrix.ConditionalRules, Is.Empty);
        });
    }

    [Test]
    public async Task GetMatrixAsync_AScopeTheUserMayNotManage_FallsBackToTheFirstTheyMay()
    {
        Rules.Rules.Add(Rule("Writers", ContentPermissions.View, scope: PermissionRuleScope.System));

        var matrix = await Admin().GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.ContentTypes, PermissionRuleScope.System);
        var none = await Admin(withContexts: false).GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.Named, PermissionRuleScope.System);

        Assert.Multiple(() =>
        {
            Assert.That(matrix.Scope, Is.EqualTo(PermissionRuleScope.Site));
            Assert.That(matrix.Scopes, Is.EqualTo(new[] { PermissionRuleScope.Site }));
            Assert.That(none.Scope, Is.EqualTo(PermissionRuleScope.Site));
            Assert.That(none.Scopes, Is.Empty);
        });
    }

    [Test]
    public async Task GetMatrixAsync_AtGlobalScope_IgnoresSiteRules_ForTheInheritedResult()
    {
        Grants.IsSystemAdminAsync(Actor, Arg.Any<CancellationToken>()).Returns(true);
        Rules.Rules.Add(Rule("Writers", ContentPermissions.View));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit, scope: PermissionRuleScope.System));

        var matrix = await Admin().GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.ContentTypes, PermissionRuleScope.System);

        var everything = matrix.Rows[0].Cells.ToDictionary(c => c.Permission);
        Assert.Multiple(() =>
        {
            Assert.That(everything[ContentPermissions.View], Is.EqualTo(new PermissionMatrixCell(ContentPermissions.View, null, false)));
            Assert.That(everything[ContentPermissions.Edit].Effect, Is.EqualTo(PermissionEffect.Allow));
        });
    }

    [Test]
    public async Task GetMatrixAsync_WidgetsPageTypesAndFields_ListTheirTargets()
    {
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.Field, "RichText/html", PermissionEffect.Deny));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Create, PermissionTargetKind.Widget, "RichText"));

        var widgets = await Admin().GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.Widgets, PermissionRuleScope.Site);
        var pageTypes = await Admin().GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.PageTypes, PermissionRuleScope.Site);
        var fields = await Admin().GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.Fields, PermissionRuleScope.Site);

        Assert.Multiple(() =>
        {
            Assert.That(widgets.Columns.Select(c => c.DisplayName), Is.EqualTo(new[] { PermissionRuleAdmin.AllPermissionsName, "View", "Use", "Configure", "Delete" }));
            Assert.That(widgets.Rows.Single().Key, Is.EqualTo("RichText"));
            Assert.That(widgets.Rows.Single().Cells.Single(c => c.Permission == ContentPermissions.Create).Effect, Is.EqualTo(PermissionEffect.Allow));
            Assert.That(pageTypes.Rows.Single().Key, Is.EqualTo("Standard"));
            Assert.That(fields.Columns.Select(c => c.Permission),
                Is.EqualTo(new[] { ContentPermissions.All, ContentPermissions.View, ContentPermissions.Edit }));
            Assert.That(fields.Rows.Select(r => (r.Key, r.Group)), Is.EqualTo(new[] { ("pages/title", "pages"), ("RichText/html", "RichText") }));
            Assert.That(fields.Rows[1].Cells.Single(c => c.Permission == ContentPermissions.Edit).Effect, Is.EqualTo(PermissionEffect.Deny));
        });
    }

    [Test]
    public async Task GetMatrixAsync_Named_HasARowPerNamedPermission_AndListsConditionalRulesThatApplyHere()
    {
        Rules.Rules.Add(Rule(PermissionHolders.SignedIn, "settings.manage"));
        Rules.Rules.Add(Rule(PermissionHolders.SignedIn, ContentPermissions.Edit) with { OwnContentOnly = true });
        Rules.Rules.Add(Rule(PermissionHolders.SignedIn, ContentPermissions.Edit, scope: PermissionRuleScope.Tenant) with { Culture = "fr" });
        Rules.Rules.Add(Rule(PermissionHolders.SignedIn, ContentPermissions.Edit, scope: PermissionRuleScope.System) with { Segment = "b" });
        Rules.Rules.Add(Rule(PermissionHolders.SignedIn, ContentPermissions.Edit) with { VersionState = ContentVersionState.Draft, ScopeId = Guid.NewGuid() });
        Rules.Rules.Add(Rule(PermissionHolders.SignedIn, ContentPermissions.Edit, scope: PermissionRuleScope.Tenant)
            with { Culture = "es", ScopeId = Guid.NewGuid() });

        var matrix = await Admin().GetMatrixAsync(Actor, PermissionHolders.SignedIn, PermissionMatrixTab.Named, PermissionRuleScope.Site);

        Assert.Multiple(() =>
        {
            Assert.That(matrix.Columns.Single().Permission, Is.Empty);
            Assert.That(matrix.Rows.Select(r => (r.DisplayName, r.Group)),
                Is.EqualTo(new[] { (ManageRoles.DisplayName, "Accounts"), (ManageSettings.DisplayName, "Kernel") }));
            Assert.That(matrix.Rows[1].Cells.Single(), Is.EqualTo(new PermissionMatrixCell("settings.manage", PermissionEffect.Allow, false)));
            Assert.That(matrix.ConditionalRules.Select(r => r.Scope), Is.EqualTo(new[]
            {
                PermissionRuleScope.Site, PermissionRuleScope.Tenant, PermissionRuleScope.System,
            }));
        });
    }

    [Test]
    public async Task GetMatrixAsync_WithoutASiteOrTenant_ListsOnlyGlobalConditionalRules()
    {
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit) with { OwnContentOnly = true });
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit, scope: PermissionRuleScope.Tenant) with { OwnContentOnly = true });
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit, scope: PermissionRuleScope.System) with { OwnContentOnly = true });

        var matrix = await Admin(withContexts: false).GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.Named, PermissionRuleScope.Site);

        Assert.That(matrix.ConditionalRules.Select(r => r.Scope), Is.EqualTo(new[] { PermissionRuleScope.System }));
    }

    [Test]
    public async Task GetMatrixAsync_ListsTargetsTheRolesRulesName_ThatTheCatalogueDoesNot()
    {
        Rules.Rules.Add(Rule("Writers", ContentPermissions.All, PermissionTargetKind.ContentType, "cmsroutes", PermissionEffect.Deny, PermissionRuleScope.System));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "PAGES", PermissionEffect.Deny));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.Field, "faqs/question", PermissionEffect.Deny));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.View, PermissionTargetKind.Widget, "Gone"));
        Rules.Rules.Add(Rule("Writers", "old.permission"));
        Rules.Rules.Add(Rule("Writers", "OLD.permission", effect: PermissionEffect.Deny));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.All));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit));
        Rules.Rules.Add(Rule("Writers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "aside") with { OwnContentOnly = true });

        var types = await Admin().GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.ContentTypes, PermissionRuleScope.Site);
        var fields = await Admin().GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.Fields, PermissionRuleScope.Site);
        var widgets = await Admin().GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.Widgets, PermissionRuleScope.Site);
        var named = await Admin().GetMatrixAsync(Actor, "Writers", PermissionMatrixTab.Named, PermissionRuleScope.Site);

        Assert.Multiple(() =>
        {
            Assert.That(types.Rows.Select(r => r.Key), Is.EqualTo(new[] { null, "pages", "cmsroutes" }), "a conditional rule adds no row");
            Assert.That(types.Rows[2].DisplayName, Is.EqualTo("cmsroutes"));
            Assert.That(types.Rows[2].Cells[0].InheritedAllowed, Is.False);
            Assert.That(fields.Rows.Last().Key, Is.EqualTo("faqs/question"));
            Assert.That(fields.Rows.Last().Group, Is.EqualTo("faqs"));
            Assert.That(widgets.Rows.Select(r => r.Key), Is.EqualTo(new[] { "RichText", "Gone" }));
            Assert.That(named.Rows.Select(r => r.DisplayName), Is.EqualTo(new[] { ManageRoles.DisplayName, ManageSettings.DisplayName, "old.permission" }));
            Assert.That(named.Rows[2].Cells.Single(), Is.EqualTo(new PermissionMatrixCell("old.permission", PermissionEffect.Deny, true)), "the Allow-all rule is inherited");
        });
    }

    [Test]
    public async Task GetMatrixAsync_Everyone_IsJudgedAsAnyVisitor()
    {
        Rules.Rules.Add(Rule(PermissionHolders.SignedIn, ContentPermissions.View));
        Rules.Rules.Add(Rule(PermissionHolders.Everyone, ContentPermissions.Edit));

        var everyone = await Admin().GetMatrixAsync(Actor, PermissionHolders.Everyone, PermissionMatrixTab.ContentTypes, PermissionRuleScope.Site);
        var signedIn = await Admin().GetMatrixAsync(Actor, PermissionHolders.SignedIn, PermissionMatrixTab.ContentTypes, PermissionRuleScope.Site);

        Assert.Multiple(() =>
        {
            Assert.That(everyone.Rows[0].Cells.Single(c => c.Permission == ContentPermissions.View).InheritedAllowed, Is.False);
            Assert.That(signedIn.Rows[0].Cells.Single(c => c.Permission == ContentPermissions.View),
                Is.EqualTo(new PermissionMatrixCell(ContentPermissions.View, PermissionEffect.Allow, false)), "its own rule is not inherited");
            Assert.That(signedIn.Rows[0].Cells.Single(c => c.Permission == ContentPermissions.Edit).InheritedAllowed, Is.True);
        });
    }

    [Test]
    public void GetMatrixAsync_BadArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => Admin().GetMatrixAsync(null!, "Writers", PermissionMatrixTab.Named, PermissionRuleScope.Site), Throws.ArgumentNullException);
            Assert.That(() => Admin().GetMatrixAsync(Actor, " ", PermissionMatrixTab.Named, PermissionRuleScope.Site), Throws.ArgumentException);
        });
    }

    [Test]
    public async Task RequestForAsync_DescribesEachKindOfTarget()
    {
        var admin = Admin();

        Assert.Multiple(async () =>
        {
            Assert.That(await admin.RequestForAsync(ContentPermissions.View, PermissionTargetKind.Everything, null),
                Is.EqualTo(new PermissionRequest(ContentPermissions.View)));
            Assert.That((await admin.RequestForAsync(ContentPermissions.View, PermissionTargetKind.ContentType, "pages")).ContentType, Is.EqualTo("pages"));
            var widget = await admin.RequestForAsync(ContentPermissions.Edit, PermissionTargetKind.Widget, "RichText");
            Assert.That((widget.ComponentKind, widget.ComponentKey), Is.EqualTo(((PermissionTargetKind?)PermissionTargetKind.Widget, "RichText")));
            var pageType = await admin.RequestForAsync(ContentPermissions.Edit, PermissionTargetKind.PageType, "Standard");
            Assert.That(pageType.ComponentKind, Is.EqualTo(PermissionTargetKind.PageType));
            var field = await admin.RequestForAsync(ContentPermissions.Edit, PermissionTargetKind.Field, "pages/title");
            Assert.That((field.ContentType, field.Field, field.ComponentKind), Is.EqualTo(("pages", "title", (PermissionTargetKind?)null)));
            var setting = await admin.RequestForAsync(ContentPermissions.Edit, PermissionTargetKind.Field, "richtext/html");
            Assert.That((setting.ComponentKind, setting.ComponentKey, setting.Field, setting.ContentType),
                Is.EqualTo(((PermissionTargetKind?)PermissionTargetKind.Widget, "richtext", "html", (string?)null)));
        });
        await Catalogue.Received(1).GetTargetsAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void RequestForAsync_ItemsAndBadFieldKeys_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => Admin().RequestForAsync(ContentPermissions.View, PermissionTargetKind.Item, null), Throws.ArgumentException);
            Assert.That(() => Admin().RequestForAsync(ContentPermissions.View, PermissionTargetKind.Field, "pages"), Throws.ArgumentException);
            Assert.That(() => Admin().RequestForAsync(ContentPermissions.View, PermissionTargetKind.Field, null), Throws.ArgumentException);
            Assert.That(() => Admin().RequestForAsync(" ", PermissionTargetKind.Everything, null), Throws.ArgumentException);
        });
    }
}
