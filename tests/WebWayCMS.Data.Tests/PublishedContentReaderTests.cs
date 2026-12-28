using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class PublishedContentReaderTests
{
    private IContentStore<PageDTO> _store = null!;
    private IContentReadContext _context = null!;
    private PublishedContentReader<PageDTO> _reader = null!;

    [SetUp]
    public void SetUp()
    {
        _store = Substitute.For<IContentStore<PageDTO>>();
        _context = Substitute.For<IContentReadContext>();
        _context.Mode.Returns(ContentReadMode.Published);
        _reader = new PublishedContentReader<PageDTO>(_store, _context);
    }

    [Test]
    public void Constructor_RequiresItsServices()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PublishedContentReader<PageDTO>(null!, _context), Throws.ArgumentNullException);
            Assert.That(() => new PublishedContentReader<PageDTO>(_store, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task Reads_AreTheStores()
    {
        var page = new PageDTO();
        var id = Guid.NewGuid();
        _store.GetAsync(id, Arg.Any<CancellationToken>()).Returns(page);
        _store.GetAllAsync(Arg.Any<CancellationToken>()).Returns([page]);

        var one = await _reader.GetAsync(id);
        var all = await _reader.GetAllAsync();

        Assert.Multiple(() =>
        {
            Assert.That(one, Is.SameAs(page));
            Assert.That(all, Is.EqualTo(new[] { page }));
        });
    }

    [TestCase(ContentReadMode.Draft)]
    [TestCase(ContentReadMode.Snapshot)]
    public async Task Reads_InAPreview_AreRefused(ContentReadMode mode)
    {
        _context.Mode.Returns(mode);

        await Assert.ThatAsync(async () => await _reader.GetAsync(Guid.NewGuid()), Throws.InvalidOperationException);
        await Assert.ThatAsync(async () => await _reader.GetAllAsync(), Throws.InvalidOperationException);
        await _store.DidNotReceive().GetAllAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void KeyOf_IgnoresCase_AndNeedsAType()
    {
        Assert.Multiple(() =>
        {
            Assert.That(IPublishedContentReader.KeyOf("Pages"), Is.EqualTo("pages"));
            Assert.That(() => IPublishedContentReader.KeyOf(" "), Throws.ArgumentException);
        });
    }
}
