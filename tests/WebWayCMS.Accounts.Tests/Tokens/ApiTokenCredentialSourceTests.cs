using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Users;

using WebWayCMS.Data.Services.Permissions;

using WebWayCMS.Tests.Shared;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class ApiTokenCredentialSourceTests
{
    private static ApiTokenDTO Token(string userId, DateTime? expires = null, DateTime? revoked = null) => new()
    {
        Id = Guid.NewGuid(), UserId = userId, Name = Guid.NewGuid().ToString("N"), TokenHash = Guid.NewGuid().ToString("N"),
        ExpiresUtc = expires, RevokedUtc = revoked,
    };

    [Test]
    public void Constructor_Null_Throws()
        => Assert.That(() => new ApiTokenCredentialSource(null!), Throws.ArgumentNullException);

    [Test]
    public async Task CountsTheUsersLiveTokens_AndRevokesThem()
    {
        await using var context = TestContexts.Accounts(TestContexts.NewDb());
        context.Set<ApiTokenDTO>().AddRange(
            Token("u1"), Token("u1", expires: DateTime.UtcNow.AddDays(1)), Token("u1", expires: DateTime.UtcNow.AddDays(-1)),
            Token("u1", revoked: DateTime.UtcNow), Token("u2"));
        await context.SaveChangesAsync();
        var source = new ApiTokenCredentialSource(context);

        var before = await source.CountActiveAsync("u1");
        await source.RevokeAllAsync("u1");

        Assert.That(before, Is.EqualTo(2));
        Assert.That(await source.CountActiveAsync("u1"), Is.Zero);
        Assert.That(await source.CountActiveAsync("u2"), Is.EqualTo(1));
    }

    [Test]
    public async Task RevokeAllAsync_RecordsTheLimitedTokens()
    {
        await using var context = TestContexts.Accounts(TestContexts.NewDb());
        var limited = Token("u1") with { Permissions = "content.view" };
        context.Set<ApiTokenDTO>().AddRange(limited, Token("u1"));
        await context.SaveChangesAsync();
        var changes = new ListAccessChangeRecorder();

        await new ApiTokenCredentialSource(context, changes).RevokeAllAsync("u1");

        Assert.That(changes.Changes.Select(c => (c.Kind, c.TokenId)), Is.EqualTo(new[] { (AccessChangeKind.TokenRevoked, (Guid?)limited.Id) }));
    }
}
