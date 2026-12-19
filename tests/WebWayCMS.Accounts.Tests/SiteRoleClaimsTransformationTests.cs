using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteRoleClaimsTransformationTests
{
    private const string UserId = "u1";
    private AccountsDbContext _context = null!;
    private ISiteContext _siteContext = null!;
    private ITenantContext _tenantContext = null!;
    private IHttpContextAccessor _accessor = null!;
    private SiteRoleClaimsTransformation _transformation = null!;

    [SetUp]
    public async Task SetUp()
    {
        _context = TestContexts.Accounts(TestContexts.NewDb());
        _context.Set<Microsoft.AspNetCore.Identity.IdentityUser>().Add(new Microsoft.AspNetCore.Identity.IdentityUser { Id = UserId, UserName = "u@x", Email = "u@x" });
        await _context.SaveChangesAsync();
        _siteContext = Substitute.For<ISiteContext>();
        _tenantContext = Substitute.For<ITenantContext>();
        _accessor = Substitute.For<IHttpContextAccessor>();
        _accessor.HttpContext.Returns(new DefaultHttpContext());
        _transformation = new SiteRoleClaimsTransformation(_context, _siteContext, _tenantContext, _accessor);
    }

    [TearDown]
    public void TearDown() => _context.Dispose();

    private async Task AddGrant(Guid? scopeId, SiteGrantScope scope, string role)
    {
        _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO { Id = Guid.NewGuid(), UserId = UserId, RoleName = role, Scope = scope, ScopeId = scopeId });
        await _context.SaveChangesAsync();
    }

    private static ClaimsPrincipal Principal(string? userId = UserId)
    {
        var claims = new List<Claim>(capacity: 3);
        if (userId != null)
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
        claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    [Test]
    public void Constructor_And_NullPrincipal_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new SiteRoleClaimsTransformation(null!, _siteContext, _tenantContext, _accessor), Throws.ArgumentNullException);
            Assert.That(() => new SiteRoleClaimsTransformation(_context, null!, _tenantContext, _accessor), Throws.ArgumentNullException);
            Assert.That(() => new SiteRoleClaimsTransformation(_context, _siteContext, null!, _accessor), Throws.ArgumentNullException);
            Assert.That(() => new SiteRoleClaimsTransformation(_context, _siteContext, _tenantContext, null!), Throws.ArgumentNullException);
            Assert.That(() => _transformation.TransformAsync(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task UnauthenticatedPrincipal_IsReturnedUnchanged()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity());
        Assert.That(await _transformation.TransformAsync(principal), Is.SameAs(principal));
    }

    [Test]
    public async Task Transform_ReplacesCookieRolesWithApplicableGrants_AndIsMemoized()
    {
        var site = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        _siteContext.SiteId.Returns(site);
        _tenantContext.TenantId.Returns(tenant);
        await AddGrant(null, SiteGrantScope.System, "SystemRole");
        await AddGrant(tenant, SiteGrantScope.Tenant, "TenantRole");
        await AddGrant(site, SiteGrantScope.Site, "SiteRole");
        await AddGrant(Guid.NewGuid(), SiteGrantScope.Site, "OtherSiteRole");
        await AddGrant(Guid.NewGuid(), SiteGrantScope.Tenant, "OtherTenantRole");
        var principal = Principal();

        var first = await _transformation.TransformAsync(principal);
        var second = await _transformation.TransformAsync(principal);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.SameAs(second));
            Assert.That(first.HasClaim("wwc:system_admin", "true"), Is.False);
            Assert.That(first.IsInRole("Admin"), Is.False, "the cookie's Admin claim is removed");
            Assert.That(first.IsInRole("SystemRole"), Is.True);
            Assert.That(first.IsInRole("TenantRole"), Is.True);
            Assert.That(first.IsInRole("SiteRole"), Is.True);
            Assert.That(first.IsInRole("OtherSiteRole"), Is.False);
            Assert.That(first.IsInRole("OtherTenantRole"), Is.False);
            Assert.That(principal.IsInRole("Admin"), Is.True, "the original principal is not mutated");
        });
    }

    [Test]
    public async Task Transform_SystemAdminGrant_AddsSystemAdminClaimAndRole()
    {
        _siteContext.SiteId.Returns(Guid.NewGuid());
        _tenantContext.TenantId.Returns(Guid.NewGuid());
        await AddGrant(null, SiteGrantScope.System, "Admin");

        var result = await _transformation.TransformAsync(Principal());

        Assert.Multiple(() =>
        {
            Assert.That(result.HasClaim("wwc:system_admin", "true"), Is.True);
            Assert.That(result.IsInRole("Admin"), Is.True);
        });
    }

    [Test]
    public async Task Transform_NoUserOrSiteThrow_StillProducesACopy()
    {
        _siteContext.SiteId.Returns(_ => throw new InvalidOperationException("no site"));
        _tenantContext.TenantId.Returns(Guid.NewGuid());
        _accessor.HttpContext = null;
        var anonymous = await _transformation.TransformAsync(Principal(userId: null));
        var noSite = await _transformation.TransformAsync(Principal());
        Assert.Multiple(() =>
        {
            Assert.That(anonymous.IsInRole("Admin"), Is.False);
            Assert.That(noSite.IsInRole("Admin"), Is.False);
        });
    }
}
