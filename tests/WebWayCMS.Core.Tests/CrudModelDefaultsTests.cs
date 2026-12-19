using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class CrudModelDefaultsTests
{
    [Test]
    public void AContentType_IsPublishable_ByWhoeverMayWriteIt()
    {
        var store = Substitute.For<IContentStore<ContentBlockDTO>>();
        var writes = new MinimalCrudModel(store, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));
        var admin = new MinimalAdminCrudModel(writes, store);

        Assert.Multiple(() =>
        {
            Assert.That(writes.SupportsPublishing, Is.True);
            Assert.That(admin.PublishRoles, Is.EqualTo(admin.WriteRoles));
        });
    }
}
