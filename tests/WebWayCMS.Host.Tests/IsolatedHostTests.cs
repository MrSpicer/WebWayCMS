using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests;

/// <summary>A host with <c>Tenancy:Mode=Isolated</c> that references everything has no part that needs the catalog.</summary>
[TestFixture]
public class IsolatedHostTests
{
    private static WebApplication Build(bool isolated)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
            ApplicationName = typeof(IsolatedHostTests).Assembly.GetName().Name
        });
        builder.Configuration.AddInMemoryCollection(isolated
            ? new Dictionary<string, string?>
            {
                ["Tenancy:Mode"] = "Isolated",
                ["Tenancy:Tenants:0:TenantId"] = "7e4a0000-0000-4000-8000-000000000002",
                ["Tenancy:Tenants:0:ConnectionString"] = "Host=localhost;Database=tenant;Username=u;Password=p"
            }
            : new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=u;Password=p"
            });
        CmsHostSetup.AddCms(builder.Services, builder.Configuration, configure: null, CmsHostKinds.Rendering,
            moduleAssemblies: ModuleClosure.AllModules);
        return builder.Build();
    }

    private static List<string> IdentityRoutes(WebApplication app)
    {
        app.ConfigureCmsPipeline();
        return ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText ?? string.Empty)
            .Where(r => r.TrimStart('/').StartsWith("Identity/", StringComparison.OrdinalIgnoreCase)).ToList();
    }

    [Test]
    public void AnIsolatedHost_HasNoAccounts()
    {
        using var app = Build(isolated: true);
        using var scope = app.Services.CreateScope();

        Assert.Multiple(() =>
        {
            Assert.That(scope.ServiceProvider.GetService<AccountsDbContext>(), Is.Null);
            Assert.That(scope.ServiceProvider.GetService<ApiTokensMigrationsDbContext>(), Is.Null);
            Assert.That(scope.ServiceProvider.GetService<UserManager<IdentityUser>>(), Is.Null);
            Assert.That(scope.ServiceProvider.GetService<CmsDbContext>(), Is.Not.Null);
            Assert.That(IdentityRoutes(app), Is.Empty);
        });
    }

    [Test]
    public void ARenderingHost_WithTheCatalog_KeepsThem()
    {
        using var app = Build(isolated: false);
        using var scope = app.Services.CreateScope();

        Assert.Multiple(() =>
        {
            Assert.That(scope.ServiceProvider.GetService<AccountsDbContext>(), Is.Not.Null);
            Assert.That(IdentityRoutes(app), Has.Some.Contains("Login").And.Some.Contains("Passkey"));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ARenderingHost_MapsNoAdminController(bool isolated)
    {
        using var app = Build(isolated);
        app.ConfigureCmsPipeline();

        Assert.That(((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints)
            .Select(e => e.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo)
            .Where(t => t?.Name.StartsWith("Admin", StringComparison.Ordinal) == true).Select(t => t!.Name).Distinct(), Is.Empty);
    }
}
