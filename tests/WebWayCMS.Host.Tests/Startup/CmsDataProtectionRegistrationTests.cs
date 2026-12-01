using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsDataProtectionRegistrationTests
{
    private static ServiceProvider Build(params (string Key, string? Value)[] settings)
    {
        var values = new Dictionary<string, string?>
        {
            { "ConnectionStrings:DefaultConnection", "Host=localhost;Database=test;Username=test;Password=test" }
        };
        foreach (var (key, value) in settings)
            values[key] = value;
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var services = WebApplication.CreateBuilder().Services;
        services.AddWebWayCmsRendering(config);
        return services.BuildServiceProvider();
    }

    [Test]
    public void Default_PersistsKeysToTheCmsDatabaseUnderTheCmsName()
    {
        using var sp = Build();

        Assert.Multiple(() =>
        {
            Assert.That(sp.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository,
                Is.InstanceOf<EntityFrameworkCoreXmlRepository<CmsDbContext>>());
            Assert.That(sp.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator,
                Is.EqualTo(CmsDataProtectionOptions.DefaultApplicationName));
        });
    }

    [Test]
    public void ConfiguredApplicationName_IsTheDiscriminator()
    {
        using var sp = Build(("DataProtection:ApplicationName", "my-site"));

        Assert.That(sp.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator,
            Is.EqualTo("my-site"));
    }

    [Test]
    public void PersistToDatabaseFalse_LeavesTheFrameworkDefault()
    {
        using var sp = Build(("DataProtection:PersistToDatabase", "false"));

        Assert.That(sp.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository,
            Is.Not.InstanceOf<EntityFrameworkCoreXmlRepository<CmsDbContext>>());
    }

    [Test]
    public void EmptyApplicationName_FailsValidationAndConfiguresNothing()
    {
        using var sp = Build(("DataProtection:ApplicationName", " "));

        Assert.Multiple(() =>
        {
            Assert.That(() => sp.GetRequiredService<IOptions<CmsDataProtectionOptions>>().Value,
                Throws.InstanceOf<OptionsValidationException>());
            Assert.That(sp.GetRequiredService<IOptions<KeyManagementOptions>>().Value.XmlRepository,
                Is.Not.InstanceOf<EntityFrameworkCoreXmlRepository<CmsDbContext>>());
        });
    }
}
