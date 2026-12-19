using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Models.Article;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ArticleDependenciesTests
{
    private readonly IContentStore<ArticleDTO> _articles = Substitute.For<IContentStore<ArticleDTO>>();
    private readonly IContentStore<ArticleListDTO> _lists = Substitute.For<IContentStore<ArticleListDTO>>();
    private readonly ContentWriteServices _services =
        new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes());
    private readonly IMapper _mapper = Substitute.For<IMapper>();

    [Test]
    public void Constructors_NullDependency_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ArticleReader(null!, _lists, _mapper), Throws.ArgumentNullException);
            Assert.That(() => new ArticleReader(_articles, null!, _mapper), Throws.ArgumentNullException);
            Assert.That(() => new ArticleReader(_articles, _lists, null!), Throws.ArgumentNullException);
            Assert.That(() => new ArticleAdminHandler(new ArticleModel(_articles, _mapper, _services), _articles, _lists, null!), Throws.ArgumentNullException);
            Assert.That(() => new ArticleListAdminHandler(new ArticleListModel(_lists, _mapper, _services), _lists, _articles, null!), Throws.ArgumentNullException);
        });
    }
}
