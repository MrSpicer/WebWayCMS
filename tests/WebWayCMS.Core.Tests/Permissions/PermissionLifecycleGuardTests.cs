using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>Which permissions a content action needs, and on what the guard asks for them.</summary>
[TestFixture]
public class PermissionLifecycleGuardTests
{
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly Guid Zone = Guid.NewGuid();
    private static readonly Guid Page = Guid.NewGuid();
    private IPermissionService _permissions = null!;
    private IContentAncestry _ancestry = null!;
    private List<(PermissionSubject Subject, PermissionRequest Request)> _asked = null!;

    private static readonly ContentActor Editor = new(Guid.NewGuid(),
        new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ClaimTypes.Role, "Editor")], "Cookies")), false);

    [SetUp]
    public void SetUp()
    {
        _asked = [];
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _asked.Add((call.Arg<PermissionSubject>(), call.Arg<PermissionRequest>()));
            return new PermissionDecision(true, PermissionDecisionReason.Rule);
        });
        _ancestry = Substitute.For<IContentAncestry>();
        _ancestry.DescribeAsync(Item, Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new ContentItemFacts("u9", ContentVersionState.Draft, [Zone]));
        _ancestry.AncestorsAsync(Zone, Arg.Any<CancellationToken>()).Returns([Page]);
    }

    private PermissionLifecycleGuard Guard() => new(_permissions, _ancestry);

    private static ContentLifecycleRequest Request(ContentLifecycleAction action, Guid? node, Guid? root = null, ContentActor? actor = null)
        => new(action, "contentzoneitems", node, root, actor ?? Editor, new ContentVariant("fr", "vip"));

    [Test]
    public async Task CheckAsync_AnExistingItem_IsAskedWithItsFactsParentsAndPage()
    {
        var decision = await Guard().CheckAsync(Request(ContentLifecycleAction.Save, Item, Page));

        Assert.That(decision.Allowed, Is.True);
        var (subject, request) = _asked.Single();
        Assert.Multiple(() =>
        {
            Assert.That(subject.Roles, Does.Contain("Editor"));
            Assert.That(request.Permission, Is.EqualTo(ContentPermissions.Edit));
            Assert.That(request.ContentType, Is.EqualTo("contentzoneitems"));
            Assert.That(request.NodeId, Is.EqualTo(Item));
            Assert.That(request.Ancestors, Is.EqualTo(new[] { Zone, Page }));
            Assert.That(request.CreatedBy, Is.EqualTo("u9"));
            Assert.That(request.State, Is.EqualTo(ContentVersionState.Draft));
            Assert.That((request.Culture, request.Segment), Is.EqualTo(("fr", "vip")));
        });
    }

    [Test]
    public async Task CheckAsync_ACreate_IsTheActorsOwn_UnderItsPage()
    {
        await Guard().CheckAsync(Request(ContentLifecycleAction.Save, null, Page));

        var request = _asked.Single().Request;
        Assert.Multiple(() =>
        {
            Assert.That(request.Permission, Is.EqualTo(ContentPermissions.Create));
            Assert.That(request.NodeId, Is.Null);
            Assert.That(request.CreatedBy, Is.EqualTo("u1"));
            Assert.That(request.State, Is.Null);
            Assert.That(request.Ancestors, Is.EqualTo(new[] { Page }));
        });
    }

    [Test]
    public async Task CheckAsync_ACreateInANamedParent_IsUnderTheParentAndItsParents()
    {
        await Guard().CheckAsync(Request(ContentLifecycleAction.Save, null, Page) with { ParentNodeId = Zone });

        var request = _asked.Single().Request;
        Assert.Multiple(() =>
        {
            Assert.That(request.Permission, Is.EqualTo(ContentPermissions.Create));
            Assert.That(request.NodeId, Is.Null);
            Assert.That(request.Ancestors, Is.EqualTo(new[] { Zone, Page }));
        });
    }

    [TestCase(ContentLifecycleAction.Move, ContentPermissions.Move)]
    [TestCase(ContentLifecycleAction.Save, ContentPermissions.Edit)]
    public async Task CheckAsync_AnItemPutUnderAnotherParent_NeedsACreateThereToo(ContentLifecycleAction action, string own)
    {
        var target = Guid.NewGuid();
        _ancestry.AncestorsAsync(target, Arg.Any<CancellationToken>()).Returns([Page]);

        await Guard().CheckAsync(Request(action, Item, Page) with { ParentNodeId = target });

        var create = _asked[^1].Request;
        Assert.Multiple(() =>
        {
            Assert.That(_asked.Select(a => a.Request.Permission), Is.EqualTo(new[] { own, ContentPermissions.Create }));
            Assert.That(create.NodeId, Is.Null);
            Assert.That(create.Ancestors, Is.EqualTo(new[] { target, Page }));
            Assert.That((create.CreatedBy, create.State), Is.EqualTo(((string?)"u1", (ContentVersionState?)null)));
        });
    }

    [Test]
    public async Task CheckAsync_AReorder_IsAMoveOfTheParentsChildren()
    {
        await Guard().CheckAsync(Request(ContentLifecycleAction.Reorder, Zone, Page));

        var request = _asked.Single().Request;
        Assert.Multiple(() =>
        {
            Assert.That(request.Permission, Is.EqualTo(ContentPermissions.Move));
            Assert.That(request.NodeId, Is.Null);
            Assert.That(request.Ancestors, Is.EqualTo(new[] { Zone, Page }));
        });
    }

    [Test]
    public async Task CheckAsync_ThePageItself_IsNotItsOwnAncestor()
    {
        _ancestry.DescribeAsync(Page, Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>()).Returns(ContentItemFacts.None);

        await Guard().CheckAsync(Request(ContentLifecycleAction.Publish, Page, Page));

        Assert.That(_asked.Single().Request.Ancestors, Is.Empty);
    }

    [Test]
    public async Task CheckAsync_EveryPermissionMustBeAllowed_TheFirstRefusalWins()
    {
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Is<PermissionRequest>(r => r.Permission == ContentPermissions.Publish), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.NoRule));

        var revert = await Guard().CheckAsync(Request(ContentLifecycleAction.Revert, Item));
        var restore = await Guard().CheckAsync(Request(ContentLifecycleAction.Restore, Item));

        Assert.Multiple(() =>
        {
            Assert.That(revert, Is.EqualTo(ContentGuardDecision.Deny(ContentLifecycle.DeniedMessage(ContentLifecycleAction.Revert))));
            Assert.That(restore.Allowed, Is.True);
        });
    }

    [Test]
    public async Task CheckAsync_TheSystem_IsAlwaysAllowed()
    {
        Assert.That(await Guard().CheckAsync(Request(ContentLifecycleAction.Delete, Item, actor: ContentActor.System)), Is.EqualTo(ContentGuardDecision.Allow));
        Assert.That(_asked, Is.Empty);
    }

    [TestCase(ContentLifecycleAction.Save, true, new[] { ContentPermissions.Create })]
    [TestCase(ContentLifecycleAction.Save, false, new[] { ContentPermissions.Edit })]
    [TestCase(ContentLifecycleAction.Publish, false, new[] { ContentPermissions.Publish })]
    [TestCase(ContentLifecycleAction.Unpublish, false, new[] { ContentPermissions.Unpublish })]
    [TestCase(ContentLifecycleAction.Restore, false, new[] { ContentPermissions.Restore })]
    [TestCase(ContentLifecycleAction.Delete, false, new[] { ContentPermissions.Delete })]
    [TestCase(ContentLifecycleAction.DeleteVersion, false, new[] { ContentPermissions.Delete })]
    [TestCase(ContentLifecycleAction.DeleteVariant, false, new[] { ContentPermissions.Delete })]
    [TestCase(ContentLifecycleAction.Move, false, new[] { ContentPermissions.Move })]
    [TestCase(ContentLifecycleAction.Reorder, false, new[] { ContentPermissions.Move })]
    [TestCase(ContentLifecycleAction.RestoreDeleted, false, new[] { ContentPermissions.RestoreDeleted })]
    [TestCase(ContentLifecycleAction.Redact, false, new[] { ContentPermissions.Redact })]
    [TestCase(ContentLifecycleAction.Purge, false, new[] { ContentPermissions.Purge })]
    [TestCase(ContentLifecycleAction.CreateVariant, false, new[] { ContentPermissions.Create })]
    [TestCase(ContentLifecycleAction.Revert, false, new[] { ContentPermissions.Restore, ContentPermissions.Publish })]
    [TestCase(ContentLifecycleAction.Discard, false, new[] { ContentPermissions.Edit, ContentPermissions.Publish })]
    [TestCase(ContentLifecycleAction.Submit, false, new[] { ContentPermissions.Submit })]
    [TestCase(ContentLifecycleAction.Approve, false, new[] { ContentPermissions.Approve })]
    [TestCase(ContentLifecycleAction.Reject, false, new[] { ContentPermissions.Reject })]
    public void PermissionsFor_MapsEachAction(ContentLifecycleAction action, bool isCreate, string[] expected)
        => Assert.That(PermissionLifecycleGuard.PermissionsFor(action, isCreate), Is.EqualTo(expected));

    // ─── review ────────────────────────────────────────────────────────────────

    private static readonly ContentActor SystemAdmin = new(Guid.NewGuid(),
        new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "u2"), new Claim(PermissionSubject.SystemAdminClaim, "true")], "Cookies")), false);

    private PermissionLifecycleGuard ReviewGuard(bool requiresApproval = true)
    {
        var review = Substitute.For<WebWayCMS.Data.Services.Review.IContentReviewPolicy>();
        review.RequiresApproval("contentzoneitems").Returns(requiresApproval);
        return new PermissionLifecycleGuard(_permissions, _ancestry, review: review);
    }

    private void ItemIs(ContentVersionState state, string? author = "u9")
        => _ancestry.DescribeAsync(Item, Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new ContentItemFacts("u9", state, [Zone], author));

    [TestCase(ContentVersionState.Draft)]
    [TestCase(ContentVersionState.InReview)]
    public async Task CheckAsync_PublishOfAnUnapprovedDraft_OfATypeNeedingApproval_IsDenied(ContentVersionState state)
    {
        ItemIs(state);

        var decision = await ReviewGuard().CheckAsync(Request(ContentLifecycleAction.Publish, Item, Page));

        Assert.Multiple(() =>
        {
            Assert.That(decision.Allowed, Is.False);
            Assert.That(decision.Reason, Is.EqualTo(PermissionLifecycleGuard.ApprovalRequiredMessage));
            Assert.That(_asked, Is.Empty, "no rule can lift it");
        });
    }

    [Test]
    public async Task CheckAsync_PublishOfAnItemNotSavedYet_OfATypeNeedingApproval_IsDenied()
        => Assert.That((await ReviewGuard().CheckAsync(Request(ContentLifecycleAction.Publish, null, Page))).Reason,
            Is.EqualTo(PermissionLifecycleGuard.ApprovalRequiredMessage));

    [TestCase(ContentVersionState.Approved)]
    [TestCase(ContentVersionState.Published)]
    public async Task CheckAsync_PublishOfAnApprovedOrLiveDraft_AsksThePublishPermission(ContentVersionState state)
    {
        ItemIs(state);

        var decision = await ReviewGuard().CheckAsync(Request(ContentLifecycleAction.Publish, Item, Page));

        Assert.Multiple(() =>
        {
            Assert.That(decision.Allowed, Is.True);
            Assert.That(_asked.Select(a => a.Request.Permission), Is.EqualTo(new[] { ContentPermissions.Publish }));
        });
    }

    [Test]
    public async Task CheckAsync_PublishOfADraft_WhenTheTypeNeedsNoApproval_OrBySystemAdmin_IsAsked()
    {
        ItemIs(ContentVersionState.Draft);

        var plain = await ReviewGuard(requiresApproval: false).CheckAsync(Request(ContentLifecycleAction.Publish, Item, Page));
        var admin = await ReviewGuard().CheckAsync(Request(ContentLifecycleAction.Publish, Item, Page, SystemAdmin));
        var noPolicy = await Guard().CheckAsync(Request(ContentLifecycleAction.Publish, Item, Page));

        Assert.That(new[] { plain.Allowed, admin.Allowed, noPolicy.Allowed }, Is.All.True);
    }

    [Test]
    public async Task CheckAsync_PublishOfADraft_ByASystemAdminsLimitedToken_StillNeedsApproval()
    {
        ItemIs(ContentVersionState.Draft);
        var limited = new ContentActor(Guid.NewGuid(), new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "u2"),
                new Claim(PermissionSubject.SystemAdminClaim, "true"),
                new Claim(PermissionSubject.TokenPermissionsClaim, ContentPermissions.Publish),
            ], "Bearer")), false);

        var decision = await ReviewGuard().CheckAsync(Request(ContentLifecycleAction.Publish, Item, Page, limited));

        Assert.That(decision.Reason, Is.EqualTo(PermissionLifecycleGuard.ApprovalRequiredMessage));
    }

    [Test]
    public async Task CheckAsync_ApprovingOnesOwnChange_AlsoNeedsApproveOwn()
    {
        ItemIs(ContentVersionState.InReview, author: "u1");

        await Guard().CheckAsync(Request(ContentLifecycleAction.Approve, Item, Page));

        Assert.That(_asked.Select(a => a.Request.Permission),
            Is.EqualTo(new[] { ContentPermissions.Approve, ContentPermissions.ApproveOwn }));
    }

    [TestCase("u9")]
    [TestCase(null)]
    public async Task CheckAsync_ApprovingAnothersOrTheSystemsChange_NeedsOnlyApprove(string? author)
    {
        ItemIs(ContentVersionState.InReview, author);

        await Guard().CheckAsync(Request(ContentLifecycleAction.Approve, Item, Page));

        Assert.That(_asked.Select(a => a.Request.Permission), Is.EqualTo(new[] { ContentPermissions.Approve }));
    }

    [Test]
    public async Task CheckAsync_ApprovalByAnAnonymousActor_IsNoOwnApproval()
    {
        ItemIs(ContentVersionState.InReview, author: null);
        var anonymous = new ContentActor(Guid.NewGuid(), new ClaimsPrincipal(new ClaimsIdentity()), false);

        await Guard().CheckAsync(Request(ContentLifecycleAction.Approve, Item, Page, anonymous));

        Assert.That(_asked.Select(a => a.Request.Permission), Is.EqualTo(new[] { ContentPermissions.Approve }));
    }

    [Test]
    public void NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PermissionLifecycleGuard(null!, _ancestry), Throws.ArgumentNullException);
            Assert.That(() => new PermissionLifecycleGuard(_permissions, null!), Throws.ArgumentNullException);
            Assert.That(() => Guard().CheckAsync(null!), Throws.ArgumentNullException);
        });
    }
}
