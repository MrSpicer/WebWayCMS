using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Startup;

namespace WebWayCMS.Core.Tests;

/// <summary>The admin host's entry points: each one registers an admin host that starts.</summary>
[TestFixture]
public class WebWayCmsAdminExtensionsTests
{
    private static readonly string[] SkipVars =
    [
        "WEBWAYCMS_SKIP_MIGRATIONS", "WEBWAYCMS_SKIP_ROLESEED", "WEBWAYCMS_SKIP_CONTENTSEED", "WEBWAYCMS_SKIP_DEFAULTSITE",
        "WEBWAYCMS_SKIP_DEFAULTWIDGETS", "WEBWAYCMS_SKIP_DEFAULTPAGECONTROLLERS", "WEBWAYCMS_SKIP_CODEBASEDROUTES",
        "WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS", "WEBWAYCMS_SKIP_DEFAULTCONTENTTYPES"
    ];

    private static readonly IConfiguration Configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=test;Password=test",
    }).Build();

    private Dictionary<string, string?> _previous = [];

    [SetUp]
    public void SetUp()
    {
        _previous = SkipVars.ToDictionary(v => v, Environment.GetEnvironmentVariable);
        foreach (var name in SkipVars)
            Environment.SetEnvironmentVariable(name, "true");
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var (name, value) in _previous)
            Environment.SetEnvironmentVariable(name, value);
    }

    private static IEnumerable<TestCaseData> EntryPoints()
    {
        Action<IWebWayCmsBuilder> configure = cms => cms.Services.AddSingleton("configured");
        TestCaseData Case(string name, Action<IServiceCollection> add, bool configured = false)
            => new TestCaseData(add, configured).SetArgDisplayNames(name);
        yield return Case("AddWebWayCms(configuration)", s => s.AddWebWayCms(Configuration));
        yield return Case("AddWebWayCms(configuration, configure)", s => s.AddWebWayCms(Configuration, configure), true);
        yield return Case("AddWebWayCmsAdmin(configuration)", s => s.AddWebWayCmsAdmin(Configuration));
        yield return Case("AddWebWayCmsAdmin(configuration, configure)", s => s.AddWebWayCmsAdmin(Configuration, configure), true);
        yield return Case("AddWebWayCms()", s => s
            .AddDbContext<CmsDbContext>(o => o.UseInMemoryDatabase("admin-entry"))
            .AddDbContext<AccountsDbContext>(o => o.UseInMemoryDatabase("admin-entry"))
            .AddWebWayCms());
    }

    [TestCaseSource(nameof(EntryPoints))]
    public void AddThenUse_StartsAnAdminHost(Action<IServiceCollection> add, bool configured)
    {
        var builder = WebApplication.CreateBuilder();
        add(builder.Services);
        using var app = builder.Build();

        var result = app.UseWebWayCms(throwOnError: false);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.SameAs(app));
            Assert.That(app.Services.GetRequiredService<CmsDeploymentOptions>().IsAdminMode, Is.True);
            Assert.That(app.Services.GetService<string>(), Is.EqualTo(configured ? "configured" : null));
        });
    }
}
