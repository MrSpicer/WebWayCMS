using NUnit.Framework;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Tests.Review;

[TestFixture]
public class ContentVersionStatesTests
{
    [TestCase(ContentVersionState.Draft, true)]
    [TestCase(ContentVersionState.InReview, true)]
    [TestCase(ContentVersionState.Approved, true)]
    [TestCase(ContentVersionState.Published, false)]
    [TestCase(ContentVersionState.Archived, false)]
    public void IsPending_IsAnUnpublishedDraftInAnyReviewState(ContentVersionState state, bool pending)
        => Assert.That(ContentVersionStates.IsPending(state), Is.EqualTo(pending));
}
