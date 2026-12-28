using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Models.Shared;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class VariantStatusStripViewComponentTests
{
    private IAdminHandlerRegistry _registry = null!;
    private ISiteContext _site = null!;
    private ContentVariantScope _scope = null!;

    private static readonly SiteCultureInfo[] TwoCultures =
    [
        new("en", true, 0),
        new("fr", false, 1),
    ];

    private static readonly SiteCultureInfo[] ThreeCultures =
    [
        new("en", true, 0),
        new("fr", false, 1),
        new("es", false, 2),
        new("de", false, 3),
    ];

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<IAdminHandlerRegistry>();
        // NSubstitute would otherwise hand back an auto-substituted handler for every key.
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _site = Substitute.For<ISiteContext>();
        _scope = new ContentVariantScope();
    }

    private VariantStatusStripViewComponent Component(string query = "")
    {
        var component = new VariantStatusStripViewComponent(_site, _scope, _registry);
        var http = new DefaultHttpContext();
        http.Request.Path = "/wadmin/pages/edit/1";
        http.Request.QueryString = new QueryString(query);
        var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary());
        var actionContext = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var viewContext = new ViewContext(
            actionContext,
            Substitute.For<IView>(),
            viewData,
            new TempDataDictionary(http, Substitute.For<ITempDataProvider>()),
            TextWriter.Null,
            new HtmlHelperOptions());
        component.ViewComponentContext = new ViewComponentContext(
            new ViewComponentDescriptor(),
            new Dictionary<string, object?>(),
            HtmlEncoder.Default,
            viewContext,
            TextWriter.Null);
        return component;
    }

    private void Handler(bool cultureNeutral = false)
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.IsCultureNeutral.Returns(cultureNeutral);
        handler.GetVariantsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns([
                new ContentVariantSummary(string.Empty, string.Empty, IsPublished: true, HasDraft: false, CurrentVersionNumber: 1),
                new ContentVariantSummary("fr", string.Empty, IsPublished: true, HasDraft: true, CurrentVersionNumber: 2),
                new ContentVariantSummary("de", string.Empty, IsPublished: false, HasDraft: true, CurrentVersionNumber: 1),
                new ContentVariantSummary(string.Empty, "seg", IsPublished: false, HasDraft: true, CurrentVersionNumber: 1),
            ]);
        _registry.GetHandler("pages").Returns(handler);
    }

    [Test]
    public async Task Invoke_NoNodeOrNoRegistryOrModal_ReturnsEmptyContent()
    {
        _site.Cultures.Returns(TwoCultures);
        Handler();

        Assert.Multiple(async () =>
        {
            Assert.That((await Component().InvokeAsync(null, Guid.NewGuid())).GetType(),
                Is.EqualTo(typeof(ContentViewComponentResult)), "no content type");
            Assert.That((await Component().InvokeAsync("pages", null)).GetType(),
                Is.EqualTo(typeof(ContentViewComponentResult)), "no node");
            Assert.That((await Component().InvokeAsync("pages", Guid.Empty)).GetType(),
                Is.EqualTo(typeof(ContentViewComponentResult)), "an empty node");
            Assert.That((await new VariantStatusStripViewComponent(_site, _scope, null!).InvokeAsync("pages", Guid.NewGuid())).GetType(),
                Is.EqualTo(typeof(ContentViewComponentResult)), "no handler registry");
            Assert.That((await Component(query: "?modal=1").InvokeAsync("pages", Guid.NewGuid())).GetType(),
                Is.EqualTo(typeof(ContentViewComponentResult)), "the picker modal");
        });
    }

    [Test]
    public async Task Invoke_UnknownOrCultureNeutralHandler_ReturnsEmptyContent()
    {
        _site.Cultures.Returns(TwoCultures);

        Assert.Multiple(async () =>
        {
            Assert.That((await Component().InvokeAsync("widgets", Guid.NewGuid())).GetType(),
                Is.EqualTo(typeof(ContentViewComponentResult)), "no handler for the type");
            Handler(cultureNeutral: true);
            Assert.That((await Component().InvokeAsync("pages", Guid.NewGuid())).GetType(),
                Is.EqualTo(typeof(ContentViewComponentResult)), "a culture-neutral screen");
        });
    }

    [Test]
    public async Task Invoke_OneCultureSite_ReturnsEmptyContent()
    {
        _site.Cultures.Returns([new SiteCultureInfo("en", true, 0)]);
        Handler();

        Assert.That((await Component().InvokeAsync("pages", Guid.NewGuid())).GetType(),
            Is.EqualTo(typeof(ContentViewComponentResult)));
    }

    [Test]
    public async Task Invoke_ListsEachCulturesStateWithTheSelectedOneMarked()
    {
        _site.Cultures.Returns(ThreeCultures);
        Handler();
        using (_scope.Use(new ContentVariant("fr", string.Empty)))
        {
            var result = (ViewViewComponentResult)await Component().InvokeAsync("pages", Guid.NewGuid());

            var model = (WebWayCMS.Admin.Partials.VariantStatusStripModel)result.ViewData.Model!;
            Assert.Multiple(() =>
            {
                Assert.That(model.ReturnUrl, Is.EqualTo("/wadmin/pages/edit/1"));
                Assert.That(model.Items.Select(i => (i.Culture, i.State, i.IsCurrent)), Is.EqualTo(new[]
                {
                    ("en", "Live", false),
                    ("fr", "Live · Draft", true),
                    ("es", "Not translated", false),
                    ("de", "Draft", false),
                }), "the segment variant is not the culture strip's; unknown cultures read Not translated");
                Assert.That(model.Items.Select(i => i.Label), Is.EqualTo(new[] { "English", "Français", "Español", "Deutsch" }),
                    "each language is named in itself");
            });
        }
    }

    [Test]
    public async Task Invoke_DraftOnlyCulture_ShowsDraftAndTheDefaultSelected()
    {
        _site.Cultures.Returns(TwoCultures);
        Handler();

        var result = (ViewViewComponentResult)await Component().InvokeAsync("pages", Guid.NewGuid());

        var model = (WebWayCMS.Admin.Partials.VariantStatusStripModel)result.ViewData.Model!;
        Assert.That(model.Items.Select(i => (i.Culture, i.State, i.IsCurrent)), Is.EqualTo(new[]
        {
            ("en", "Live", true),
            ("fr", "Live · Draft", false),
        }));
    }

    [Test]
    public void Constructor_NullDependency_Throws()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new VariantStatusStripViewComponent(null!, Substitute.For<IContentVariantScope>()), Throws.ArgumentNullException);
            Assert.That(() => new VariantStatusStripViewComponent(Substitute.For<ISiteContext>(), null!), Throws.ArgumentNullException);
        });
    }

    [TestCase(true, "Tabs")]
    [TestCase(false, null)]
    public async Task Invoke_Tabs_PicksTheTabsView(bool tabs, string? view)
    {
        _site.Cultures.Returns(TwoCultures);
        Handler();

        var result = (ViewViewComponentResult)await Component().InvokeAsync("pages", Guid.NewGuid(), tabs);

        Assert.That(result.ViewName, Is.EqualTo(view));
    }
}
