using System.Xml.Linq;

using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsKeyRepositoryTests
{
    [Test]
    public void Keys_InAnotherTenantsScope_AreKeptInTheMainDatabase()
    {
        var run = Guid.NewGuid();
        var opened = new List<Guid?>();
        var services = new ServiceCollection();
        services.AddDbContext<CmsDbContext>(o =>
        {
            opened.Add(TenantOverrideScope.TenantId);
            o.UseInMemoryDatabase($"{run}-{TenantOverrideScope.TenantId}");
        });
        using var provider = services.BuildServiceProvider();
        IXmlRepository repository = new CmsKeyRepository(provider, NullLoggerFactory.Instance);
        var tenant = Guid.NewGuid();

        using (TenantOverrideScope.Use(tenant))
        {
            repository.StoreElement(new XElement("key"), "key-1");
            Assert.That(repository.GetAllElements(), Has.Count.EqualTo(1));
            Assert.That(TenantOverrideScope.TenantId, Is.EqualTo(tenant), "the caller's tenant is restored");
        }

        Assert.That(opened, Is.Not.Empty.And.All.EqualTo(TenantDefaults.DefaultTenantId));
    }
}
