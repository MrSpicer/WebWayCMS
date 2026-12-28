using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using NUnit.Framework;

using WebWayCMS.Retention;

namespace WebWayCMS.Host.Tests.Startup;

/// <summary>Which hosts delete old data: a rendering-only host only when told to, and never one that prepares no database.</summary>
[TestFixture]
public class CmsRetentionRegistrationTests
{
    private static bool RunsOnARenderingHost(params (string Key, string? Value)[] settings)
    {
        var values = settings.ToDictionary(s => s.Key, s => s.Value);
        values["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=test;Password=test";
        var services = WebApplication.CreateBuilder().Services;
        services.AddWebWayCmsRendering(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        return services.Any(s => s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(DataRetentionService));
    }

    [Test]
    public void ARenderingHost_RunsRetentionOnlyWhenEnabled()
    {
        Assert.Multiple(() =>
        {
            Assert.That(RunsOnARenderingHost(), Is.False);
            Assert.That(RunsOnARenderingHost(("DataRetention:Enabled", "false")), Is.False);
            Assert.That(RunsOnARenderingHost(("DataRetention:Enabled", "true")), Is.True);
            Assert.That(RunsOnARenderingHost(("DataRetention:Enabled", "true"),
                ("Tenancy:Mode", "Isolated"), ("Tenancy:Tenants:0:TenantId", Guid.NewGuid().ToString()),
                ("Tenancy:Tenants:0:ConnectionString", "Host=localhost;Database=a")), Is.False, "an isolated host");
        });
    }
}
