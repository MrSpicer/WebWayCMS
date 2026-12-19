using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class DbContextTests
{
    [Test]
    public async Task CmsDbContext_ConfiguresAllEntitySets()
    {
        var db = TestContexts.NewDb();
        var listNodeId = Guid.NewGuid();
        var listVersionId = Guid.NewGuid();
        var articleNodeId = Guid.NewGuid();
        var articleVersionId = Guid.NewGuid();
        await using (var ctx = TestContexts.Cms(db))
        {
            ctx.Set<ArticleListDTO>().Add(new ArticleListDTO
            {
                VersionId = listVersionId,
                Version = new ContentVersion
                {
                    Id = listVersionId,
                    NodeId = listNodeId,
                    Node = new ContentNode { Id = listNodeId, ContentTypeKey = "articlelists" },
                    Title = "List"
                }
            });
            ctx.Set<ArticleDTO>().Add(new ArticleDTO
            {
                VersionId = articleVersionId,
                Body = "b",
                Version = new ContentVersion
                {
                    Id = articleVersionId,
                    NodeId = articleNodeId,
                    Node = new ContentNode { Id = articleNodeId, ContentTypeKey = "articles" },
                    Title = "Article",
                    Relations = [new ContentRelation { Id = Guid.NewGuid(), TargetNodeId = listNodeId, Name = "ArticleListId", Kind = RelationKind.Containment }]
                }
            });
            await ctx.SaveChangesAsync();
        }

        await using var verify = TestContexts.Cms(db);
        await using var accounts = TestContexts.Accounts(db);
        Assert.Multiple(() =>
        {
            Assert.That(accounts.Users, Is.Not.Null);
            Assert.That(verify.Set<ArticleDTO>().Count(), Is.EqualTo(1));
            Assert.That(verify.Set<ArticleListDTO>().Count(), Is.EqualTo(1));
        });
    }

    [Test]
    public void SiteCultureIsPublic_SentinelMatchesStoreDefault_SoAnExplicitFalseIsInserted()
    {
        using var ctx = TestContexts.Cms(TestContexts.NewDb());
        var property = ctx.Model.FindEntityType(typeof(SiteCultureDTO))!.FindProperty(nameof(SiteCultureDTO.IsPublic))!;

        Assert.Multiple(() =>
        {
            Assert.That(property.GetDefaultValue(), Is.EqualTo(true));
            Assert.That(property.Sentinel, Is.EqualTo(true));
        });
    }
}
