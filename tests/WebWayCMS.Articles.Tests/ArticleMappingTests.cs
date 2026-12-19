using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Article;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ArticleMappingTests
{
    private readonly IMapper _mapper = TestSupport.CreateMapper();

    [Test]
    public void Map_ArticleDto_ToViewModels_FullAndDefaults()
    {
        var full = new ArticleDTO
        {
            Body = "b",
            AuthorName = "a",
            Summary = "sum",
            Version = new ContentVersion
            {
                Node = new ContentNode { Id = Guid.NewGuid(), CreatedUtc = DateTime.UtcNow },
                Title = "T",
                Slug = "s",
                PublishStartUtc = DateTime.UtcNow
            }
        };
        var defaults = new ArticleDTO
        {
            Body = "b",
            AuthorName = "a",
            Summary = "s",
            Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() }, Title = "T", Slug = null! }
        };

        Assert.Multiple(() =>
        {
            Assert.That(_mapper.Map<ArticleViewModel>(full).Body, Is.EqualTo("b"));
            Assert.That(_mapper.Map<ArticleUpsertViewModel>(full).PublicationDate, Is.Not.Null);
            Assert.That(_mapper.Map<ArticleUpsertViewModel>(defaults).PublicationDate, Is.Null);
            Assert.That(_mapper.Map<ArticleUpsertViewModel>(defaults).Slug, Is.Empty);
        });
    }

    [Test]
    public void Map_ArticleUpsert_ToDto_EmptyNodeIdAndDefaults()
    {
        var vm = new ArticleUpsertViewModel
        {
            NodeId = Guid.Empty,
            Title = null!,
            Slug = null!,
            Body = null!,
            AuthorName = null!,
            Summary = null!,
            PublicationDate = new DateTime(2024, 1, 1),
            PublicationEndDate = new DateTime(2024, 2, 1)
        };

        var dto = _mapper.Map<ArticleDTO>(vm);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Version.Node.Id, Is.EqualTo(Guid.Empty));
            Assert.That(dto.Version.PublishEndUtc, Is.Not.Null);
            Assert.That(dto.Version.PublishStartUtc!.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(dto.Body, Is.Empty);
            Assert.That(dto.AuthorName, Is.Empty);
            Assert.That(dto.Summary, Is.Empty);
        });
    }

    [Test]
    public void Map_ArticleList_AllDirections()
    {
        var full = new ArticleListDTO
        {
            Version = new ContentVersion
            {
                Node = new ContentNode { Id = Guid.NewGuid(), CreatedUtc = DateTime.UtcNow },
                Title = "T",
                Slug = "s",
                PublishStartUtc = DateTime.UtcNow
            }
        };
        var defaults = new ArticleListDTO
        {
            Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() }, Title = "T", Slug = null! }
        };

        Assert.Multiple(() =>
        {
            Assert.That(_mapper.Map<ArticleListUpsertViewModel>(full).PublicationDate, Is.Not.Null);
            Assert.That(_mapper.Map<ArticleListUpsertViewModel>(defaults).PublicationDate, Is.Null);
            Assert.That(_mapper.Map<ArticleListItemViewModel>(full).Title, Is.EqualTo("T"));
            Assert.That(_mapper.Map<ArticleListItemViewModel>(defaults).Slug, Is.Empty);
        });

        var vm = new ArticleListUpsertViewModel { NodeId = null, Title = null!, Slug = null! };
        Assert.That(_mapper.Map<ArticleListDTO>(vm).Version.Node.Id, Is.EqualTo(Guid.Empty));
    }

    [Test]
    public void ArticleDTO_ToUpsertViewModel_DecodesEscapedSlug()
    {
        var dto = new ArticleDTO
        {
            Version = new ContentVersion
            {
                Node = new ContentNode { Id = Guid.NewGuid() },
                Title = "Hello World",
                Slug = Uri.EscapeDataString("hello world")
            }
        };

        var vm = _mapper.Map<ArticleUpsertViewModel>(dto);

        Assert.That(vm.Slug, Is.EqualTo("hello world"));
    }
}
