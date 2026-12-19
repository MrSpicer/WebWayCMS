using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using Serilog;
using Serilog.Core;
using Serilog.Events;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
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
        CmsHostSetup.AddCms(builder.Services, builder.Configuration, configure, CmsHostKinds.Admin, withDatabase: false);
        builder.Services.Configure<PublicUrlOptions>(o => o.BaseUrl = "https://www.example.com");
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
    public async Task RequestLogging_IsOnlyWiredWhenTheHostUsesSerilog()
    {
        var builder = WebApplication.CreateBuilder();
        var lines = new List<string>();
        var sink = Substitute.For<ILogEventSink>();
        sink.When(s => s.Emit(Arg.Any<LogEvent>())).Do(c => lines.Add(c.Arg<LogEvent>().MessageTemplate.Text));
        using var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        builder.Services.AddSerilog(logger);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddDbContext<CmsDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        CmsHostSetup.AddCms(builder.Services, builder.Configuration,
            cms => cms.AddPipelineStep(CmsPipelinePosition.Endpoints, a => a.MapGet("/probe", () => "reached")),
            CmsHostKinds.Rendering, withDatabase: false);
        builder.Services.Configure<PublicUrlOptions>(o => o.BaseUrl = "https://www.example.com");
        await using var app = builder.Build();
        app.UseWebWayCmsRendering();
        await app.StartAsync();
        using var client = new HttpClient();

        // The middleware writes to the process-wide logger, as a host's UseSerilog sets it.
        var previous = Log.Logger;
        Log.Logger = logger;
        try
        {
            await client.GetStringAsync(app.Urls.Single() + "/probe");
            await app.StopAsync();
        }
        finally
        {
            Log.Logger = previous;
        }

        Assert.That(lines, Has.Some.StartsWith("HTTP {RequestMethod}"));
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

        app.UseWebWayCmsRendering();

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

        Assert.That(() => strict.UseWebWayCmsRendering(), Throws.InvalidOperationException.With.Message.EqualTo("broken step"));
        Assert.That(after, Is.Zero);
        Assert.That(() => lenient.UseWebWayCmsRendering(throwOnError: false), Throws.Nothing);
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
        app.UseWebWayCmsRendering();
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

    [Test]
    public async Task BootSteps_RunOncePerSiteInThatSite_OrOnceWithNone()
    {
        var ran = new List<(string Step, Guid? Site)>();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        Func<IServiceProvider, CancellationToken, Task> Step(string name) => (services, _) =>
        {
            ran.Add((name, services.GetRequiredService<ISiteContext>().SiteId));
            return Task.CompletedTask;
        };
        await using var app = BuildApp(cms => cms
            .AddBootStep(CmsBootPosition.AfterContent, "roles", Step("roles"), CmsBootStepScope.NoSite)
            .AddBootStep(CmsBootPosition.AfterContent, "content", Step("content")));
        using (var scope = app.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<CmsDbContext>();
            context.AddRange(new SiteDTO { Id = first, Name = "A", IsDefault = true }, new SiteDTO { Id = second, Name = "B" });
            await context.SaveChangesAsync();
        }

        app.UseWebWayCmsRendering();

        Assert.That(ran, Is.EqualTo(new[] { ("roles", (Guid?)null), ("content", first), ("content", second) }));
    }
}
