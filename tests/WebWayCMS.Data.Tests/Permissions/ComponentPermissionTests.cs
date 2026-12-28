using System.Security.Claims;

using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>A rule on a widget or page type decides its items in the admin and MCP, in the language that is asked about.</summary>
[TestFixture]
public class ComponentPermissionTests
{
    private static readonly PermissionSubject Editor =
        new("u1", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Editor" }, true, false);

    private static readonly ContentVariant French = new("fr", "");

    private string _db = null!;
    private List<PermissionRuleDTO> _rules = null!;
    private IPermissionService _permissions = null!;
    private ContentVariantScope _variants = null!;
    private PermissionRequest? _asked;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _rules = [Rule(PermissionTargetKind.Everything, null, PermissionEffect.Allow)];
        _variants = new ContentVariantScope();
        _asked = null;
        _permissions = Substitute.For<IPermissionService>();
        _permissions.EvaluatorAsync(Arg.Any<CancellationToken>())
            .Returns(_ => new PermissionEvaluator(Editor, new PermissionRuleSet(_rules), null, null));
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Do<PermissionRequest>(r => _asked = r), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));
    }

    private static PermissionRuleDTO Rule(PermissionTargetKind kind, string? key, PermissionEffect effect,
        string permission = ContentPermissions.View, string role = "Editor")
        => new() { Id = Guid.NewGuid(), RoleName = role, Permission = permission, Effect = effect, TargetKind = kind, TargetKey = key };

    private static ContentVersion Version(Guid node, string culture = "", bool current = true, ContentVersionState state = ContentVersionState.Draft)
        => new() { Id = Guid.NewGuid(), NodeId = node, Culture = culture, IsCurrentDraft = current, State = state };

    private Guid Node(string type)
    {
        using var db = TestContexts.Cms(_db);
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = type };
        db.Add(node);
        db.SaveChanges();
        return node.Id;
    }

    private Guid PageVersion(Guid node, string pageType, ContentVersion? version = null)
    {
        version ??= Version(node);
        using var db = TestContexts.Cms(_db);
        db.Add(new PageDTO { VersionId = version.Id, Version = version, ControllerName = pageType });
        db.SaveChanges();
        return version.Id;
    }

    private Guid Page(string pageType)
    {
        var node = Node("pages");
        PageVersion(node, pageType);
        return node;
    }

    private Guid Widget(string widget)
    {
        var node = Node("contentzoneitems");
        var version = Version(node);
        using var db = TestContexts.Cms(_db);
        db.Add(new ContentZoneItemDTO { VersionId = version.Id, Version = version, ComponentName = widget });
        db.SaveChanges();
        return node;
    }

    private ContentPermissionFilters Filters()
    {
        var context = TestContexts.Cms(_db);
        return new ContentPermissionFilters(context, _permissions, new ContentAncestry(context), _variants);
    }

    private ItemPermissions Items()
    {
        var context = TestContexts.Cms(_db);
        return new ItemPermissions(context, new ContentAncestry(context), _permissions, _variants);
    }

    [Test]
    public async Task ForAsync_ARuleOnAPageType_HidesItsPagesFromLists()
    {
        var (open, secret) = (Page("GenericPage"), Page("Secret"));
        _rules.Add(Rule(PermissionTargetKind.PageType, "secret", PermissionEffect.Deny));

        var filter = await Filters().ForAsync("pages", ContentPermissions.View);

        await using var db = TestContexts.Cms(_db);
        var listed = await db.Set<PageDTO>().Where(filter.PredicateFor<PageDTO>()!).Select(p => p.Version.NodeId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(listed, Is.EqualTo(new[] { open }));
            Assert.That(filter.Allows(secret, ContentVersionState.Draft, null), Is.False);
        });
    }

    [Test]
    public async Task AllowedAsync_ARuleOnAWidget_DecidesItsItemsOnly()
    {
        var (shown, hidden, page) = (Widget("Hero"), Widget("Hidden"), Page("Hidden"));
        _rules.Add(Rule(PermissionTargetKind.Widget, "Hidden", PermissionEffect.Deny));

        var allowed = await Filters().AllowedAsync(ContentPermissions.View, [shown, hidden, page]);

        Assert.That(allowed, Is.EquivalentTo(new[] { shown, page }));
    }

    [Test]
    public async Task ForAsync_RulesOnComponents_OfAnotherRolePermissionOrType_DecideNothing()
    {
        Page("Secret");
        _rules.Add(Rule(PermissionTargetKind.PageType, "Secret", PermissionEffect.Deny, role: "Other"));
        _rules.Add(Rule(PermissionTargetKind.PageType, "Secret", PermissionEffect.Deny, ContentPermissions.Delete));
        _rules.Add(Rule(PermissionTargetKind.Widget, "Secret", PermissionEffect.Deny));

        Assert.Multiple(async () =>
        {
            Assert.That((await Filters().ForAsync("pages", ContentPermissions.View)).DecidedItems, Is.Empty);
            Assert.That((await Filters().ForAsync("faqs", ContentPermissions.View)).DecidedItems, Is.Empty);
        });
    }

    [Test]
    public async Task RequestForAsync_NamesTheItemsComponent_AndTheSelectedVariant()
    {
        var page = Page("GenericPage");
        PageVersion(page, "Landing", Version(page, "fr", state: ContentVersionState.InReview));
        var widget = Widget("Hero");

        var normal = await Items().RequestForAsync(ContentPermissions.View, page);
        PermissionRequest? french;
        using (_variants.Use(French))
            french = await Items().RequestForAsync(ContentPermissions.View, page);
        var item = await Items().RequestForAsync(ContentPermissions.View, widget);

        Assert.Multiple(() =>
        {
            Assert.That((normal!.Culture, normal.State, normal.ComponentKind, normal.ComponentKey),
                Is.EqualTo(("", (ContentVersionState?)ContentVersionState.Draft, (PermissionTargetKind?)PermissionTargetKind.PageType, "GenericPage")));
            Assert.That((french!.Culture, french.State, french.ComponentKey),
                Is.EqualTo(("fr", (ContentVersionState?)ContentVersionState.InReview, "Landing")));
            Assert.That((item!.ComponentKind, item.ComponentKey), Is.EqualTo(((PermissionTargetKind?)PermissionTargetKind.Widget, "Hero")));
        });
    }

    [Test]
    public async Task AllowsVersionAsync_AsksInTheVersionsOwnVariant_WithItsOwnComponent()
    {
        var page = Page("GenericPage");
        PageVersion(page, "Landing", Version(page, "fr"));
        var old = PageVersion(page, "Secret", Version(page, "fr", current: false, state: ContentVersionState.Archived));

        await Items().AllowsVersionAsync(new ClaimsPrincipal(), ContentPermissions.View, old);

        Assert.That((_asked!.NodeId, _asked.Culture, _asked.State, _asked.ComponentKey),
            Is.EqualTo(((Guid?)page, "fr", (ContentVersionState?)ContentVersionState.Archived, "Secret")));
    }
}
