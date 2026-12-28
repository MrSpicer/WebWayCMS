using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests;

/// <summary>A file the images use is served to a visitor who may view one of them; an orphan stays public.</summary>
[TestFixture]
public class MediaAccessTests
{
    private const string Hash = "d3adb33f";

    private string _db = null!;
    private IContentPermissionFilters _filters = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _filters = Substitute.For<IContentPermissionFilters>();
        _filters.UsePublic().Returns(Substitute.For<IDisposable>());
        _filters.VisibleAsync(MediaAccess.ImageContentType, Arg.Any<IReadOnlyList<ImageDTO>>(), Arg.Any<CancellationToken>())
            .Returns(new List<ImageDTO>());
    }

    private MediaAccess Access() => new(TestContexts.Cms(_db), _filters);

    private void Image(ContentVersionState state, bool currentDraft = true, bool deleted = false, string hash = Hash)
    {
        using var context = TestContexts.Cms(_db);
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "images", IsDeleted = deleted };
        var version = new ContentVersion { Id = Guid.NewGuid(), NodeId = node.Id, Node = node, State = state, IsCurrentDraft = currentDraft };
        context.Add(new ImageDTO { VersionId = version.Id, Version = version, BlobHash = hash, AltText = "alt" });
        context.SaveChanges();
    }

    [Test]
    public async Task CheckAsync_AFileNoLiveImageShows_IsPublic_WithoutAskingTheRules()
    {
        Image(ContentVersionState.Archived, currentDraft: false);
        Image(ContentVersionState.Published, deleted: true);

        var access = await Access().CheckAsync(Hash);

        Assert.That(access, Is.EqualTo(MediaAccessLevel.Public));
        await _filters.DidNotReceiveWithAnyArgs().AnyVisibleToEveryoneAsync<ImageDTO>(default!, default!, default);
    }

    [Test]
    public async Task CheckAsync_AnImageEveryoneMayView_IsPublic()
    {
        Image(ContentVersionState.Published);
        _filters.AnyVisibleToEveryoneAsync(MediaAccess.ImageContentType, Arg.Is<IReadOnlyList<ImageDTO>>(l => l.Count == 1), Arg.Any<CancellationToken>())
            .Returns(true);

        Assert.That(await Access().CheckAsync(Hash), Is.EqualTo(MediaAccessLevel.Public));
    }

    [Test]
    public async Task CheckAsync_AnImageOnlyTheVisitorMayView_IsPrivate_ElseRefused()
    {
        Image(ContentVersionState.Draft);

        var refused = await Access().CheckAsync(Hash);
        _filters.VisibleAsync(MediaAccess.ImageContentType, Arg.Any<IReadOnlyList<ImageDTO>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<IReadOnlyList<ImageDTO>>().ToList());
        var allowed = await Access().CheckAsync(Hash);

        Assert.Multiple(() =>
        {
            Assert.That(refused, Is.EqualTo(MediaAccessLevel.Refused));
            Assert.That(allowed, Is.EqualTo(MediaAccessLevel.Private));
        });
        _filters.Received(2).UsePublic();
    }

    [Test]
    public async Task RefusedAsync_IsTheFilesWhoseEveryImageIsHidden()
    {
        Image(ContentVersionState.Draft);
        Image(ContentVersionState.Published, hash: "visible");
        Image(ContentVersionState.Draft, hash: "visible");
        Image(ContentVersionState.Published, hash: "everyone");
        Image(ContentVersionState.Published, deleted: true, hash: "binned");
        _filters.VisibleAsync(MediaAccess.ImageContentType, Arg.Any<IReadOnlyList<ImageDTO>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<IReadOnlyList<ImageDTO>>().Where(i => i.BlobHash == "visible").Take(1).ToList());
        _filters.AnyVisibleToEveryoneAsync(MediaAccess.ImageContentType,
            Arg.Is<IReadOnlyList<ImageDTO>>(l => l.All(i => i.BlobHash == "everyone")), Arg.Any<CancellationToken>()).Returns(true);

        var refused = await Access().RefusedAsync([Hash, "visible", "everyone", "binned", "orphan"]);
        var none = await Access().RefusedAsync(["orphan"]);

        Assert.Multiple(() =>
        {
            Assert.That(refused, Is.EquivalentTo(new[] { Hash }));
            Assert.That(none, Is.Empty);
            Assert.That(() => Access().RefusedAsync(null!), Throws.TypeOf<ArgumentNullException>());
        });
    }

    [Test]
    public void NullArguments_Throw()
    {
        var context = TestContexts.Cms(_db);
        Assert.Multiple(() =>
        {
            Assert.That(() => new MediaAccess(null!, _filters), Throws.ArgumentNullException);
            Assert.That(() => new MediaAccess(context, null!), Throws.ArgumentNullException);
            Assert.That(() => Access().CheckAsync(" "), Throws.ArgumentException);
        });
    }
}
