using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class ContentLifecycleRequestTests
{
    [Test]
    public void For_CopiesTheOperation_AndAddsTheActor()
    {
        var node = Guid.NewGuid();
        var root = Guid.NewGuid();

        var request = ContentLifecycleRequest.For(
            new ContentOperation(ContentLifecycleAction.Move, "contentzoneitems", node, root), ContentActor.System);

        Assert.That(request, Is.EqualTo(
            new ContentLifecycleRequest(ContentLifecycleAction.Move, "contentzoneitems", node, root, ContentActor.System)));
    }
}
