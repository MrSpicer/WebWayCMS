using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class TenantTokenTests
{
    private const string UserId = "user-1";
    private string _db = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        using var ctx = TestContexts.Accounts(_db);
        ctx.Set<Microsoft.AspNetCore.Identity.IdentityUser>().Add(new Microsoft.AspNetCore.Identity.IdentityUser { Id = UserId, UserName = "u@x", Email = "u@x" });
        ctx.SaveChanges();
    }

    private ApiTokenService Service() => new(TestContexts.Accounts(_db));

    [Test]
    public async Task CreateWithSites_StoresRestriction_AndChecksSite()
    {
        var site = Guid.NewGuid();
        var other = Guid.NewGuid();
        var created = await Service().CreateAsync(UserId, "Laptop", null, [site, site]);

        Assert.Multiple(async () =>
        {
            Assert.That(created.Success, Is.True);
            Assert.That(await Service().GetSiteIdsAsync(created.Token!.Id), Is.EqualTo(new[] { site }));
            Assert.That(await Service().IsAllowedOnSiteAsync(created.Token.Id, site), Is.True);
            Assert.That(await Service().IsAllowedOnSiteAsync(created.Token.Id, other), Is.False);
            Assert.That(await Service().IsAllowedOnSiteAsync(created.Token.Id, null), Is.False);
        });
    }

    [Test]
    public async Task SetSites_ReplacesAndClears_AndChecksOwner()
    {
        var site = Guid.NewGuid();
        var other = Guid.NewGuid();
        var created = await Service().CreateAsync(UserId, "CI", null);

        Assert.That((await Service().SetSitesAsync(created.Token!.Id, UserId, false, [site])).Success, Is.True);
        Assert.That(await Service().GetSiteIdsAsync(created.Token.Id), Is.EqualTo(new[] { site }));
        Assert.That((await Service().SetSitesAsync(created.Token.Id, UserId, false, [other])).Success, Is.True);
        Assert.That(await Service().GetSiteIdsAsync(created.Token.Id), Is.EqualTo(new[] { other }));
        Assert.That((await Service().SetSitesAsync(created.Token.Id, UserId, false, null)).Success, Is.True);
        Assert.That(await Service().IsAllowedOnSiteAsync(created.Token.Id, null), Is.True);
        Assert.That((await Service().SetSitesAsync(Guid.NewGuid(), UserId, false, [])).Success, Is.False);
        Assert.That((await Service().SetSitesAsync(created.Token.Id, "someone", false, [])).Success, Is.False);
    }

    [Test]
    public async Task SiteRequirementHandler_RefusesOtherSiteAndAllowsMatchingOrUnrestricted()
    {
        var site = Guid.NewGuid();
        var other = Guid.NewGuid();
        var restricted = (await Service().CreateAsync(UserId, "R", null, [site])).Token!;
        var open = (await Service().CreateAsync(UserId, "O", null)).Token!;
        var handler = new WebWayCMS.Accounts.Tokens.ApiTokenSiteAuthorizationHandler();

        async Task<bool> Eval(Guid tokenId, Guid resolved)
        {
            var http = new DefaultHttpContext();
            http.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(WebWayCMS.Data.Services.Permissions.PermissionSubject.TokenIdClaim, tokenId.ToString())], "test"));
            // Resolve the site through the singleton site context.
            var services = new ServiceCollection()
                .AddSingleton<IApiTokenService>(Service())
                .AddSingleton<ISiteContext>(new FixedSiteContext(resolved))
                .BuildServiceProvider();
            http.RequestServices = services;
            var requirement = new WebWayCMS.Accounts.Tokens.ApiTokenSiteRequirement();
            var context = new Microsoft.AspNetCore.Authorization.AuthorizationHandlerContext([requirement], http.User, http);
            await handler.HandleAsync(context);
            return context.HasSucceeded;
        }

        Assert.Multiple(async () =>
        {
            Assert.That(await Eval(restricted.Id, site), Is.True);
            Assert.That(await Eval(restricted.Id, other), Is.False);
            Assert.That(await Eval(open.Id, other), Is.True);
        });
    }

    private sealed class FixedSiteContext(Guid site) : ISiteContext
    {
        public Guid? SiteId => site;
    }

    [Test]
    public async Task ListAll_CarriesEachTokensSites()
    {
        var site = Guid.NewGuid();
        await Service().CreateAsync(UserId, "Limited", null, [site]);
        await Service().CreateAsync(UserId, "Open", null);

        var all = await Service().ListAllAsync();

        Assert.That(all.Single(t => t.Token.Name == "Limited").SiteIds, Is.EqualTo(new[] { site }));
        Assert.That(all.Single(t => t.Token.Name == "Open").SiteIds, Is.Empty);
    }
}
