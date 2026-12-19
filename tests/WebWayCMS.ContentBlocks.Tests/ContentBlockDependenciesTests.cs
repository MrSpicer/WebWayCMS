using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Models.ContentBlock;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentBlockDependenciesTests
{
    private readonly IContentStore<ContentBlockDTO> _store = Substitute.For<IContentStore<ContentBlockDTO>>();
    private readonly ContentWriteServices _services =
        new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes());
    private readonly IMapper _mapper = Substitute.For<IMapper>();

    [Test]
    public void Constructors_NullDependency_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentBlockReader(null!, _mapper), Throws.ArgumentNullException);
            Assert.That(() => new ContentBlockReader(_store, null!), Throws.ArgumentNullException);
            Assert.That(() => new ContentBlockAdminHandler(new ContentBlockModel(_store, _mapper, _services), _store, null!), Throws.ArgumentNullException);
        });
    }
}
