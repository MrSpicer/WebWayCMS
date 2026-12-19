using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Extensions.Configuration;

using NUnit.Framework;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsStaticAssetsTests
{
    private const string ManifestJson = """
        {
          "Version": 1,
          "ManifestType": "Build",
          "Endpoints": [
            {
              "Route": "css/site.abc123.css",
              "AssetFile": "css/site.css",
              "Selectors": [],
              "ResponseHeaders": [
                { "Name": "Cache-Control", "Value": "max-age=31536000, immutable" },
                { "Name": "Content-Length", "Value": "10" },
                { "Name": "Content-Type", "Value": "text/css" },
                { "Name": "ETag", "Value": "\"abc123\"" },
                { "Name": "Last-Modified", "Value": "Tue, 01 Dec 2026 00:00:00 GMT" }
              ],
              "EndpointProperties": [
                { "Name": "fingerprint", "Value": "abc123" },
                { "Name": "label", "Value": "css/site.css" }
              ]
            }
          ]
        }
        """;

    private readonly string[] _skipVars =
    {
        "WEBWAYCMS_SKIP_MIGRATIONS", "WEBWAYCMS_SKIP_ROLESEED", "WEBWAYCMS_SKIP_CONTENTSEED",
        "WEBWAYCMS_SKIP_DEFAULTWIDGETS", "WEBWAYCMS_SKIP_DEFAULTPAGECONTROLLERS", "WEBWAYCMS_SKIP_CODEBASEDROUTES",
        "WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS", "WEBWAYCMS_SKIP_DEFAULTCONTENTTYPES"
    };
    private Dictionary<string, string?> _previous = new();
    private string? _manifestPath;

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
        if (_manifestPath is not null && File.Exists(_manifestPath))
            File.Delete(_manifestPath);
        _manifestPath = null;
    }

    private static WebApplication BuildApp(WebApplicationBuilder builder)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "ConnectionStrings:DefaultConnection", "Host=localhost;Database=test;Username=test;Password=test" }
        }).Build();
        builder.Services.AddWebWayCmsRendering(config);
        var app = builder.Build();
        app.UseWebWayCmsRendering(throwOnError: false);
        return app;
    }

    private static Endpoint[] Endpoints(WebApplication app)
        => ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).ToArray();

    [Test]
    public void Manifest_Present_MapsStaticAssetsAndGivesControllersTheAssetCollection()
    {
        var builder = WebApplication.CreateBuilder();
        _manifestPath = Path.Combine(AppContext.BaseDirectory,
            $"{builder.Environment.ApplicationName}.staticwebassets.endpoints.json");
        File.WriteAllText(_manifestPath, ManifestJson);

        using var app = BuildApp(builder);

        var endpoints = Endpoints(app);
        Assert.Multiple(() =>
        {
            Assert.That(endpoints.Select(e => e.Metadata.GetMetadata<StaticAssetDescriptor>()?.Route),
                Does.Contain("css/site.abc123.css"));
            Assert.That(endpoints.Where(e => e.Metadata.GetMetadata<StaticAssetDescriptor>() is null)
                    .Any(e => e.Metadata.GetMetadata<ResourceAssetCollection>() is not null),
                Is.True);
        });
    }

    [Test]
    public void Manifest_Missing_MapsNoStaticAssets()
    {
        var builder = WebApplication.CreateBuilder();
        var manifest = Path.Combine(AppContext.BaseDirectory,
            $"{builder.Environment.ApplicationName}.staticwebassets.endpoints.json");
        Assume.That(File.Exists(manifest), Is.False);

        using var app = BuildApp(builder);

        var endpoints = Endpoints(app);
        Assert.Multiple(() =>
        {
            Assert.That(endpoints.Any(e => e.Metadata.GetMetadata<StaticAssetDescriptor>() is not null), Is.False);
            Assert.That(endpoints.Any(e => e.Metadata.GetMetadata<ResourceAssetCollection>() is not null), Is.False);
        });
    }
}
