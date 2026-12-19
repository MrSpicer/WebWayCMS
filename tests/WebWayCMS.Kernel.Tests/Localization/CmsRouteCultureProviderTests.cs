using System.Globalization;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Localization;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Localization;

[TestFixture]
public class CmsRouteCultureProviderTests
{
    private static readonly SiteCultureInfo English = new("en-us", IsDefault: true, 0);
    private static readonly SiteCultureInfo French = new("fr-ca", IsDefault: false, 1);

    private static ISiteContext Site(params SiteCultureInfo[] cultures)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(cultures.ToList());
        return site;
    }

    private static HttpContext Context(ISiteContext? site = null, string? path = null, string? requestCulture = null, string? selection = null)
    {
        var context = new DefaultHttpContext();
        if (path != null)
            context.Request.Path = path;
        if (requestCulture != null)
            context.Items[CmsRequestCulture.ItemKey] = requestCulture;
        if (selection != null)
            context.Items[AdminCultureSelection.SelectionItemKey] = selection;

        var services = new ServiceCollection();
        if (site != null)
            services.AddSingleton(site);
        context.RequestServices = services.BuildServiceProvider();
        return context;
    }

    private static async Task<string?> Determine(
        ISiteContext? site, string? path = null, string? requestCulture = null, string? selection = null)
    {
        var context = Context(site, path, requestCulture, selection);
        var result = await new CmsRouteCultureProvider().DetermineProviderCultureResult(context);
        return result?.Cultures.SingleOrDefault().ToString();
    }

    private static async Task<(string? Culture, string? UICulture)> DetermineBoth(
        ISiteContext? site, string? path = null, string? selection = null, RequestLocalizationOptions? options = null)
    {
        var context = Context(site, path, selection: selection);
        var provider = new CmsRouteCultureProvider { Options = options };
        var result = await provider.DetermineProviderCultureResult(context);
        return (result?.Cultures.SingleOrDefault().ToString(), result?.UICultures.SingleOrDefault().ToString());
    }

    [Test]
    public async Task DetermineProviderCultureResult_RequestedCulture_AddsItToSupportedLists()
    {
        var options = new RequestLocalizationOptions
        {
            SupportedCultures = new List<CultureInfo> { CultureInfo.GetCultureInfo("en-us") },
            SupportedUICultures = new List<CultureInfo> { CultureInfo.GetCultureInfo("en-us") }
        };
        var provider = new CmsRouteCultureProvider { Options = options };

        var result = await provider.DetermineProviderCultureResult(Context(Site(English, French), "/fr-ca/about", "fr-ca"));

        Assert.Multiple(() =>
        {
            Assert.That(result?.Cultures.SingleOrDefault().ToString(), Is.EqualTo("fr-ca"));
            Assert.That(options.SupportedCultures!.Any(c => c.Name.Equals("fr-CA", StringComparison.OrdinalIgnoreCase)), Is.True);
            Assert.That(options.SupportedUICultures!.Any(c => c.Name.Equals("fr-CA", StringComparison.OrdinalIgnoreCase)), Is.True);
        });
    }

    [Test]
    public async Task DetermineProviderCultureResult_AlreadySupportedCulture_IsNotDuplicated()
    {
        var french = CultureInfo.GetCultureInfo("fr-ca");
        var options = new RequestLocalizationOptions
        {
            SupportedCultures = new List<CultureInfo> { french },
            SupportedUICultures = new List<CultureInfo> { french }
        };
        var provider = new CmsRouteCultureProvider { Options = options };

        await provider.DetermineProviderCultureResult(Context(Site(English, French), "/fr-ca/about", "fr-ca"));

        Assert.Multiple(() =>
        {
            Assert.That(options.SupportedCultures, Has.Count.EqualTo(1));
            Assert.That(options.SupportedUICultures, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task DetermineProviderCultureResult_NullSupportedLists_AreInitialized()
    {
        var options = new RequestLocalizationOptions
        {
            SupportedCultures = null,
            SupportedUICultures = null
        };
        var provider = new CmsRouteCultureProvider { Options = options };

        await provider.DetermineProviderCultureResult(Context(Site(English, French), "/fr-ca/about", "fr-ca"));

        Assert.Multiple(() =>
        {
            Assert.That(options.SupportedCultures, Has.Count.EqualTo(1));
            Assert.That(options.SupportedUICultures, Has.Count.EqualTo(1));
            Assert.That(options.SupportedCultures![0].Name, Is.EqualTo("fr-CA"));
        });
    }

    [Test]
    public void DetermineProviderCultureResult_NullContext_Throws()
        => Assert.That(
            () => new CmsRouteCultureProvider().DetermineProviderCultureResult(null!),
            Throws.ArgumentNullException);

    [TestCase("/wadmin")]
    [TestCase("/wadmin/pages")]
    [TestCase("/Identity/Account/Manage")]
    [TestCase("/Identity/Account/Manage/Email")]
    [TestCase("/identity/account/manage")]
    public async Task DetermineProviderCultureResult_AdminRequest_UsesNeutralCulture(string path)
        => Assert.That(await Determine(Site(English, French), path), Is.EqualTo(CultureInfo.InvariantCulture.Name));

    [TestCase("/wadmin-guide")]
    [TestCase("/Identity/Account/ManageX")]
    [TestCase("/Identity/Account/Login")]
    public async Task DetermineProviderCultureResult_AdminLookalike_FallsBackToSiteDefault(string path)
        => Assert.That(await Determine(Site(English, French), path), Is.EqualTo("en-us"));

    [TestCase("/fr-ca/about")]
    public async Task DetermineProviderCultureResult_RequestedCulture_UsesIt(string path)
        => Assert.That(await Determine(Site(English, French), path, "fr-ca"), Is.EqualTo("fr-ca"));

    [Test]
    public async Task DetermineProviderCultureResult_BareRequest_UsesSiteDefaultCulture()
        => Assert.That(await Determine(Site(English, French), "/about"), Is.EqualTo("en-us"));

    [Test]
    public async Task DetermineProviderCultureResult_InvalidRequestedCulture_UsesSiteDefault()
        => Assert.That(await Determine(Site(English, French), "/about", "not a culture"), Is.EqualTo("en-us"));

    [Test]
    public async Task DetermineProviderCultureResult_RequestedCultureNotEnabled_UsesSiteDefault()
        => Assert.That(await Determine(Site(English, French), "/about", "de-de"), Is.EqualTo("en-us"));

    [Test]
    public async Task DetermineProviderCultureResult_RequestedCultureWithoutCultures_ReturnsNull()
        => Assert.That(await Determine(Site(), "/about", "fr-ca"), Is.Null);

    [Test]
    public async Task DetermineProviderCultureResult_NoCultures_ReturnsNull()
        => Assert.That(await Determine(Site(), "/about"), Is.Null);

    [Test]
    public async Task DetermineProviderCultureResult_NoSiteContext_ReturnsNull()
        => Assert.That(await Determine(site: null, "/about"), Is.Null);


    [Test]
    public async Task DetermineProviderCultureResult_AdminSelection_UsesSelectionAsUICultureOnly()
    {
        var options = new RequestLocalizationOptions
        {
            SupportedCultures = new List<CultureInfo> { CultureInfo.GetCultureInfo("en-us") },
            SupportedUICultures = new List<CultureInfo> { CultureInfo.GetCultureInfo("en-us") }
        };

        var (culture, uiCulture) = await DetermineBoth(Site(English, French), "/wadmin/pages", "fr-ca", options);

        Assert.Multiple(() =>
        {
            Assert.That(culture, Is.EqualTo(CultureInfo.InvariantCulture.Name));
            Assert.That(uiCulture, Is.EqualTo("fr-ca"));
            Assert.That(options.SupportedCultures!.Any(c => c.Name == CultureInfo.InvariantCulture.Name), Is.True);
            Assert.That(options.SupportedUICultures!.Any(c => c.Name.Equals("fr-CA", StringComparison.OrdinalIgnoreCase)), Is.True);
        });
    }

    [Test]
    public async Task DetermineProviderCultureResult_AdminDefaultCultureSelection_IsStillTheUICulture()
    {
        var (culture, uiCulture) = await DetermineBoth(Site(English, French), "/wadmin/pages", "en-us");

        Assert.Multiple(() =>
        {
            Assert.That(culture, Is.EqualTo(CultureInfo.InvariantCulture.Name));
            Assert.That(uiCulture, Is.EqualTo("en-us"));
        });
    }

    [Test]
    public async Task DetermineProviderCultureResult_AdminWithoutOptions_StillReturnsTheSelection()
    {
        var (culture, uiCulture) = await DetermineBoth(Site(English, French), "/wadmin/pages", "fr-ca");

        Assert.Multiple(() =>
        {
            Assert.That(culture, Is.EqualTo(CultureInfo.InvariantCulture.Name));
            Assert.That(uiCulture, Is.EqualTo("fr-ca"));
        });
    }

    [Test]
    public async Task DetermineProviderCultureResult_IdentityWithSelection_ReturnsSelection()
    {
        var result = await DetermineBoth(Site(English, French), "/Identity/Account/Login", "fr-ca");

        Assert.That(result.UICulture, Is.EqualTo("fr-ca"));
    }

    [Test]
    public async Task DetermineProviderCultureResult_IdentityWithDisabledSelection_FallsBackToSiteDefault()
    {
        var (culture, _) = await DetermineBoth(Site(English, French), "/Identity/Account/Login", "de");

        Assert.That(culture, Is.EqualTo("en-us"));
    }

    [Test]
    public async Task DetermineProviderCultureResult_AdminWithDisabledSelection_StaysNeutral()
    {
        var (culture, uiCulture) = await DetermineBoth(Site(English, French), "/wadmin/pages", "de");

        Assert.Multiple(() =>
        {
            Assert.That(culture, Is.EqualTo(CultureInfo.InvariantCulture.Name));
            Assert.That(uiCulture, Is.EqualTo(CultureInfo.InvariantCulture.Name));
        });
    }

    [Test]
    public async Task DetermineProviderCultureResult_AdminSelectionWithoutCultures_StaysNeutral()
    {
        var result = await DetermineBoth(Site(), "/wadmin/pages", "fr-ca");

        Assert.That(result.Culture, Is.EqualTo(CultureInfo.InvariantCulture.Name));
    }

    [Test]
    public async Task DetermineProviderCultureResult_UnsetPath_UsesSiteDefault()
    {
        var context = Context(Site(English, French));
        context.Request.Path = new PathString(null);
        Assert.That(context.Request.Path.ToString(), Is.EqualTo(string.Empty), "test setup: path renders empty");

        var result = await new CmsRouteCultureProvider().DetermineProviderCultureResult(context);

        Assert.That(result?.Cultures.SingleOrDefault().ToString(), Is.EqualTo("en-us"));
    }
}

[TestFixture]
public class CmsLocalizationRegistrationTests
{
    private static ServiceProvider BuildServices(bool renderingMode)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "ConnectionStrings:DefaultConnection", "Host=localhost;Database=test;Username=test;Password=test" }
            })
            .Build();

        var builder = WebApplication.CreateBuilder();
        if (renderingMode)
            builder.Services.AddWebWayCmsRendering(config);
        else
            CmsHostSetup.AddCms(builder.Services, config, null, CmsHostKinds.Admin, withDatabase: false);
        return builder.Services.BuildServiceProvider();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ConfigureLocalization_SetsResourcesPath(bool renderingMode)
    {
        using var provider = BuildServices(renderingMode);

        Assert.That(provider.GetRequiredService<IOptions<LocalizationOptions>>().Value.ResourcesPath, Is.EqualTo("Resources"));
        Assert.That(provider.GetService(typeof(Microsoft.AspNetCore.Mvc.Localization.IViewLocalizer)), Is.Not.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ConfigureLocalization_InstallsRouteProvider_AndDropsFrameworkProviders(bool renderingMode)
    {
        using var provider = BuildServices(renderingMode);

        var options = provider.GetRequiredService<IOptions<RequestLocalizationOptions>>().Value;

        Assert.Multiple(() =>
        {
            Assert.That(options.RequestCultureProviders.First(), Is.TypeOf<CmsRouteCultureProvider>());
            Assert.That(options.RequestCultureProviders, Has.None.InstanceOf<QueryStringRequestCultureProvider>());
            Assert.That(options.RequestCultureProviders, Has.None.InstanceOf<CookieRequestCultureProvider>());
            Assert.That(options.RequestCultureProviders, Has.None.InstanceOf<AcceptLanguageHeaderRequestCultureProvider>());
            Assert.That(options.DefaultRequestCulture.Culture, Is.EqualTo(CultureInfo.InvariantCulture));
        });
    }

    [Test]
    public void ConfigureLocalization_HostProvidersAddedAfter_AreKept()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "ConnectionStrings:DefaultConnection", "Host=localhost;Database=test;Username=test;Password=test" }
            })
            .Build();

        var builder = WebApplication.CreateBuilder();
        builder.Services.AddWebWayCmsRendering(config);
        builder.Services.Configure<RequestLocalizationOptions>(
            o => o.RequestCultureProviders.Add(new HostCultureProvider()));
        using var provider = builder.Services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<RequestLocalizationOptions>>().Value;

        Assert.Multiple(() =>
        {
            Assert.That(options.RequestCultureProviders.First(), Is.TypeOf<CmsRouteCultureProvider>());
            Assert.That(options.RequestCultureProviders, Has.Some.InstanceOf<HostCultureProvider>());
        });
    }

    private sealed class HostCultureProvider : RequestCultureProvider
    {
        public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
            => Task.FromResult<ProviderCultureResult?>(null);
    }
}
