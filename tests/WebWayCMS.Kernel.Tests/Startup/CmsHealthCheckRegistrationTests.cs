using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

using NUnit.Framework;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsHealthCheckRegistrationTests
{
    private readonly string[] _skipVars =
    {
        "WEBWAYCMS_SKIP_MIGRATIONS", "WEBWAYCMS_SKIP_ROLESEED", "WEBWAYCMS_SKIP_CONTENTSEED",
        "WEBWAYCMS_SKIP_DEFAULTWIDGETS", "WEBWAYCMS_SKIP_DEFAULTPAGECONTROLLERS", "WEBWAYCMS_SKIP_CODEBASEDROUTES",
        "WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS", "WEBWAYCMS_SKIP_DEFAULTCONTENTTYPES"
    };
    private Dictionary<string, string?> _previous = new();

    [SetUp]
    public void SetUp()
    {
        _previous = _skipVars.ToDictionary(v => v, Environment.GetEnvironmentVariable);
        foreach (var v in _skipVars)
            Environment.SetEnvironmentVariable(v, "true");
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var (k, v) in _previous)
            Environment.SetEnvironmentVariable(k, v);
    }

    private static WebApplication BuildApp(params (string Key, string? Value)[] settings)
    {
        var values = new Dictionary<string, string?>
        {
            { "ConnectionStrings:DefaultConnection", "Host=localhost;Database=test;Username=test;Password=test" }
        };
        foreach (var (key, value) in settings)
            values[key] = value;
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var builder = WebApplication.CreateBuilder();
        builder.Services.AddWebWayCmsRendering(config);
        var app = builder.Build();
        app.UseWebWayCmsRendering(throwOnError: false);
        return app;
    }

    private static string[] RoutePatterns(WebApplication app)
        => ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/'))
            .ToArray();

    [Test]
    public void Default_RegistersTheDatabaseReadinessCheck()
    {
        using var app = BuildApp();

        var registrations = app.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
        var database = registrations.Single(r => r.Name == "database");
        Assert.That(database.Tags, Does.Contain(CmsHealthCheckOptions.ReadyTag));
    }

    [Test]
    public void Default_MapsLiveAndReadyEndpoints()
    {
        using var app = BuildApp();

        Assert.That(RoutePatterns(app), Is.SupersetOf(new[] { "/healthz/live", "/healthz/ready" }));
    }

    [Test]
    public void ConfiguredPaths_AreMapped()
    {
        using var app = BuildApp(("HealthChecks:LivePath", "/up"), ("HealthChecks:ReadyPath", "/ready"));

        var patterns = RoutePatterns(app);
        Assert.Multiple(() =>
        {
            Assert.That(patterns, Is.SupersetOf(new[] { "/up", "/ready" }));
            Assert.That(patterns, Has.None.EqualTo("/healthz/live"));
        });
    }

    [Test]
    public void Disabled_MapsNoHealthEndpoints()
    {
        using var app = BuildApp(("HealthChecks:Enabled", "false"));

        Assert.That(RoutePatterns(app), Has.None.StartsWith("/healthz"));
    }

    [Test]
    public void InvalidPaths_FailValidation()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "ConnectionStrings:DefaultConnection", "Host=localhost;Database=test;Username=test;Password=test" },
            { "HealthChecks:LivePath", "/same" },
            { "HealthChecks:ReadyPath", "/same" }
        }).Build();
        var services = WebApplication.CreateBuilder().Services;
        services.AddWebWayCmsRendering(config);
        using var sp = services.BuildServiceProvider();

        Assert.That(() => sp.GetRequiredService<IOptions<CmsHealthCheckOptions>>().Value,
            Throws.InstanceOf<OptionsValidationException>());
    }
}
