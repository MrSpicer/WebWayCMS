using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>A purge without the Purge permission: by who may empty the bin, or by the owner of all it deletes.</summary>
[TestFixture]
public class PermissionLifecyclePurgeTests
{
    private static readonly ContentActor Author = new(Guid.NewGuid(),
        new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Cookies")), false);

    private IPermissionService _permissions = null!;
    private IContentAncestry _ancestry = null!;
    private IRecycleBinStore _bin = null!;
    private RecycleBinEntryDTO _entry = null!;
    private Guid _page;
    private Guid _zone;
    private Guid _widget;
    private Guid _child;
    private bool _mayEmpty;

    [SetUp]
    public void SetUp()
    {
        _mayEmpty = false;
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var permission = call.Arg<PermissionRequest>().Permission;
            var allowed = permission == KernelPermissions.EmptyRecycleBin ? _mayEmpty : permission != ContentPermissions.Purge;
            return new PermissionDecision(allowed, PermissionDecisionReason.Rule);
        });
        _ancestry = Substitute.For<IContentAncestry>();
        _ancestry.DescribeAsync(Arg.Any<Guid>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>()).Returns(ContentItemFacts.None);
        (_page, _zone, _widget, _child) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        _entry = new RecycleBinEntryDTO { Id = Guid.NewGuid(), NodeId = _page, ContentTypeKey = "pages", Title = "Page" };
        _bin = Substitute.For<IRecycleBinStore>();
        _bin.GetAsync(_entry.Id, Arg.Any<CancellationToken>()).Returns(_entry);
        _bin.GetMemberTypesAsync(_entry, Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, string>
        {
            [_page] = "pages", [_zone] = "contentzones", [_widget] = "contentzoneitems", [_child] = "pages",
        });
    }

    private void Created(params (Guid Node, string? By)[] items)
        => _ancestry.DescribeManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(items.ToDictionary(i => i.Node, i => new ContentItemFacts(i.By, ContentVersionState.Draft, [])));

    private Task<ContentGuardDecision> PurgeAsync(Guid? entryId = null, ContentActor? actor = null, IRecycleBinStore? bin = null)
        => new PermissionLifecycleGuard(_permissions, _ancestry, bin: bin ?? _bin).CheckAsync(new ContentLifecycleRequest(
            ContentLifecycleAction.Purge, "pages", _page, null, actor ?? Author, RecycleBinEntryId: entryId ?? _entry.Id));

    [Test]
    public async Task Purge_WithoutPurge_ByTheAuthorOfEveryContentItem_IsAllowed_ZonesAndWidgetsCountAsThePages()
    {
        Created((_page, "u1"), (_child, "U1"));

        Assert.That((await PurgeAsync()).Allowed, Is.True);
        await _ancestry.Received(1).DescribeManyAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.OrderBy(i => i).SequenceEqual(new[] { _page, _child }.OrderBy(i => i))),
            Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Purge_WithoutPurge_WhenSomeoneElseMadeOneItem_IsRefused()
    {
        Created((_page, "u1"), (_child, "u2"));

        var decision = await PurgeAsync();

        Assert.That((decision.Allowed, decision.Reason), Is.EqualTo((false, (string?)ContentLifecycle.DeniedMessage(ContentLifecycleAction.Purge))));
    }

    [Test]
    public async Task Purge_WithoutPurge_ByWhoMayEmptyTheBin_IsAllowed()
    {
        _mayEmpty = true;
        Created();

        Assert.That((await PurgeAsync()).Allowed, Is.True);
    }

    [Test]
    public async Task Purge_OfATranslation_LooksAtItsItemOnly()
    {
        _entry.Culture = "fr";
        Created((_page, "u1"));

        Assert.That((await PurgeAsync()).Allowed, Is.True);
        await _bin.DidNotReceive().GetMemberTypesAsync(Arg.Any<RecycleBinEntryDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Purge_WithoutPurge_IsRefused_WithNoUserBinEntryOrMembers()
    {
        Created();
        var noUser = new ContentActor(null, new ClaimsPrincipal(new ClaimsIdentity()), false);
        var empty = Substitute.For<IRecycleBinStore>();
        empty.GetAsync(_entry.Id, Arg.Any<CancellationToken>()).Returns(_entry);
        empty.GetMemberTypesAsync(_entry, Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, string>());

        Assert.Multiple(async () =>
        {
            Assert.That((await PurgeAsync(actor: noUser)).Allowed, Is.False, "no user");
            Assert.That((await new PermissionLifecycleGuard(_permissions, _ancestry).CheckAsync(new ContentLifecycleRequest(
                ContentLifecycleAction.Purge, "pages", _page, null, Author, RecycleBinEntryId: _entry.Id))).Allowed, Is.False, "no bin");
            Assert.That((await new PermissionLifecycleGuard(_permissions, _ancestry, bin: _bin).CheckAsync(new ContentLifecycleRequest(
                ContentLifecycleAction.Purge, "pages", _page, null, Author))).Allowed, Is.False, "no entry named");
            Assert.That((await PurgeAsync(entryId: Guid.NewGuid())).Allowed, Is.False, "not in the bin");
            Assert.That((await PurgeAsync(bin: empty)).Allowed, Is.False, "no members left");
        });
    }

    [Test]
    public async Task Delete_WithoutDelete_IsNotAPurge()
    {
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.Rule));

        var decision = await new PermissionLifecycleGuard(_permissions, _ancestry, bin: _bin).CheckAsync(new ContentLifecycleRequest(
            ContentLifecycleAction.Delete, "pages", _page, null, Author, RecycleBinEntryId: _entry.Id));

        Assert.That(decision.Allowed, Is.False);
        await _bin.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
