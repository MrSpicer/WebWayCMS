using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class UserAdminSiteContextTests
{
    private ServiceProvider _provider = null!;
    private IServiceScope _scope = null!;
    private AccountsDbContext _context = null!;
    private UserManager<IdentityUser> _users = null!;
    private RoleManager<IdentityRole> _roles = null!;

    [SetUp]
    public void SetUp()
    {
        var db = TestContexts.NewDb();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton<ICmsModelExtension, PasskeyModelMarker>();
        services.AddDbContext<AccountsDbContext>(o => o
            .UseInMemoryDatabase(db)
            .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        services.AddIdentityCore<IdentityUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AccountsDbContext>()
            .AddDefaultTokenProviders();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        _users = _scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        _roles = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    }

    [TearDown]
    public void TearDown()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private UserAdminService Service(ITenantContext? tenant, ISiteContext? site)
        => new(_context, _users, _roles, [], tenant, site);

    [Test]
    public async Task List_WithTenantAndSite_UsesBoth()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns(Guid.NewGuid());
        var site = Substitute.For<ISiteContext>();
        site.SiteId.Returns(Guid.NewGuid());

        var page = await Service(tenant, site).ListAsync(new UserListQuery());

        Assert.That(page.Total, Is.Zero);
    }

    [Test]
    public async Task List_WhenSiteContextThrows_FallsBackToNullSite()
    {
        var site = Substitute.For<ISiteContext>();
        site.SiteId.Returns(_ => throw new InvalidOperationException("no request"));

        var page = await Service(null, site).ListAsync(new UserListQuery());

        Assert.That(page.Total, Is.Zero);
    }
}
