using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

/// <summary>A deleted translation goes to the recycle bin: its versions stay, tagged, and every read skips them.</summary>
[TestFixture]
public class VariantRecycleBinTests
{
    private static readonly ContentVariant Fr = new("fr", string.Empty);

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private CmsDbContext NewContext() => TestContexts.Cms(_db);

    private static ContentStore<ContentBlockDTO> Store(CmsDbContext ctx) => TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");

    private async Task<Guid> CreateWithFrenchAsync()
    {
        await using var ctx = NewContext();
        var store = Store(ctx);
        var dto = new ContentBlockDTO { Content = "c", Version = new ContentVersion { Title = "About", Node = new ContentNode() } };
        await store.SaveDraftAsync(dto, null);
        await store.PublishAsync(dto.Version.NodeId);
        await store.CreateVariantAsync(dto.Version.NodeId, Fr);
        return dto.Version.NodeId;
    }

    [Test]
    public async Task DeleteVariantAsync_TagsTheVersionsWithAnEntry_AndReadsSkipThem()
    {
        var nodeId = await CreateWithFrenchAsync();

        await using (var ctx = NewContext())
            Assert.That((await Store(ctx).DeleteVariantAsync(nodeId, Fr)).Success, Is.True);

        await using var check = NewContext();
        var entry = await check.Set<RecycleBinEntryDTO>().SingleAsync();
        var french = await check.Set<ContentVersion>().InVariant(Fr).Where(v => v.NodeId == nodeId).ToListAsync();
        Assert.Multiple(async () =>
        {
            Assert.That((entry.NodeId, entry.ContentTypeKey, entry.Title, entry.Culture, entry.Segment),
                Is.EqualTo((nodeId, "contentblocks", "About", (string?)"fr", (string?)"")));
            Assert.That(entry.Members, Is.Empty);
            Assert.That(french, Has.Count.EqualTo(1));
            Assert.That(french.All(v => v.RecycleBinEntryId == entry.Id && !v.IsCurrentDraft), Is.True);
            Assert.That((await Store(check).GetAllVersionsAsync(nodeId)).Select(v => v.Version.Culture), Is.All.Empty);
            Assert.That((await new ContentVariantLookup(check).GetAsync([nodeId]))[nodeId], Is.EqualTo(new[] { ContentVariant.Default }));
            Assert.That((await Store(check).DeleteVariantAsync(nodeId, Fr)).ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.VariantNotFoundMessage));
        });
    }

    [Test]
    public async Task CreateVariantAsync_AfterTheTranslationWasBinned_StartsItAgain_NumberedAfterTheBinnedOnes()
    {
        var nodeId = await CreateWithFrenchAsync();
        await using (var ctx = NewContext())
            await Store(ctx).DeleteVariantAsync(nodeId, Fr);

        await using (var ctx = NewContext())
            Assert.That((await Store(ctx).CreateVariantAsync(nodeId, Fr)).Success, Is.True);

        await using var check = NewContext();
        var french = await check.Set<ContentVersion>().InVariant(Fr).Where(v => v.NodeId == nodeId)
            .OrderBy(v => v.VersionNumber).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(french.Select(v => v.RecycleBinEntryId == null), Is.EqualTo(new[] { false, true }));
            Assert.That(french[1].VersionNumber, Is.GreaterThan(french[0].VersionNumber));
            Assert.That(french[1].IsCurrentDraft, Is.True);
        });
    }

    [Test]
    public async Task DeleteVariantAsync_NoCurrentDraft_TakesTheNewestTitle_CutToTheColumn()
    {
        var nodeId = await CreateWithFrenchAsync();
        await using (var ctx = NewContext())
        {
            foreach (var v in await ctx.Set<ContentVersion>().InVariant(Fr).Where(v => v.NodeId == nodeId).ToListAsync())
            {
                v.IsCurrentDraft = false;
                v.Title = new string('x', 600);
            }
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = NewContext())
            Assert.That((await Store(ctx).DeleteVariantAsync(nodeId, Fr)).Success, Is.True);

        await using var check = NewContext();
        Assert.That((await check.Set<RecycleBinEntryDTO>().SingleAsync()).Title, Has.Length.EqualTo(RecycleBinStore.TitleMaxLength));
    }
}
