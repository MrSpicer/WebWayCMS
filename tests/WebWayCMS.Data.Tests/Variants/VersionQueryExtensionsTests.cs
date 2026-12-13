using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class VersionQueryExtensionsTests
{
    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private static ContentVariant Fr => new("fr", string.Empty);

    private async Task<Guid> SeedAsync()
    {
        await using var ctx = TestContexts.Cms(_db);
        var node = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "contentblocks" };
        foreach (var (culture, state) in new[]
                 {
                     (string.Empty, ContentVersionState.Published),
                     ("fr", ContentVersionState.Published)
                 })
        {
            var id = Guid.NewGuid();
            ctx.Set<ContentBlockDTO>().Add(new ContentBlockDTO
            {
                VersionId = id,
                Content = culture.Length == 0 ? "en" : culture,
                Version = new ContentVersion
                {
                    Id = id,
                    NodeId = node.Id,
                    Node = node,
                    VersionNumber = 0,
                    Culture = culture,
                    State = state,
                    IsCurrentDraft = true
                }
            });
        }
        await ctx.SaveChangesAsync();
        return node.Id;
    }

    [Test]
    public async Task Overloads_SelectTheRequestedVariant()
    {
        var nodeId = await SeedAsync();

        await using var ctx = TestContexts.Cms(_db);
        var typed = ctx.Set<ContentBlockDTO>();
        var versions = ctx.Set<ContentVersion>();

        Assert.That(await typed.InVariant(Fr).CountAsync(), Is.EqualTo(1));
        Assert.That(await typed.DefaultVariant().CountAsync(), Is.EqualTo(1));
        Assert.That(await typed.CurrentDrafts().CountAsync(), Is.EqualTo(1));
        Assert.That(await typed.CurrentDrafts(Fr).CountAsync(), Is.EqualTo(1));
        Assert.That(await typed.Published().CountAsync(), Is.EqualTo(1));
        Assert.That(await typed.Published(Fr).CountAsync(), Is.EqualTo(1));
        Assert.That(await versions.InVariant(Fr).CountAsync(v => v.NodeId == nodeId), Is.EqualTo(1));
        Assert.That(await versions.CurrentDrafts().CountAsync(v => v.NodeId == nodeId), Is.EqualTo(1));
        Assert.That(await versions.CurrentDrafts(Fr).CountAsync(v => v.NodeId == nodeId), Is.EqualTo(1));
    }
}
