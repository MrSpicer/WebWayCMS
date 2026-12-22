using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>An item's component (its widget) as a target of the guard's checks, and a change of component as using the new one.</summary>
[TestFixture]
public class PermissionLifecycleGuardComponentTests
{
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly Guid Page = Guid.NewGuid();
    private IPermissionService _permissions = null!;
    private IContentAncestry _ancestry = null!;
    private FixtureComponentDescriber _describer = null!;
    private List<PermissionRequest> _asked = null!;
    private HashSet<(string Permission, string? Key)> _refused = null!;

    private static readonly ContentActor Editor = new(Guid.NewGuid(),
        new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Cookies")), false);

    [SetUp]
    public void SetUp()
    {
        _asked = [];
        _refused = [];
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var request = call.Arg<PermissionRequest>();
            _asked.Add(request);
            return new PermissionDecision(!_refused.Contains((request.Permission, request.ComponentKey)), PermissionDecisionReason.Rule);
        });
        _ancestry = Substitute.For<IContentAncestry>();
        _ancestry.DescribeAsync(Arg.Any<Guid>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new ContentItemFacts("u9", ContentVersionState.Draft, [Page]));
        _describer = new FixtureComponentDescriber();
        _describer.Keys[Item] = "Hero";
    }

    private PermissionLifecycleGuard Guard() => new(_permissions, _ancestry, [_describer]);

    private static ContentLifecycleRequest Request(
        ContentLifecycleAction action, Guid? node, string? component = null, string type = "contentzoneitems")
        => new(action, type, node, Page, Editor, ContentVariant.Default, component);

    [Test]
    public async Task CheckAsync_AnExistingItem_IsAskedOnItsStoredComponent()
    {
        var decision = await Guard().CheckAsync(Request(ContentLifecycleAction.Delete, Item));

        Assert.Multiple(() =>
        {
            Assert.That(decision.Allowed, Is.True);
            Assert.That(_asked.All(r => r.ComponentKind == PermissionTargetKind.Widget && r.ComponentKey == "Hero"));
        });
    }

    [Test]
    public async Task CheckAsync_ANewItem_IsAskedOnTheComponentItNames()
    {
        _refused.Add((ContentPermissions.Create, "Banner"));

        var decision = await Guard().CheckAsync(Request(ContentLifecycleAction.Save, null, "Banner"));

        Assert.Multiple(() =>
        {
            Assert.That(decision.Allowed, Is.False);
            Assert.That(_asked.Single().Permission, Is.EqualTo(ContentPermissions.Create));
            Assert.That(_asked.Single().ComponentKey, Is.EqualTo("Banner"));
        });
    }

    [Test]
    public async Task CheckAsync_ASaveThatChangesTheComponent_AlsoNeedsACreateOfTheNewOne()
    {
        _refused.Add((ContentPermissions.Create, "Banner"));

        var decision = await Guard().CheckAsync(Request(ContentLifecycleAction.Save, Item, "Banner"));

        Assert.Multiple(() =>
        {
            Assert.That(decision.Allowed, Is.False);
            Assert.That(_asked.Select(r => (r.Permission, r.ComponentKey)), Is.EqualTo(new[]
            {
                (ContentPermissions.Edit, (string?)"Hero"),
                (ContentPermissions.Create, (string?)"Banner"),
            }));
        });
    }

    [Test]
    public async Task CheckAsync_ASaveOfTheSameComponent_IsOneEdit()
    {
        await Guard().CheckAsync(Request(ContentLifecycleAction.Save, Item, "hero"));

        Assert.That(_asked.Select(r => (r.Permission, r.ComponentKey)), Is.EqualTo(new[] { (ContentPermissions.Edit, (string?)"Hero") }));
    }

    [Test]
    public async Task CheckAsync_NamesNoComponent_ForAReorder_AnotherType_OrNoneKnown()
    {
        var unknown = Guid.NewGuid();
        _describer.Keys[unknown] = "";

        await Guard().CheckAsync(Request(ContentLifecycleAction.Reorder, Item, "Hero"));
        await Guard().CheckAsync(Request(ContentLifecycleAction.Save, Item, "Hero", "faqs"));
        await Guard().CheckAsync(Request(ContentLifecycleAction.Save, null, ""));
        await Guard().CheckAsync(Request(ContentLifecycleAction.Delete, unknown));

        Assert.That(_asked.All(r => r.ComponentKind == null && r.ComponentKey == null));
    }

    [Test]
    public async Task CheckAsync_AStoredItemWithoutAComponent_IsAskedOnTheWrittenOne()
    {
        var bare = Guid.NewGuid();
        _describer.Keys[bare] = "";

        await Guard().CheckAsync(Request(ContentLifecycleAction.Save, bare, "Banner"));

        Assert.That(_asked.Select(r => (r.Permission, r.ComponentKey)), Is.EqualTo(new[] { (ContentPermissions.Edit, (string?)"Banner") }));
    }
}
