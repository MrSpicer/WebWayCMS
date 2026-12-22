using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Review;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Core.Tests;

/// <summary>Which review actions an item's edit form offers.</summary>
[TestFixture]
public class ContentReviewActionsTests
{
    private readonly Guid _node = Guid.NewGuid();
    private IContentLifecycle _lifecycle = null!;
    private IContentReviewPolicy _review = null!;
    private IContentAncestry _ancestry = null!;
    private readonly HashSet<ContentLifecycleAction> _denied = [];

    [SetUp]
    public void SetUp()
    {
        _denied.Clear();
        _lifecycle = Substitute.For<IContentLifecycle>();
        _lifecycle.AuthorizeAsync(Arg.Any<ContentOperation>(), Arg.Any<CancellationToken>())
            .Returns(call => _denied.Contains(call.Arg<ContentOperation>().Action) ? ContentGuardDecision.Deny("no") : ContentGuardDecision.Allow);
        _review = Substitute.For<IContentReviewPolicy>();
        _review.RequiresApproval("pages").Returns(true);
        _ancestry = Substitute.For<IContentAncestry>();
    }

    private void DraftIs(ContentVersionState state)
        => _ancestry.DescribeAsync(_node, Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new ContentItemFacts(null, state, []));

    private IServiceProvider Services(bool lifecycle = true, bool review = true, bool ancestry = true, IContentVariantScope? variants = null)
    {
        var services = new ServiceCollection();
        if (lifecycle) services.AddSingleton(_lifecycle);
        if (review) services.AddSingleton(_review);
        if (ancestry) services.AddSingleton(_ancestry);
        if (variants != null) services.AddSingleton(variants);
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task ForAsync_ADraftOfATypeNeedingApproval_OffersSubmitAndApprove_NotReject()
    {
        DraftIs(ContentVersionState.Draft);

        var offer = await ContentReviewActions.ForAsync(Services(), "pages", _node);

        Assert.That(offer, Is.EqualTo(new ContentReviewOffer(Submit: true, Approve: true, Reject: false, HidePublish: false)));
    }

    [Test]
    public async Task ForAsync_ADraftInReview_OffersApproveAndReject_AndHidesAPublishTheGateRefuses()
    {
        DraftIs(ContentVersionState.InReview);
        _denied.Add(ContentLifecycleAction.Publish);

        var offer = await ContentReviewActions.ForAsync(Services(), "pages", _node);

        Assert.That(offer, Is.EqualTo(new ContentReviewOffer(Submit: true, Approve: true, Reject: true, HidePublish: true)));
    }

    [Test]
    public async Task ForAsync_HidePublish_AsksAboutTheDraftASaveStarts()
    {
        DraftIs(ContentVersionState.Approved);

        await ContentReviewActions.ForAsync(Services(), "pages", _node);

        await _lifecycle.Received(1).AuthorizeAsync(new ContentOperation(ContentLifecycleAction.Publish, "pages", null), Arg.Any<CancellationToken>());
        await _lifecycle.DidNotReceive().AuthorizeAsync(new ContentOperation(ContentLifecycleAction.Publish, "pages", _node), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ForAsync_AnApprovedDraft_OffersReject_NotApprove()
    {
        DraftIs(ContentVersionState.Approved);

        var offer = await ContentReviewActions.ForAsync(Services(), "pages", _node);

        Assert.That((offer.Approve, offer.Reject), Is.EqualTo((false, true)));
    }

    [Test]
    public async Task ForAsync_ActionsTheGateRefuses_AreNotOffered()
    {
        DraftIs(ContentVersionState.InReview);
        _denied.UnionWith([ContentLifecycleAction.Submit, ContentLifecycleAction.Approve, ContentLifecycleAction.Reject]);

        var offer = await ContentReviewActions.ForAsync(Services(), "pages", _node);

        Assert.That(offer, Is.EqualTo(new ContentReviewOffer(false, false, false, false)));
    }

    [Test]
    public async Task ForAsync_ANewItem_OffersOnlySaveAndSubmit()
    {
        var offer = await ContentReviewActions.ForAsync(Services(), "pages", null);

        Assert.That(offer, Is.EqualTo(new ContentReviewOffer(Submit: true, Approve: false, Reject: false, HidePublish: false)));
    }

    [Test]
    public async Task ForAsync_ATypeNeedingNoApproval_OffersReviewOnlyForADraftAlreadyInReview()
    {
        DraftIs(ContentVersionState.Draft);
        var draft = await ContentReviewActions.ForAsync(Services(), "articles", _node);
        DraftIs(ContentVersionState.InReview);
        var inReview = await ContentReviewActions.ForAsync(Services(), "articles", _node);

        Assert.Multiple(() =>
        {
            Assert.That(draft, Is.SameAs(ContentReviewOffer.None));
            Assert.That(inReview, Is.EqualTo(new ContentReviewOffer(Submit: false, Approve: true, Reject: true, HidePublish: false)));
        });
    }

    [Test]
    public async Task ForAsync_ReadsTheDraftInTheAmbientVariant()
    {
        var variants = Substitute.For<IContentVariantScope>();
        variants.Current.Returns(new ContentVariant("fr", string.Empty));
        DraftIs(ContentVersionState.Draft);

        await ContentReviewActions.ForAsync(Services(variants: variants), "pages", _node);

        await _ancestry.Received(1).DescribeAsync(_node, new ContentVariant("fr", string.Empty), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ForAsync_WithoutTheGateThePolicyOrTheAncestry_OffersWhatItCan()
    {
        var noGate = await ContentReviewActions.ForAsync(Services(lifecycle: false), "pages", _node);
        var noPolicy = await ContentReviewActions.ForAsync(Services(review: false, ancestry: false), "pages", _node);
        var noAncestry = await ContentReviewActions.ForAsync(Services(ancestry: false), "pages", _node);

        Assert.Multiple(() =>
        {
            Assert.That(noGate, Is.SameAs(ContentReviewOffer.None));
            Assert.That(noPolicy, Is.SameAs(ContentReviewOffer.None));
            Assert.That(noAncestry, Is.EqualTo(new ContentReviewOffer(Submit: true, Approve: false, Reject: false, HidePublish: false)));
        });
    }

    [Test]
    public void ForAsync_NoServices_Throws()
        => Assert.That(() => ContentReviewActions.ForAsync(null!, "pages", _node), Throws.ArgumentNullException);
}
