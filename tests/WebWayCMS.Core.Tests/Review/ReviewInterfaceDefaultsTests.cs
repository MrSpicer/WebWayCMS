using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Core.Tests.Review;

[TestFixture]
public class ReviewInterfaceDefaultsTests
{
    [Test]
    public async Task IAdminCrudHandler_ReviewDefaults_AreUnsupported_AndOpenNothing()
    {
        IAdminCrudHandler handler = new MinimalHandler();

        var reviewed = await handler.ReviewAsync(Guid.NewGuid(), ContentLifecycleAction.Submit);

        Assert.Multiple(() =>
        {
            Assert.That(reviewed.Success, Is.False);
            Assert.That(reviewed.ErrorMessage, Is.EqualTo("Review is not supported."));
            Assert.That(handler.OpenDraftForReviewAsync(Guid.NewGuid(), "n").IsCompletedSuccessfully, Is.True);
        });
    }
}
