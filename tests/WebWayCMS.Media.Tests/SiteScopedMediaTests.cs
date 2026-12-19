using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

/// <summary>Media reference checks look past the current site.</summary>
[TestFixture]
public class SiteScopedMediaTests
{
    private static readonly Guid SiteA = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly Guid SiteB = Guid.Parse("b0000000-0000-4000-8000-000000000002");

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    [Test]
    public async Task MediaDelete_BlobUsedByAnImageInAnotherSite_IsRefused()
    {
        await using var a = SiteContexts.Cms(_db, SiteA);
        var library = new MediaLibrary(a, new MediaBlobStore(a), new CmsTransaction(a));
        var added = await library.AddAsync([0x89, 0x50, 0x4E, 0x47], "image/png", "a.png", 1, 1);

        await using (var b = TestContexts.Cms(_db))
        {
            b.Set<ImageDTO>().Add(new ImageDTO
            {
                VersionId = Guid.NewGuid(),
                BlobHash = added.Blob!.Hash,
                AltText = "alt",
                Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid(), SiteId = SiteB } }
            });
            await b.SaveChangesAsync();
        }

        var result = await library.DeleteAsync(added.Blob!.Hash);

        Assert.That(result.ErrorMessage, Is.EqualTo(MediaLibrary.ReferencedMessage));
    }
}
