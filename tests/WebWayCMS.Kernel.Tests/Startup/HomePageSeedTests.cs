using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Hosting;
using WebWayCMS.Models.Page;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Startup;

namespace WebWayCMS.Kernel.Tests.Startup;

/// <summary>Any host seeds the kernel's Home page, once: the ledger keeps what an admin did to it since.</summary>
[TestFixture]
public class HomePageSeedTests
{
    private static readonly string[] SkipVars =
    [
        "WEBWAYCMS_SKIP_MIGRATIONS", "WEBWAYCMS_SKIP_DEFAULTWIDGETS", "WEBWAYCMS_SKIP_CODEBASEDROUTES",
        "WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS", "WEBWAYCMS_SKIP_DEFAULTCONTENTTYPES"
    ];

    private Dictionary<string, string?> _previous = [];
    private InMemoryDatabaseRoot _root = null!;

    [SetUp]
    public void SetUp()
    {
        _root = new InMemoryDatabaseRoot();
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

    /// <summary>Boots a kernel-only host on the test's database and runs <paramref name="work"/> on it as the system.</summary>
    private async Task BootAsync(Func<IServiceProvider, Task> work)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddDbContext<CmsDbContext>(o => o
            .UseInMemoryDatabase("home", _root)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        CmsHostSetup.AddCms(builder.Services, builder.Configuration, configure: null, CmsHostKinds.Rendering, withDatabase: false);
        builder.Services.Configure<PublicUrlOptions>(o => o.BaseUrl = "https://www.example.com");
        await using var app = builder.Build();
        app.UseWebWayCmsRendering();

        using var system = SystemActorScope.Begin();
        using var site = app.Services.GetRequiredService<ISiteScope>()
            .Use(app.Services.GetRequiredService<ISiteRegistry>().DefaultSiteId!.Value);
        using var scope = app.Services.CreateScope();
        await work(scope.ServiceProvider);
    }

    private static async Task<List<PageDTO>> PagesAsync(IServiceProvider services)
        => await services.GetRequiredService<IContentStore<PageDTO>>().GetAllAsync();

    private static Task<int> PageVersionsAsync(IServiceProvider services)
        => services.GetRequiredService<CmsDbContext>().Set<PageDTO>().CountAsync();

    [Test]
    public async Task AHostWithNoAdmin_SeedsAndPublishesHome_OnceOverManyBoots()
    {
        var versions = 0;
        await BootAsync(async services =>
        {
            var home = (await PagesAsync(services)).Single();
            Assert.That(home.Version.Title, Is.EqualTo("Home"));
            versions = await PageVersionsAsync(services);
        });

        await BootAsync(async services =>
        {
            Assert.That(await PagesAsync(services), Has.Count.EqualTo(1));
            Assert.That(await PageVersionsAsync(services), Is.EqualTo(versions));
        });
    }

    [Test]
    public async Task AnEditOfHome_SurvivesTheNextBoot()
    {
        await BootAsync(async services =>
        {
            var pages = services.GetRequiredService<IContentWriteHandlerRegistry>().GetHandler("pages")!;
            var home = (await PagesAsync(services)).Single();
            var model = (PageUpsertViewModel)(await pages.GetUpsertViewModelAsync(home.Version.NodeId, new QueryCollection()))!;
            // The form binder sets it; the property is init-only for code.
            typeof(PageUpsertViewModel).GetProperty(nameof(PageUpsertViewModel.Title))!.SetValue(model, "Welcome");
            Assert.That((await pages.SaveUpsertAsync(model)).Success, Is.True);
            Assert.That((await pages.PublishAsync(home.Version.NodeId)).Success, Is.True);
        });

        await BootAsync(async services => Assert.That((await PagesAsync(services)).Select(p => p.Version.Title), Is.EqualTo(new[] { "Welcome" })));
    }

    [Test]
    public async Task ADeletedHome_StaysDeletedOnTheNextBoot()
    {
        await BootAsync(async services =>
        {
            var pages = services.GetRequiredService<IContentWriteHandlerRegistry>().GetHandler("pages")!;
            var home = (await PagesAsync(services)).Single();
            Assert.That(await pages.DeleteAsync(home.Version.NodeId), Is.True);
        });

        await BootAsync(async services => Assert.That(await PagesAsync(services), Is.Empty));
    }
}
