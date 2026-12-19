using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class ContentSeedRecordServiceTests
{
    private string _db = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
    }

    private ContentSeedRecordService NewService()
        => new(TestContexts.Cms(_db));

    private static ContentSeedRecordDTO Record(
        Guid? seedId = null, Guid? nodeId = null, string hash = "abc") => new()
    {
        SeedId = seedId ?? Guid.NewGuid(),
        ContentTypeKey = "pages",
        NodeId = nodeId ?? Guid.NewGuid(),
        ContentHash = hash,
        Source = "a.json",
        AppliedUtc = DateTime.UtcNow,
    };

    [Test]
    public void Constructor_NullContext_Throws()
    {
        Assert.That(() => new ContentSeedRecordService(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task GetAsync_Missing_ReturnsNull()
    {
        var result = await NewService().GetAsync(Guid.NewGuid());

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetAsync_Existing_ReturnsRecord()
    {
        var record = Record();
        await using (var ctx = TestContexts.Cms(_db))
        {
            ctx.Set<ContentSeedRecordDTO>().Add(record);
            await ctx.SaveChangesAsync();
        }

        var result = await NewService().GetAsync(record.SeedId);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.NodeId, Is.EqualTo(record.NodeId));
            Assert.That(result.ContentHash, Is.EqualTo(record.ContentHash));
        });
    }

    [Test]
    public async Task UpsertAsync_New_Inserts()
    {
        var record = Record();
        await NewService().UpsertAsync(record);

        await using var ctx = TestContexts.Cms(_db);
        var stored = await ctx.Set<ContentSeedRecordDTO>().FindAsync(record.SiteId, record.SeedId, record.Culture, record.Segment);
        Assert.Multiple(() =>
        {
            Assert.That(stored, Is.Not.Null);
            Assert.That(stored!.NodeId, Is.EqualTo(record.NodeId));
        });
    }

    [Test]
    public async Task UpsertAsync_Existing_Updates()
    {
        var record = Record();
        await NewService().UpsertAsync(record);

        var changed = Record(seedId: record.SeedId, nodeId: record.NodeId, hash: "newhash");
        await NewService().UpsertAsync(changed);

        await using var ctx = TestContexts.Cms(_db);
        var stored = await ctx.Set<ContentSeedRecordDTO>().FindAsync(record.SiteId, record.SeedId, record.Culture, record.Segment);
        var count = await ctx.Set<ContentSeedRecordDTO>().CountAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored!.ContentHash, Is.EqualTo("newhash"));
            Assert.That(count, Is.EqualTo(1));
        });
    }

    [Test]
    public void UpsertAsync_Null_Throws()
    {
        Assert.That(async () => await NewService().UpsertAsync(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task GetAsync_Variant_ReturnsVariantRowAndLeavesDefault()
    {
        var seedId = Guid.NewGuid();
        var root = Record(seedId: seedId, nodeId: Guid.NewGuid(), hash: "root");
        var translation = Record(seedId: seedId, nodeId: root.NodeId, hash: "fr");
        translation.Culture = "fr-ca";
        await NewService().UpsertAsync(root);
        await NewService().UpsertAsync(translation);

        var service = NewService();
        var defaultRow = await service.GetAsync(seedId);
        var translationRow = await service.GetAsync(seedId, "fr-ca", string.Empty);
        var missing = await service.GetAsync(seedId, "de-de", string.Empty);
        Assert.Multiple(() =>
        {
            Assert.That(defaultRow!.ContentHash, Is.EqualTo("root"));
            Assert.That(translationRow!.ContentHash, Is.EqualTo("fr"));
            Assert.That(missing, Is.Null);
        });
    }

    [Test]
    public async Task UpsertAsync_SameSeedIdDifferentVariant_InsertsSeparateRow()
    {
        var seedId = Guid.NewGuid();
        var root = Record(seedId: seedId);
        var variant = Record(seedId: seedId, nodeId: root.NodeId, hash: "v");
        variant.Culture = "fr-ca";
        variant.Segment = "seg";
        await NewService().UpsertAsync(root);
        await NewService().UpsertAsync(variant);

        await using var ctx = TestContexts.Cms(_db);
        Assert.That(await ctx.Set<ContentSeedRecordDTO>().CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task GetAnyAsync_PrefersTheDefaultRow()
    {
        var seedId = Guid.NewGuid();
        var root = Record(seedId: seedId, hash: "root");
        var translation = Record(seedId: seedId, nodeId: root.NodeId, hash: "fr");
        translation.Culture = "fr-ca";
        await NewService().UpsertAsync(root);
        await NewService().UpsertAsync(translation);

        var any = await NewService().GetAnyAsync(seedId);

        Assert.That(any!.ContentHash, Is.EqualTo("root"));
    }

    [Test]
    public async Task GetAnyAsync_VariantOnly_ReturnsThatRow()
    {
        var translation = Record();
        translation.Culture = "fr-ca";
        await NewService().UpsertAsync(translation);

        var any = await NewService().GetAnyAsync(translation.SeedId);

        Assert.That(any!.Culture, Is.EqualTo("fr-ca"));
    }

    [Test]
    public async Task GetAnyAsync_Missing_ReturnsNull()
    {
        Assert.That(await NewService().GetAnyAsync(Guid.NewGuid()), Is.Null);
    }
}
