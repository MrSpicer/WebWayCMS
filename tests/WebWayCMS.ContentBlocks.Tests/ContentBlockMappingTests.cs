using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Mapping;
using WebWayCMS.Models.ContentBlock;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentBlockMappingTests
{
    private readonly IMapper _mapper = TestSupport.CreateMapper();

    [Test]
    public void Map_ContentBlockDto_AllTargets_FullAndNull()
    {
        var full = new ContentBlockDTO
        {
            Content = "c",
            Version = new ContentVersion
            {
                Node = new ContentNode { Id = Guid.NewGuid(), CreatedUtc = DateTime.UtcNow },
                Title = "T",
                Slug = "s",
                PublishStartUtc = DateTime.UtcNow,
                VersionNumber = 3
            }
        };
        var nulls = new ContentBlockDTO
        {
            Content = null!,
            Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() }, Title = null!, Slug = null! }
        };

        Assert.Multiple(() =>
        {
            Assert.That(_mapper.Map<ContentBlockViewModel>(full).Content, Is.EqualTo("c"));
            Assert.That(_mapper.Map<ContentBlockViewModel>(nulls).Content, Is.Empty);
            Assert.That(_mapper.Map<ContentBlockUpsertViewModel>(full).Title, Is.EqualTo("T"));
            Assert.That(_mapper.Map<ContentBlockUpsertViewModel>(nulls).Slug, Is.Empty);
            Assert.That(_mapper.Map<ContentBlockItemViewModel>(full).Title, Is.EqualTo("T"));
            Assert.That(_mapper.Map<ContentBlockItemViewModel>(nulls).Slug, Is.Empty);
        });
    }

    [Test]
    public void Map_ContentBlockUpsert_ToDto_NodeIdAndDatesPreserved()
    {
        var id = Guid.NewGuid();
        var vm = new ContentBlockUpsertViewModel
        {
            NodeId = id,
            Title = "T",
            Slug = "slug",
            Content = "c",
            PublicationDate = new DateTime(2024, 1, 1),
            PublicationEndDate = new DateTime(2024, 2, 1)
        };

        var dto = _mapper.Map<ContentBlockDTO>(vm);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Version.Node.Id, Is.EqualTo(id));
            Assert.That(dto.Version.Title, Is.EqualTo("T"));
            Assert.That(dto.Version.Slug, Is.EqualTo("slug"));
            Assert.That(dto.Content, Is.EqualTo("c"));
            Assert.That(dto.Version.PublishStartUtc!.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(dto.Version.PublishEndUtc, Is.Not.Null);
        });
    }

    [Test]
    public void Map_ContentBlockUpsert_ToDto_NullDefaults()
    {
        var vm = new ContentBlockUpsertViewModel
        {
            NodeId = null,
            Title = null!,
            Slug = null!,
            Content = null!,
            PublicationDate = null,
            PublicationEndDate = null
        };

        var dto = _mapper.Map<ContentBlockDTO>(vm);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Version.Node.Id, Is.EqualTo(Guid.Empty));
            Assert.That(dto.Version.Title, Is.Empty);
            Assert.That(dto.Version.Slug, Is.Empty);
            Assert.That(dto.Content, Is.Empty);
            Assert.That(dto.Version.PublishStartUtc, Is.Null);
            Assert.That(dto.Version.PublishEndUtc, Is.Null);
        });
    }

    [Test]
    public void ContentBlockDTO_ToUpsertViewModel_DecodesEscapedSlug()
    {
        var dto = new ContentBlockDTO
        {
            Version = new ContentVersion
            {
                Node = new ContentNode { Id = Guid.NewGuid() },
                Title = "Hello World",
                Slug = Uri.EscapeDataString("hello world")
            }
        };

        var vm = _mapper.Map<ContentBlockUpsertViewModel>(dto);

        Assert.That(vm.Slug, Is.EqualTo("hello world"));
    }
}
