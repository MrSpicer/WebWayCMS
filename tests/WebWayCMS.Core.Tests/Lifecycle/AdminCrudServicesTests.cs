using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests.Lifecycle;

[TestFixture]
public class ContentWriteServicesTests
{
    [Test]
    public void Ctor_NullRequiredServices_Throw()
    {
        var scope = Substitute.For<IChangeSetScope>();
        var binder = Substitute.For<IRelationBinder>();
        var deletes = Substitute.For<IContentDeleteService>();

        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentWriteServices(null!, binder, deletes), Throws.ArgumentNullException);
            Assert.That(() => new ContentWriteServices(scope, null!, deletes), Throws.ArgumentNullException);
            Assert.That(() => new ContentWriteServices(scope, binder, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Ctor_KeepsTheServices_AndFallsBackToThePassThroughGate()
    {
        var scope = Substitute.For<IChangeSetScope>();
        var binder = Substitute.For<IRelationBinder>();
        var deletes = Substitute.For<IContentDeleteService>();
        var lifecycle = Substitute.For<IContentLifecycle>();

        var withGate = new ContentWriteServices(scope, binder, deletes, lifecycle);
        var without = new ContentWriteServices(scope, binder, deletes);

        Assert.Multiple(() =>
        {
            Assert.That(withGate.ChangeSetScope, Is.SameAs(scope));
            Assert.That(withGate.RelationBinder, Is.SameAs(binder));
            Assert.That(withGate.Deletes, Is.SameAs(deletes));
            Assert.That(withGate.Lifecycle, Is.SameAs(lifecycle));
            Assert.That(without.Lifecycle, Is.SameAs(PassThroughContentLifecycle.Instance));
        });
    }
}
