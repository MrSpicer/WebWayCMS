using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Tests;
using WebWayCMS.Accounts.PersonalData;

namespace WebWayCMS.Accounts.Tests.PersonalData;

[TestFixture]
public class ApiTokensPersonalDataContributorTests
{
    private const string UserId = "user-1";
    private const string OtherUserId = "user-2";
    private string _db = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        using var ctx = TestContexts.Accounts(_db);
        ctx.Set<Microsoft.AspNetCore.Identity.IdentityUser>().Add(new Microsoft.AspNetCore.Identity.IdentityUser { Id = UserId, UserName = "u1", Email = "u1" });
        ctx.Set<Microsoft.AspNetCore.Identity.IdentityUser>().Add(new Microsoft.AspNetCore.Identity.IdentityUser { Id = OtherUserId, UserName = "u2", Email = "u2" });
        ctx.SaveChanges();
    }

    [Test]
    public void Constructor_NullContext_Throws() =>
        Assert.That(() => new ApiTokensPersonalDataContributor(null!), Throws.ArgumentNullException);

    [Test]
    public void Properties_AreMcpAndCatalog()
    {
        using var ctx = TestContexts.Accounts(_db);
        var contributor = new ApiTokensPersonalDataContributor(ctx);
        Assert.Multiple(() =>
        {
            Assert.That(contributor.SectionName, Is.EqualTo("Mcp"));
            Assert.That(contributor.Store, Is.EqualTo(WebWayCMS.PersonalData.PersonalDataStore.Catalog));
        });
    }

    [Test]
    public async Task Export_BlankId_IsNull()
    {
        using var ctx = TestContexts.Accounts(_db);
        Assert.That(await new ApiTokensPersonalDataContributor(ctx).ExportAsync(" "), Is.Null);
    }

    [Test]
    public async Task Export_ReturnsTokenMetadata_NeverTheHash()
    {
        var created = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        using (var ctx = TestContexts.Accounts(_db))
        {
            ctx.Set<ApiTokenDTO>().AddRange(
                new ApiTokenDTO { Id = Guid.NewGuid(), UserId = UserId, Name = "Laptop", TokenHash = "secret-hash", Prefix = "wwc_123", CreatedUtc = created, ExpiresUtc = created.AddDays(30), LastUsedUtc = created.AddHours(1) },
                new ApiTokenDTO { Id = Guid.NewGuid(), UserId = OtherUserId, Name = "Other", TokenHash = "other-hash", Prefix = "wwc_456", CreatedUtc = created });
            ctx.SaveChanges();
        }
        using var read = TestContexts.Accounts(_db);
        var raw = JsonSerializer.Serialize(await new ApiTokensPersonalDataContributor(read).ExportAsync(UserId));

        Assert.Multiple(() =>
        {
            Assert.That(raw, Does.Contain("Laptop"));
            Assert.That(raw, Does.Not.Contain("secret-hash").And.Not.Contain("wwc_123"));
            Assert.That(raw, Does.Not.Contain("Other"));
        });
    }

    [Test]
    public async Task Erase_DeletesTokensAndTheirSites_AndLeavesOthers()
    {
        var tokenId = Guid.NewGuid();
        using (var ctx = TestContexts.Accounts(_db))
        {
            ctx.Set<ApiTokenDTO>().Add(new ApiTokenDTO { Id = tokenId, UserId = UserId, Name = "Laptop", TokenHash = "h", Prefix = "p", CreatedUtc = DateTime.UtcNow });
            ctx.Set<ApiTokenSiteDTO>().Add(new ApiTokenSiteDTO { TokenId = tokenId, SiteId = Guid.NewGuid() });
            ctx.Set<ApiTokenDTO>().Add(new ApiTokenDTO { Id = Guid.NewGuid(), UserId = OtherUserId, Name = "Other", TokenHash = "h2", Prefix = "p2", CreatedUtc = DateTime.UtcNow });
            ctx.SaveChanges();
        }
        using (var ctx = TestContexts.Accounts(_db))
            await new ApiTokensPersonalDataContributor(ctx).EraseAsync(UserId);

        using var read = TestContexts.Accounts(_db);
        var target = await read.Set<ApiTokenDTO>().AnyAsync(t => t.UserId == UserId);
        var site = await read.Set<ApiTokenSiteDTO>().AnyAsync(s => s.TokenId == tokenId);
        var other = await read.Set<ApiTokenDTO>().AnyAsync(t => t.UserId == OtherUserId);
        Assert.Multiple(() =>
        {
            Assert.That(target, Is.False);
            Assert.That(site, Is.False);
            Assert.That(other, Is.True);
        });
    }

    [Test]
    public async Task Erase_BlankIdOrNoTokens_DoesNothing()
    {
        using var ctx = TestContexts.Accounts(_db);
        var contributor = new ApiTokensPersonalDataContributor(ctx);
        await contributor.EraseAsync(" ");
        await contributor.EraseAsync(UserId);
        Assert.That(ctx.ChangeTracker.HasChanges(), Is.False);
    }
}
