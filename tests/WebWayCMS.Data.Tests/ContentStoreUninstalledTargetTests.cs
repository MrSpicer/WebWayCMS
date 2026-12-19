using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;

namespace WebWayCMS.Data.Tests;

/// <summary>A save keeps a relation whose target type is not installed: the form shows no field for it.</summary>
[TestFixture]
public class ContentStoreUninstalledTargetTests
{
    private const string Relation = "Image";

    private static readonly IContentTypeRegistry Installed = new ContentTypeRegistry([new ContentTypeDescriptor("contentblocks", typeof(ContentBlockDTO))]);

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private async Task<Guid> NodeAsync(string contentType)
    {
        await using var ctx = TestContexts.Cms(_db);
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = contentType };
        ctx.Set<ContentNode>().Add(node);
        await ctx.SaveChangesAsync();
        return node.Id;
    }

    /// <summary>Saves a block pointing at <paramref name="target"/>, then saves it again with the relation emptied.</summary>
    private async Task<Guid?> TargetAfterClearingAsync(Guid target, IContentTypeRegistry? contentTypes)
    {
        var dto = new ContentBlockDTO { Content = "c", Version = new ContentVersion { Title = "T", Node = new ContentNode() } };
        dto.Version.SetRelation(Relation, target, RelationKind.Reference);
        dto.Version.SetRelation("Never set", null, RelationKind.Reference);
        await TestStore.Create<ContentBlockDTO>(TestContexts.Cms(_db), "contentblocks").SaveDraftAsync(dto, null);
        var nodeId = dto.Version.Node.Id;

        var store = TestStore.Create<ContentBlockDTO>(TestContexts.Cms(_db), "contentblocks", contentTypes: contentTypes);
        var draft = (await store.GetCurrentDraftAsync(nodeId))!;
        draft.Version.SetRelation(Relation, null, RelationKind.Reference);
        Assert.That((await store.SaveDraftAsync(draft, 0)).Success, Is.True);
        return (await store.GetCurrentDraftAsync(nodeId))!.Version.TargetOf(Relation);
    }

    [Test]
    public async Task SaveDraftAsync_TargetTypeNotInstalled_KeepsTheRelation()
    {
        var image = await NodeAsync("images");

        Assert.That(await TargetAfterClearingAsync(image, Installed), Is.EqualTo(image));
    }

    [Test]
    public async Task SaveDraftAsync_TargetTypeInstalled_ClearsIt()
        => Assert.That(await TargetAfterClearingAsync(await NodeAsync("contentblocks"), Installed), Is.Null);

    [Test]
    public async Task SaveDraftAsync_TargetGone_ClearsIt()
        => Assert.That(await TargetAfterClearingAsync(Guid.NewGuid(), Installed), Is.Null);

    [Test]
    public async Task SaveDraftAsync_NoRegistry_ClearsIt()
        => Assert.That(await TargetAfterClearingAsync(await NodeAsync("images"), null), Is.Null);

    [Test]
    public async Task SaveDraftAsync_NothingCleared_SavesTheNewTarget()
    {
        var first = await NodeAsync("images");
        var second = await NodeAsync("images");
        var dto = new ContentBlockDTO { Content = "c", Version = new ContentVersion { Title = "T", Node = new ContentNode() } };
        dto.Version.SetRelation(Relation, first, RelationKind.Reference);
        await TestStore.Create<ContentBlockDTO>(TestContexts.Cms(_db), "contentblocks").SaveDraftAsync(dto, null);
        var store = TestStore.Create<ContentBlockDTO>(TestContexts.Cms(_db), "contentblocks", contentTypes: Installed);
        var draft = (await store.GetCurrentDraftAsync(dto.Version.Node.Id))!;
        draft.Version.SetRelation(Relation, second, RelationKind.Reference);

        await store.SaveDraftAsync(draft, 0);

        Assert.That((await store.GetCurrentDraftAsync(dto.Version.Node.Id))!.Version.TargetOf(Relation), Is.EqualTo(second));
    }
}
