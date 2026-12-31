using System.Security.Claims;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>Which changed fields the field rules refuse.</summary>
[TestFixture]
public class ContentFieldGuardTests
{
    private static readonly Guid Item = Guid.NewGuid();
    private IPermissionService _permissions = null!;
    private IContentAncestry _ancestry = null!;
    private IContentActorContext _actors = null!;
    private IContentWriteHandlerRegistry _handlers = null!;
    private List<PermissionRequest> _asked = null!;
    private HashSet<string> _refusedFields = null!;

    [SetUp]
    public void SetUp()
    {
        _asked = [];
        _refusedFields = new HashSet<string>(StringComparer.Ordinal) { "answer", "title" };
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckManyAsync(Arg.Any<IReadOnlyList<PermissionRequest>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var requests = call.Arg<IReadOnlyList<PermissionRequest>>();
            _asked.AddRange(requests);
            return requests.Select(r => new PermissionDecision(!_refusedFields.Contains(r.Field!), PermissionDecisionReason.Rule)).ToList();
        });
        _ancestry = Substitute.For<IContentAncestry>();
        _ancestry.DescribeAsync(Item, Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new ContentItemFacts("u9", ContentVersionState.Draft, [Guid.Empty]));
        _actors = Substitute.For<IContentActorContext>();
        _actors.Current.Returns(new ContentActor(Guid.NewGuid(),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Cookies")), false));
        var faqs = Substitute.For<IContentWriteHandler>();
        faqs.CreateEmptyUpsertViewModel().Returns(_ => new FixtureFaqUpsertViewModel());
        _handlers = Substitute.For<IContentWriteHandlerRegistry>();
        _handlers.GetHandler(Arg.Any<string>()).Returns((IContentWriteHandler?)null);
        _handlers.GetHandler("faqs").Returns(faqs);
    }

    private ContentFieldGuard Guard(bool withRegistry = true)
    {
        var services = new ServiceCollection();
        if (withRegistry)
            services.AddSingleton(_handlers);
        var variants = new ContentVariantScope();
        return new ContentFieldGuard(_permissions, _ancestry, _actors, services.BuildServiceProvider(), variants);
    }

    [Test]
    public async Task RefusalAsync_NamesTheChangedFieldsTheActorMayNotEdit()
    {
        var before = new FixtureFaqUpsertViewModel { Title = "Q", Answer = "old", RelatedFaqIds = [Guid.Empty], IsHidden = false };
        var after = new FixtureFaqUpsertViewModel { Title = "Q", Answer = "new", RelatedFaqIds = [Guid.Empty], IsHidden = true };

        var refusal = await Guard().RefusalAsync("faqs", Item, before, after);

        Assert.Multiple(() =>
        {
            Assert.That(refusal, Is.EqualTo("You are not allowed to change Answer."));
            Assert.That(_asked.Select(r => r.Field), Is.EquivalentTo(new[] { "isHidden", "answer" }));
            Assert.That(_asked.All(r => r.Permission == ContentPermissions.Edit && r.ContentType == "faqs" && r.NodeId == Item));
            Assert.That(_asked[0].CreatedBy, Is.EqualTo("u9"));
            Assert.That(_asked[0].State, Is.EqualTo(ContentVersionState.Draft));
        });
    }

    [Test]
    public async Task RefusalAsync_ComparesAStoredRow_ByItsVersionsSharedFieldsToo()
    {
        var current = new FixtureFaqDTO { Answer = "a", Version = new ContentVersion { Title = "Now" } };
        var historical = new FixtureFaqDTO { Answer = "a", Version = new ContentVersion { Title = "Then" } };

        Assert.That(await Guard().RefusalAsync("faqs", Item, current, historical), Is.EqualTo("You are not allowed to change Title."));
    }

    [Test]
    public async Task RefusalAsync_ANewItemPlacedInAParent_IsAskedUnderItAndItsParents()
    {
        var parent = Guid.NewGuid();
        var root = Guid.NewGuid();
        _ancestry.AncestorsAsync(parent, Arg.Any<CancellationToken>()).Returns([root]);
        var item = new FixtureFaqDTO { Answer = "a", Version = new ContentVersion { Title = "Q" } };
        item.Version.SetRelation("Topic", Guid.NewGuid(), RelationKind.Reference);
        item.Version.SetRelation("Parent", parent, RelationKind.Containment);

        await Guard().RefusalAsync("faqs", null, null, item);

        Assert.That(_asked, Is.Not.Empty);
        Assert.That(_asked.All(r => r.NodeId == null && r.Ancestors.SequenceEqual(new[] { parent, root })));
    }

    [Test]
    public async Task RefusalAsync_ANewItemsForm_IsAskedUnderTheParentItNames()
    {
        var (parent, root) = (Guid.NewGuid(), Guid.NewGuid());
        _ancestry.AncestorsAsync(parent, Arg.Any<CancellationToken>()).Returns([root]);
        var handler = Substitute.For<IContentWriteHandler>();
        handler.CreateEmptyUpsertViewModel().Returns(_ => new FixtureInvariantUpsertViewModel());
        _handlers.GetHandler("things").Returns(handler);

        await Guard().RefusalAsync("things", null, null, new FixtureInvariantUpsertViewModel { Title = "Q", ParentId = parent });

        Assert.That(_asked, Is.Not.Empty);
        Assert.That(_asked.All(r => r.Ancestors.SequenceEqual(new[] { parent, root })));
    }

    [Test]
    public async Task RefusalAsync_ANewItem_IsTheActorsOwn_ComparedWithTheEmptyForm()
    {
        _refusedFields.Clear();

        var refusal = await Guard().RefusalAsync("faqs", null, null, new FixtureFaqUpsertViewModel { Title = "Q" });

        Assert.Multiple(() =>
        {
            Assert.That(refusal, Is.Null);
            Assert.That(_asked.All(r => r.CreatedBy == "u1" && r.NodeId == null));
        });
        await _ancestry.DidNotReceive().DescribeAsync(Arg.Any<Guid>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RefusalAsync_NothingChanged_TheSystem_OrAnUnknownType_AskNothing()
    {
        var same = new FixtureFaqUpsertViewModel { Title = "Q", Answer = "a" };
        var other = new FixtureFaqUpsertViewModel { Title = "R", Answer = "b" };

        var unchanged = await Guard().RefusalAsync("faqs", Item, same, new FixtureFaqUpsertViewModel { Title = "Q", Answer = "a" });
        var unknown = await Guard().RefusalAsync("pages", Item, same, other);
        var noRegistry = await Guard(withRegistry: false).RefusalAsync("faqs", Item, same, other);
        _actors.Current.Returns(ContentActor.System);
        var system = await Guard().RefusalAsync("faqs", Item, same, other);

        Assert.That(new[] { unchanged, unknown, noRegistry, system }, Is.All.Null);
        await _permissions.DidNotReceive().CheckManyAsync(Arg.Any<IReadOnlyList<PermissionRequest>>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void NullArguments_Throw()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentFieldGuard(null!, _ancestry, _actors, services), Throws.ArgumentNullException);
            Assert.That(() => new ContentFieldGuard(_permissions, null!, _actors, services), Throws.ArgumentNullException);
            Assert.That(() => new ContentFieldGuard(_permissions, _ancestry, null!, services), Throws.ArgumentNullException);
            Assert.That(() => new ContentFieldGuard(_permissions, _ancestry, _actors, null!), Throws.ArgumentNullException);
            Assert.That(() => Guard().RefusalAsync(" ", Item, null, new object()), Throws.ArgumentException);
            Assert.That(() => Guard().RefusalAsync("faqs", Item, null, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void RefusalMessage_JoinsTheFieldNames()
        => Assert.That(ContentFieldGuard.RefusalMessage(["Title", "Answer"]), Is.EqualTo("You are not allowed to change Title, Answer."));
}
