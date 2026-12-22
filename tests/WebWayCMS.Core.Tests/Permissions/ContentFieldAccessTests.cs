using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>Which form fields a user may not see, or may see but not change.</summary>
[TestFixture]
public class ContentFieldAccessTests
{
    private static readonly Guid Item = Guid.NewGuid();
    private IPermissionService _permissions = null!;
    private IContentAncestry _ancestry = null!;
    private IContentActorContext _actors = null!;
    private List<PermissionRequest> _asked = null!;
    private HashSet<(string Permission, string Field)> _refused = null!;

    [SetUp]
    public void SetUp()
    {
        _asked = [];
        _refused = [(ContentPermissions.View, "answer"), (ContentPermissions.Edit, "answer"), (ContentPermissions.Edit, "title")];
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckManyAsync(Arg.Any<IReadOnlyList<PermissionRequest>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var requests = call.Arg<IReadOnlyList<PermissionRequest>>();
            _asked.AddRange(requests);
            return requests.Select(r => new PermissionDecision(!_refused.Contains((r.Permission, r.Field!)), PermissionDecisionReason.Rule)).ToList();
        });
        _ancestry = Substitute.For<IContentAncestry>();
        _ancestry.DescribeAsync(Item, Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new ContentItemFacts("u9", ContentVersionState.Published, [Guid.Empty]));
        _actors = Substitute.For<IContentActorContext>();
        _actors.Current.Returns(new ContentActor(Guid.NewGuid(),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Cookies")), false));
    }

    private ContentFieldAccess Access(IContentVariantScope? variants = null) => new(_permissions, _ancestry, _actors, variants);

    [Test]
    public async Task ForFormAsync_HidesWhatMayNotBeViewed_LocksWhatMayNotBeEdited()
    {
        var variants = new ContentVariantScope();
        using var _ = variants.Use(new ContentVariant("fr", null));

        var access = await Access(variants).ForFormAsync("faqs", Item, typeof(FixtureFaqUpsertViewModel));

        Assert.Multiple(() =>
        {
            Assert.That(access.Hidden, Is.EqualTo(new[] { nameof(FixtureFaqUpsertViewModel.Answer) }));
            Assert.That(access.ReadOnly, Is.EqualTo(new[] { nameof(FixtureFaqUpsertViewModel.Title) }));
            Assert.That(_asked.All(r => r.ContentType == "faqs" && r.NodeId == Item && r.CreatedBy == "u9"
                && r.State == ContentVersionState.Published && r.Culture == "fr"));
            Assert.That(_asked.Select(r => r.Permission).Distinct(), Is.EquivalentTo(new[] { ContentPermissions.View, ContentPermissions.Edit }));
        });
    }

    [Test]
    public async Task ForFormAsync_ANewItem_IsTheUsersOwn()
    {
        _refused.Clear();

        var access = await Access().ForFormAsync("faqs", null, typeof(FixtureFaqUpsertViewModel));

        Assert.Multiple(() =>
        {
            Assert.That(access.Hidden, Is.Empty);
            Assert.That(access.ReadOnly, Is.Empty);
            Assert.That(_asked.All(r => r.NodeId == null && r.CreatedBy == "u1" && r.Culture == string.Empty));
        });
        await _ancestry.DidNotReceiveWithAnyArgs().DescribeAsync(default, default, default);
    }

    [Test]
    public async Task ForFormAsync_TheSystemOrAFormWithoutFields_IsOpen()
    {
        var withoutFields = await Access().ForFormAsync("faqs", Item, typeof(object));
        _actors.Current.Returns(ContentActor.System);
        var system = await Access().ForFormAsync("faqs", Item, typeof(FixtureFaqUpsertViewModel));

        Assert.Multiple(() =>
        {
            Assert.That(withoutFields, Is.SameAs(ContentFormFieldAccess.Open));
            Assert.That(system, Is.SameAs(ContentFormFieldAccess.Open));
            Assert.That(_asked, Is.Empty);
        });
    }

    [Test]
    public void NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentFieldAccess(null!, _ancestry, _actors), Throws.ArgumentNullException);
            Assert.That(() => new ContentFieldAccess(_permissions, null!, _actors), Throws.ArgumentNullException);
            Assert.That(() => new ContentFieldAccess(_permissions, _ancestry, null!), Throws.ArgumentNullException);
            Assert.That(() => Access().ForFormAsync(" ", Item, typeof(object)), Throws.ArgumentException);
            Assert.That(() => Access().ForFormAsync("faqs", Item, null!), Throws.ArgumentNullException);
        });
    }
}
