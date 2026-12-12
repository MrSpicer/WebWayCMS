using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class DefaultContentActorContextTests
{
    [Test]
    public void Current_IsAnonymous_OutsideASystemScope_AndTheSystemInsideOne()
    {
        var actors = new DefaultContentActorContext();

        Assert.That(actors.Current, Is.SameAs(ContentActor.Anonymous));
        using (actors.UseSystem())
            Assert.That(actors.Current, Is.SameAs(ContentActor.System));
        Assert.That(actors.Current, Is.SameAs(ContentActor.Anonymous));
    }

    [Test]
    public void SystemAndAnonymous_CarryNoUser()
        => Assert.Multiple(() =>
        {
            Assert.That(ContentActor.System, Is.EqualTo(new ContentActor(null, null, true)));
            Assert.That(ContentActor.Anonymous, Is.EqualTo(new ContentActor(null, null, false)));
        });
}
