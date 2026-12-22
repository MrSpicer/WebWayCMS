using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Users;

namespace WebWayCMS.Accounts.Tests.Permissions;

/// <summary>
/// A <see cref="PermissionRuleAdmin"/> over an in-memory rule store and the real rule evaluator. The actor is a member of
/// Managers, which may manage roles and edit pages on this site. Roles: Admin, Editor, Managers, Writers.
/// </summary>
public abstract class PermissionRuleAdminFixture
{
    protected static readonly Guid Site = Guid.NewGuid();
    protected static readonly Guid Tenant = Guid.NewGuid();
    protected static readonly Guid Page = Guid.NewGuid();
    protected static readonly Guid Parent = Guid.NewGuid();
    protected const string ActorId = "actor";

    protected FakePermissionRuleService Rules = null!;
    protected IPermissionService Permissions = null!;
    protected IPermissionCatalogue Catalogue = null!;
    protected ISiteGrantService Grants = null!;
    protected IItemPermissions Items = null!;
    protected IUserAdminService Users = null!;
    protected IUserPrincipalSource Principals = null!;
    protected ISiteContext SiteContext = null!;
    protected ITenantContext TenantContext = null!;
    protected ClaimsPrincipal Actor = null!;

    protected static readonly PermissionDefinition ManageRoles =
        new(AccountsPermissions.ManageRoles, "Manage roles and permissions", PermissionKind.Named, "Accounts");

    protected static readonly PermissionDefinition ManageSettings =
        new("settings.manage", "Manage settings", PermissionKind.Named, "Kernel");

    [SetUp]
    public void SetUpAdmin()
    {
        Rules = new FakePermissionRuleService();
        Rules.Rules.Add(Rule("Managers", AccountsPermissions.ManageRoles));
        Rules.Rules.Add(Rule("Managers", ContentPermissions.Edit, PermissionTargetKind.ContentType, "pages"));

        Permissions = Substitute.For<IPermissionService>();
        Permissions.EvaluatorAsync(Arg.Any<PermissionSubject>(), Arg.Any<CancellationToken>())
            .Returns(c => Evaluator(c.Arg<PermissionSubject>()));
        Permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => Evaluator(c.Arg<PermissionSubject>()).Decide(c.Arg<PermissionRequest>()));

        Catalogue = Substitute.For<IPermissionCatalogue>();
        Catalogue.Permissions.Returns([.. ContentPermissions.Definitions, ManageRoles, ManageSettings]);
        Catalogue.Find(Arg.Any<string?>()).Returns(c => Catalogue.Permissions.FirstOrDefault(p => p.Key == c.Arg<string?>()));
        Catalogue.GetTargetsAsync(Arg.Any<CancellationToken>()).Returns(new List<PermissionTarget>
        {
            new(PermissionTargetKind.Everything, null, "Everything"),
            new(PermissionTargetKind.ContentType, "pages", "Pages"),
            new(PermissionTargetKind.Field, "pages/title", "Title", "pages"),
            new(PermissionTargetKind.Widget, "RichText", "Rich text"),
            new(PermissionTargetKind.Field, "RichText/html", "HTML", "RichText"),
            new(PermissionTargetKind.PageType, "Standard", "Standard page"),
        });

        Grants = Substitute.For<ISiteGrantService>();
        Items = Substitute.For<IItemPermissions>();
        Items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<ContentVersionState?>(), Arg.Any<CancellationToken>())
            .Returns(true);
        Items.RequestForAsync(Arg.Any<string>(), Page, Arg.Any<ContentVersionState?>(), Arg.Any<CancellationToken>())
            .Returns(c => new PermissionRequest(c.Arg<string>())
            {
                ContentType = "pages", NodeId = Page, Ancestors = [Parent], State = c.ArgAt<ContentVersionState?>(2) ?? ContentVersionState.Draft,
            });

        Users = Substitute.For<IUserAdminService>();
        Users.ListRolesAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new RoleSummary("Admin", 1, true), new RoleSummary("Editor", 0, true),
            new RoleSummary("Managers", 1, false), new RoleSummary("Writers", 0, false),
        ]);
        Users.CreateRoleAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(UserAdminResult.Ok());
        Principals = Substitute.For<IUserPrincipalSource>();
        Principals.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ClaimsPrincipal?)null);

        SiteContext = Substitute.For<ISiteContext>();
        SiteContext.SiteId.Returns(Site);
        TenantContext = Substitute.For<ITenantContext>();
        TenantContext.TenantId.Returns(Tenant);

        Actor = Member("Managers");
    }

    protected PermissionRuleAdmin Admin(bool withContexts = true)
        => withContexts
            ? new(Rules, Permissions, Catalogue, Grants, Items, Users, Principals, SiteContext, TenantContext)
            : new(Rules, Permissions, Catalogue, Grants, Items, Users, Principals);

    protected PermissionEvaluator Evaluator(PermissionSubject subject)
        => new(subject, new PermissionRuleSet(Rules.Rules), Tenant, Site);

    protected static ClaimsPrincipal Member(params string[] roles)
        => new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, ActorId), .. roles.Select(r => new Claim(ClaimTypes.Role, r))], "Test"));

    protected static ClaimsPrincipal SystemAdmin()
        => new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "root"), new Claim(PermissionSubject.SystemAdminClaim, "true")], "Test"));

    /// <summary>A site rule (system when <paramref name="scope"/> says so) that allows by default.</summary>
    protected static PermissionRuleDTO Rule(
        string role, string permission, PermissionTargetKind kind = PermissionTargetKind.Everything, string? key = null,
        PermissionEffect effect = PermissionEffect.Allow, PermissionRuleScope scope = PermissionRuleScope.Site)
        => new()
        {
            Id = Guid.NewGuid(), RoleName = role, Permission = permission, TargetKind = kind, TargetKey = key, Effect = effect,
            Scope = scope,
            ScopeId = scope switch { PermissionRuleScope.Site => Site, PermissionRuleScope.Tenant => Tenant, _ => null },
        };

    protected static PermissionRuleDTO ItemRule(string role, string permission, Guid node, PermissionEffect effect = PermissionEffect.Allow)
        => Rule(role, permission, PermissionTargetKind.Item, null, effect) with { NodeId = node };
}
