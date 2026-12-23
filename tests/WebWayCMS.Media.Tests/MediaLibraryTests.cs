using Microsoft.EntityFrameworkCore;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class MediaLibraryTests
{
    private string _db = null!;
    private CmsDbContext _ctx = null!;
    private MediaBlobStore _blobStore = null!;
    private MediaLibrary _library = null!;

    private static readonly byte[] Bytes = [1, 2, 3, 4, 5];

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _ctx = TestContexts.Cms(_db);
        _blobStore = new MediaBlobStore(_ctx);
        _library = new MediaLibrary(_ctx, _blobStore, new CmsTransaction(_ctx));
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new MediaLibrary(null!, _blobStore, new CmsTransaction(_ctx)), Throws.ArgumentNullException);
            Assert.That(() => new MediaLibrary(_ctx, null!, new CmsTransaction(_ctx)), Throws.ArgumentNullException);
            Assert.That(() => new MediaLibrary(_ctx, _blobStore, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void ComputeHash_IsStableLowercaseHexSha256()
    {
        var hash = _library.ComputeHash(Bytes);

        Assert.Multiple(() =>
        {
            Assert.That(hash, Has.Length.EqualTo(64));
            Assert.That(hash, Is.EqualTo(hash.ToLowerInvariant()));
            Assert.That(_library.ComputeHash(Bytes), Is.EqualTo(hash));
            Assert.That(_library.ComputeHash([9, 9]), Is.Not.EqualTo(hash));
        });
    }

    [Test]
    public void ComputeHash_Null_Throws() =>
        Assert.That(() => _library.ComputeHash(null!), Throws.ArgumentNullException);

    [Test]
    public async Task AddAsync_CatalogsAndStoresBytes()
    {
        var (success, error, blob) = await _library.AddAsync(Bytes, "image/png", "a.png", 10, 20);

        Assert.Multiple(async () =>
        {
            Assert.That(success, Is.True);
            Assert.That(error, Is.Null);
            Assert.That(blob!.Hash, Is.EqualTo(_library.ComputeHash(Bytes)));
            Assert.That(blob.ContentType, Is.EqualTo("image/png"));
            Assert.That(blob.ByteLength, Is.EqualTo(Bytes.Length));
            Assert.That(blob.Width, Is.EqualTo(10));
            Assert.That(blob.Height, Is.EqualTo(20));
            Assert.That(blob.OriginalFileName, Is.EqualTo("a.png"));
            Assert.That(await _blobStore.GetAsync(blob.Hash), Is.EqualTo(Bytes));
        });
    }

    [Test]
    public async Task AddAsync_IdenticalBytes_DeduplicatesToOneCatalogRow()
    {
        var first = await _library.AddAsync(Bytes, "image/png", "a.png", 10, 20);
        var second = await _library.AddAsync(Bytes, "image/png", "copy.png", 10, 20);

        Assert.Multiple(() =>
        {
            Assert.That(second.Success, Is.True);
            Assert.That(second.Blob!.Hash, Is.EqualTo(first.Blob!.Hash));
            // The original catalog entry wins -- the second upload adds no new row.
            Assert.That(second.Blob.OriginalFileName, Is.EqualTo("a.png"));
            Assert.That(_ctx.Set<MediaBlobDTO>().Count(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task AddAsync_EmptyOrNullBytes_Fails()
    {
        Assert.Multiple(async () =>
        {
            Assert.That((await _library.AddAsync([], "image/png", "a.png", 1, 1)).ErrorMessage, Does.Contain("cannot be empty"));
            Assert.That((await _library.AddAsync(null!, "image/png", "a.png", 1, 1)).ErrorMessage, Does.Contain("cannot be empty"));
        });
    }

    [Test]
    public async Task AddAsync_BlankContentType_Fails()
    {
        var result = await _library.AddAsync(Bytes, "  ", "a.png", 1, 1);
        Assert.That(result.ErrorMessage, Does.Contain("content type is required"));
    }

    [Test]
    public async Task AddAsync_NullFileName_StoresEmptyName()
    {
        var result = await _library.AddAsync(Bytes, "image/png", null!, 1, 1);
        Assert.That(result.Blob!.OriginalFileName, Is.Empty);
    }

    [Test]
    public async Task AddAsync_BlobStoreFailure_ReportsAndCatalogsNothing()
    {
        var library = new MediaLibrary(_ctx, new FailingBlobStore(), new CmsTransaction(_ctx));

        var result = await library.AddAsync(Bytes, "image/png", "a.png", 1, 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("disk on fire"));
            Assert.That(_ctx.Set<MediaBlobDTO>().Count(), Is.Zero);
        });
    }

    [Test]
    public async Task AddAsync_ConcurrentUploadCatalogsFirst_ReturnsTheWinnersRow()
    {
        var hash = _library.ComputeHash(Bytes);
        await using var ctx = TestContexts.Cms(_db, new RacingSaveInterceptor(async () =>
        {
            await using var other = TestContexts.Cms(_db);
            other.Set<MediaBlobDTO>().Add(new MediaBlobDTO
            {
                Hash = hash, ContentType = "image/png", ByteLength = Bytes.Length, OriginalFileName = "winner.png",
                CreatedUtc = DateTime.UtcNow
            });
            await other.SaveChangesAsync();
        }));
        var store = Substitute.For<IMediaBlobStore>();
        store.PutAsync(hash, Bytes, Arg.Any<CancellationToken>()).Returns((true, (string?)null));
        var library = new MediaLibrary(ctx, store, new CmsTransaction(ctx));

        var result = await library.AddAsync(Bytes, "image/png", "loser.png", 1, 1);

        Assert.Multiple(() =>
        {
            Assert.That((result.Success, result.ErrorMessage), Is.EqualTo((true, (string?)null)));
            Assert.That(result.Blob!.OriginalFileName, Is.EqualTo("winner.png"));
            Assert.That(ctx.ChangeTracker.Entries<MediaBlobDTO>(), Is.Empty, "the failed insert isn't left tracked");
            Assert.That(ctx.Set<MediaBlobDTO>().Count(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task AddAsync_CatalogSaveFailsWithNoConcurrentRow_Rethrows()
    {
        await using var ctx = TestContexts.Cms(_db, new RacingSaveInterceptor());
        var store = Substitute.For<IMediaBlobStore>();
        store.PutAsync(Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>()).Returns((true, (string?)null));
        var library = new MediaLibrary(ctx, store, new CmsTransaction(ctx));

        Assert.That(() => library.AddAsync(Bytes, "image/png", "a.png", 1, 1), Throws.InstanceOf<DbUpdateException>());
    }

    [Test]
    public async Task GetMetadataAsync_UnknownOrBlankHash_ReturnsNull()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await _library.GetMetadataAsync("nope"), Is.Null);
            Assert.That(await _library.GetMetadataAsync("  "), Is.Null);
        });
    }

    [Test]
    public async Task GetBytesAsync_DelegatesToBlobStore()
    {
        var added = await _library.AddAsync(Bytes, "image/png", "a.png", 1, 1);
        Assert.That(await _library.GetBytesAsync(added.Blob!.Hash), Is.EqualTo(Bytes));
    }

    [Test]
    public async Task ListAsync_ReturnsNewestFirstAndClampsPaging()
    {
        await _library.AddAsync([1], "image/png", "one.png", 1, 1);
        await Task.Delay(5);
        await _library.AddAsync([2], "image/png", "two.png", 1, 1);

        var all = await _library.ListAsync();
        var clamped = await _library.ListAsync(skip: -5, take: 0);

        Assert.Multiple(() =>
        {
            Assert.That(all[0].OriginalFileName, Is.EqualTo("two.png"));
            Assert.That(clamped, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task GetSummaryAsync_CountsBlobsAndSumsTheirSizes()
    {
        var empty = await _library.GetSummaryAsync();
        await _library.AddAsync([1, 2], "image/png", "one.png", 1, 1);
        await _library.AddAsync([3, 4, 5], "image/png", "two.png", 1, 1);

        var summary = await _library.GetSummaryAsync();

        Assert.Multiple(() =>
        {
            Assert.That(empty, Is.EqualTo(new MediaLibrarySummary(0, 0)));
            Assert.That(summary, Is.EqualTo(new MediaLibrarySummary(2, 5)));
        });
    }

    [Test]
    public async Task DeleteAsync_BlankHash_Fails()
    {
        var result = await _library.DeleteAsync(" ");
        Assert.That(result.ErrorMessage, Does.Contain("hash is required"));
    }

    [Test]
    public async Task DeleteAsync_UnknownHash_Fails()
    {
        var result = await _library.DeleteAsync("missing");
        Assert.That(result.ErrorMessage, Does.Contain("no longer exists"));
    }

    [Test]
    public async Task DeleteAsync_RemovesCatalogRowAndBytes()
    {
        var added = await _library.AddAsync(Bytes, "image/png", "a.png", 1, 1);

        var result = await _library.DeleteAsync(added.Blob!.Hash);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(_ctx.Set<MediaBlobDTO>().Count(), Is.Zero);
            Assert.That(await _blobStore.GetAsync(added.Blob.Hash), Is.Null);
        });
    }

    [Test]
    public async Task DeleteAsync_ByteDeleteFails_StillSucceedsWithTheCatalogRowGone()
    {
        var added = await _library.AddAsync(Bytes, "image/png", "a.png", 1, 1);
        var store = Substitute.For<IMediaBlobStore>();
        store.DeleteAsync(added.Blob!.Hash, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("disk on fire"));
        var library = new MediaLibrary(_ctx, store, new CmsTransaction(_ctx));

        var result = await library.DeleteAsync(added.Blob.Hash);

        Assert.Multiple(() =>
        {
            Assert.That((result.Success, result.ErrorMessage), Is.EqualTo((true, (string?)null)));
            Assert.That(_ctx.Set<MediaBlobDTO>().Count(), Is.Zero);
        });
    }

    [Test]
    public async Task DeleteAsync_CatalogSaveFails_LeavesTheBytes()
    {
        var added = await _library.AddAsync(Bytes, "image/png", "a.png", 1, 1);
        await using var ctx = TestContexts.Cms(_db, new RacingSaveInterceptor());
        var store = Substitute.For<IMediaBlobStore>();
        var library = new MediaLibrary(ctx, store, new CmsTransaction(ctx));

        Assert.That(() => library.DeleteAsync(added.Blob!.Hash), Throws.InstanceOf<DbUpdateException>());
        await store.DidNotReceiveWithAnyArgs().DeleteAsync(default!, default);
        Assert.That(_ctx.Set<MediaBlobDTO>().AsNoTracking().Count(), Is.EqualTo(1));
    }

    [Test]
    public async Task DeleteAsync_ImageSaveWinsAfterTheCheck_ForeignKeyRefusalIsReportedAsReferenced()
    {
        var added = await _library.AddAsync(Bytes, "image/png", "a.png", 1, 1);
        await using var ctx = TestContexts.Cms(_db, new RacingSaveInterceptor(async () =>
        {
            await using var other = TestContexts.Cms(_db);
            other.Set<ImageDTO>().Add(Image(added.Blob!.Hash));
            await other.SaveChangesAsync();
        }));
        var store = Substitute.For<IMediaBlobStore>();
        var library = new MediaLibrary(ctx, store, new CmsTransaction(ctx));

        var result = await library.DeleteAsync(added.Blob!.Hash);

        Assert.Multiple(async () =>
        {
            Assert.That((result.Success, result.ErrorMessage), Is.EqualTo((false, (string?)MediaLibrary.ReferencedMessage)));
            await store.DidNotReceiveWithAnyArgs().DeleteAsync(default!, default);
            Assert.That(_ctx.Set<MediaBlobDTO>().AsNoTracking().Count(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task DeleteAsync_StillReferencedByAnyImageVersion_IsRefused()
    {
        var added = await _library.AddAsync(Bytes, "image/png", "a.png", 1, 1);

        _ctx.Set<ImageDTO>().Add(Image(added.Blob!.Hash));
        await _ctx.SaveChangesAsync();

        var result = await _library.DeleteAsync(added.Blob.Hash);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(MediaLibrary.ReferencedMessage));
            Assert.That(_ctx.Set<MediaBlobDTO>().Count(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task DeleteAsync_UsedOnlyByItemsInTheRecycleBin_SaysSo()
    {
        var added = await _library.AddAsync(Bytes, "image/png", "a.png", 1, 1);
        var binned = Image(added.Blob!.Hash);
        binned.Version.Node.IsDeleted = true;
        _ctx.Set<ImageDTO>().Add(binned);
        await _ctx.SaveChangesAsync();

        var result = await _library.DeleteAsync(added.Blob.Hash);

        Assert.Multiple(() =>
        {
            Assert.That((result.Success, result.ErrorMessage), Is.EqualTo((false, (string?)MediaLibrary.ReferencedFromBinMessage)));
            Assert.That(_ctx.Set<MediaBlobDTO>().Count(), Is.EqualTo(1));
        });
    }

    private static ImageDTO Image(string hash) => new()
    {
        VersionId = Guid.NewGuid(),
        BlobHash = hash,
        AltText = "alt",
        Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } }
    };

    private sealed class FailingBlobStore : IMediaBlobStore
    {
        public Task<byte[]?> GetAsync(string hash, CancellationToken ct = default) => Task.FromResult<byte[]?>(null);
        public Task<bool> ExistsAsync(string hash, CancellationToken ct = default) => Task.FromResult(false);
        public Task<(bool Success, string? ErrorMessage)> PutAsync(string hash, byte[] bytes, CancellationToken ct = default)
            => Task.FromResult((false, (string?)"disk on fire"));
        public Task<bool> DeleteAsync(string hash, CancellationToken ct = default) => Task.FromResult(false);
    }
}
