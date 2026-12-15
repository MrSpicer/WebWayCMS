using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class ContentVariantLookupTests
{
    [Test]
    public void Constructor_NullContext_Throws()
    {
        Assert.That(() => new ContentVariantLookup(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task GetAsync_NoIds_ReturnsEmptyWithoutQuerying()
    {
        await using var ctx = TestContexts.Cms(TestContexts.NewDb());

        Assert.That(await new ContentVariantLookup(ctx).GetAsync([]), Is.Empty);
    }

    [Test]
    public async Task GetAsync_ReturnsEachNodesVariants_DefaultFirst()
    {
        var db = TestContexts.NewDb();
        Guid nodeId;
        await using (var ctx = TestContexts.Cms(db))
        {
            var store = TestStore.Create<ContentBlockDTO>(ctx, "contentblocks");
            var dto = new ContentBlockDTO
            {
                Content = "c",
                Version = new ContentVersion { Title = "T", Node = new ContentNode() },
            };
            await store.SaveDraftAsync(dto, null);
            nodeId = dto.Version.Node!.Id;
            await store.CreateVariantAsync(nodeId, new ContentVariant("fr-ca", string.Empty));
        }

        await using var read = TestContexts.Cms(db);
        var result = await new ContentVariantLookup(read).GetAsync([nodeId, Guid.NewGuid()]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Keys, Is.EqualTo(new[] { nodeId }));
            Assert.That(result[nodeId][0], Is.EqualTo(ContentVariant.Default));
            Assert.That(result[nodeId], Does.Contain(new ContentVariant("fr-ca", string.Empty)));
        });
    }
}
