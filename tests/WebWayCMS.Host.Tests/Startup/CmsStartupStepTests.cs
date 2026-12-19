using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Hosting;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

/// <summary>The boot and pipeline steps modules add, and the promises their positions make.</summary>
[TestFixture]
public class CmsStartupStepTests
{
    private static readonly string[] SkipVars =
    [
        "WEBWAYCMS_SKIP_MIGRATIONS", "WEBWAYCMS_SKIP_ROLESEED", "WEBWAYCMS_SKIP_CONTENTSEED", "WEBWAYCMS_SKIP_DEFAULTSITE",
        "WEBWAYCMS_SKIP_DEFAULTWIDGETS", "WEBWAYCMS_SKIP_DEFAULTPAGECONTROLLERS", "WEBWAYCMS_SKIP_CODEBASEDROUTES",
        "WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS", "WEBWAYCMS_SKIP_DEFAULTCONTENTTYPES"
    ];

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

    private static WebApplication BuildApp(Action<IWebWayCmsBuilder> configure)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var db = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<CmsDbContext>(o => o.UseInMemoryDatabase(db));
        builder.Services.AddDbContext<AccountsDbContext>(o => o.UseInMemoryDatabase(db));
        builder.Services.AddWebWayCms();
        builder.Services.Configure<PublicUrlOptions>(o => o.BaseUrl = "https://www.example.com");
        configure(new WebWayCmsBuilder(builder.Services, new ConfigurationBuilder().Build()));
        return builder.Build();
    }

    [Test]
    public void AddSteps_InvalidArgs_Throw()
    {
        var cms = new WebWayCmsBuilder(new ServiceCollection(), new ConfigurationBuilder().Build());

        Assert.Multiple(() =>
        {
            Assert.That(() => cms.AddBootStep(CmsBootPosition.AfterContent, " ", (_, _) => Task.CompletedTask), Throws.ArgumentException);
            Assert.That(() => cms.AddBootStep(CmsBootPosition.AfterContent, "x", null!), Throws.ArgumentNullException);
            Assert.That(() => cms.AddPipelineStep(CmsPipelinePosition.Endpoints, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task BootSteps_RunByPosition_ThenInRegistrationOrder_EachOnItsOwnScope()
    {
        var ran = new List<string>();
        var contexts = new HashSet<CmsDbContext>();
        Func<IServiceProvider, CancellationToken, Task> Step(string name) => (services, _) =>
        {
            ran.Add(name);
            contexts.Add(services.GetRequiredService<CmsDbContext>());
            return Task.CompletedTask;
        };
        await using var app = BuildApp(cms => cms
            .AddBootStep(CmsBootPosition.AfterContent, "last", Step("last"))
            .AddBootStep(CmsBootPosition.BeforeRegistrations, "first", Step("first"))
            .AddBootStep(CmsBootPosition.BeforeContent, "middle", Step("middle"))
            .AddBootStep(CmsBootPosition.BeforeRegistrations, "second", Step("second")));

        app.UseWebWayCms();

        Assert.Multiple(() =>
        {
            Assert.That(ran, Is.EqualTo(new[] { "first", "second", "middle", "last" }));
            Assert.That(contexts, Has.Count.EqualTo(4));
        });
    }

    [Test]
    public async Task AFailingBootStep_StopsTheBoot_UnlessTheHostTurnedThatOff()
    {
        var after = 0;
        void Configure(IWebWayCmsBuilder cms) => cms
            .AddBootStep(CmsBootPosition.AfterContent, "broken", (_, _) => throw new InvalidOperationException("broken step"))
            .AddBootStep(CmsBootPosition.AfterContent, "next", (_, _) => { after++; return Task.CompletedTask; });
        await using var strict = BuildApp(Configure);
        await using var lenient = BuildApp(Configure);

        Assert.That(() => strict.UseWebWayCms(), Throws.InvalidOperationException.With.Message.EqualTo("broken step"));
        Assert.That(after, Is.Zero);
        Assert.That(() => lenient.UseWebWayCms(throwOnError: false), Throws.Nothing);
        Assert.That(after, Is.EqualTo(1));
    }

    [Test]
    public async Task PipelineSteps_PassARequestInPositionOrder_AndSeeWhatTheirPositionPromises()
    {
        var seen = new List<(string Step, bool EndpointKnown)>();
        Action<WebApplication> Record(string name) => app => app.Use((context, next) =>
        {
            seen.Add((name, context.GetEndpoint() != null));
            return next(context);
        });
        await using var app = BuildApp(cms => cms
            .AddPipelineStep(CmsPipelinePosition.Endpoints, a => a.MapGet("/probe", () => "reached"))
            .AddPipelineStep(CmsPipelinePosition.AfterRouting, Record("after routing"))
            .AddPipelineStep(CmsPipelinePosition.BeforeRouting, Record("before routing"))
            .AddPipelineStep(CmsPipelinePosition.Authentication, Record("authentication")));
        app.UseWebWayCms();
        await app.StartAsync();
        using var client = new HttpClient();

        var body = await client.GetStringAsync(app.Urls.Single() + "/probe");

        await app.StopAsync();
        Assert.Multiple(() =>
        {
            Assert.That(body, Is.EqualTo("reached"));
            Assert.That(seen, Is.EqualTo(new[] { ("authentication", false), ("before routing", false), ("after routing", true) }));
        });
    }
}
