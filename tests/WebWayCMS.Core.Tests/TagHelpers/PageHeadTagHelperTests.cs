using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Pages;
using WebWayCMS.TagHelpers;

namespace WebWayCMS.Core.Tests.TagHelpers;

[TestFixture]
public class PageHeadTagHelperTests
{
    private static string Html(IHtmlContent content)
    {
        using var writer = new StringWriter();
        content.WriteTo(writer, HtmlEncoder.Default);
        return writer.ToString();
    }

    [Test]
    public void Constructor_NullBuilder_Throws()
    {
        Assert.That(() => new PageHeadTagHelper(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void Render_NullHead_Throws()
    {
        Assert.That(() => PageHeadTagHelper.Render(null!, null), Throws.ArgumentNullException);
    }

    [Test]
    public void Render_EmptyHead_OnlyTheTitleWithItsSuffix()
    {
        var html = Html(PageHeadTagHelper.Render(new PageHead(), " - Site"));

        Assert.That(html.Trim(), Is.EqualTo("<title> - Site</title>"));
    }

    [Test]
    public void Render_AlternatesHtml_IsAppended()
    {
        var head = new PageHead
        {
            Title = "About",
            AlternatesHtml = "<link rel=\"alternate\" hreflang=\"fr\" href=\"/fr/about\" />"
        };

        var html = Html(PageHeadTagHelper.Render(head, null));

        Assert.That(html, Does.Contain("<link rel=\"alternate\" hreflang=\"fr\" href=\"/fr/about\" />"));
    }

    [Test]
    public void Render_FullHead_EmitsEveryTagEncoded()
    {
        var head = new PageHead
        {
            Title = "Fish & <Chips>",
            Description = "Say \"hi\"",
            Keywords = "a, b",
            Robots = "noindex",
            CanonicalUrl = "https://site.test/a?x=1&y=2",
            OgType = "website",
            OgTitle = "Og",
            OgDescription = "Og desc",
            OgImageUrl = "https://site.test/media/h/i.png",
            OgImageAlt = "Alt",
            TwitterCard = "summary_large_image",
            AdditionalHeadHtml = "<meta name=\"author\" content=\"Ann\">",
            Css = "body{color:red}"
        };

        var html = Html(PageHeadTagHelper.Render(head, null));

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("<title>Fish &amp; &lt;Chips&gt;</title>"));
            Assert.That(html, Does.Contain("<meta content=\"Say &quot;hi&quot;\" name=\"description\" />"));
            Assert.That(html, Does.Contain("<meta content=\"a, b\" name=\"keywords\" />"));
            Assert.That(html, Does.Contain("<meta content=\"noindex\" name=\"robots\" />"));
            Assert.That(html, Does.Contain("<link href=\"https://site.test/a?x=1&amp;y=2\" rel=\"canonical\" />"));
            Assert.That(html, Does.Contain("<meta content=\"website\" property=\"og:type\" />"));
            Assert.That(html, Does.Contain("<meta content=\"Og\" property=\"og:title\" />"));
            Assert.That(html, Does.Contain("<meta content=\"Og desc\" property=\"og:description\" />"));
            Assert.That(html, Does.Contain("<meta content=\"https://site.test/a?x=1&amp;y=2\" property=\"og:url\" />"));
            Assert.That(html, Does.Contain("<meta content=\"https://site.test/media/h/i.png\" property=\"og:image\" />"));
            Assert.That(html, Does.Contain("<meta content=\"Alt\" property=\"og:image:alt\" />"));
            Assert.That(html, Does.Contain("<meta content=\"summary_large_image\" name=\"twitter:card\" />"));
            Assert.That(html, Does.Contain("<meta name=\"author\" content=\"Ann\">"));
            Assert.That(html, Does.Contain("<style>body{color:red}</style>"));
        });
    }

    [Test]
    public async Task ProcessAsync_RendersTheBuiltHeadInPlaceOfTheElement()
    {
        var httpContext = new DefaultHttpContext();
        var builder = Substitute.For<IPageHeadBuilder>();
        builder.BuildAsync(httpContext, "View title", Arg.Any<CancellationToken>())
            .Returns(new PageHead { Title = "Built", Description = "D" });
        var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary())
        {
            ["Title"] = "View title"
        };
        var helper = new PageHeadTagHelper(builder)
        {
            ViewContext = new ViewContext { HttpContext = httpContext, ViewData = viewData },
            TitleSuffix = " - Site"
        };
        var context = new TagHelperContext([], new Dictionary<object, object>(), "id");
        var output = new TagHelperOutput("cms-page-head", [],
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

        await helper.ProcessAsync(context, output);

        Assert.Multiple(() =>
        {
            Assert.That(output.TagName, Is.Null);
            Assert.That(output.Content.GetContent(), Does.Contain("<title>Built - Site</title>"));
            Assert.That(output.Content.GetContent(), Does.Contain("name=\"description\""));
        });
    }

    [Test]
    public async Task ProcessAsync_NoViewTitle_PassesNull()
    {
        var httpContext = new DefaultHttpContext();
        var builder = Substitute.For<IPageHeadBuilder>();
        builder.BuildAsync(httpContext, null, Arg.Any<CancellationToken>()).Returns(new PageHead { Title = "T" });
        var helper = new PageHeadTagHelper(builder)
        {
            ViewContext = new ViewContext
            {
                HttpContext = httpContext,
                ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary())
            }
        };
        var output = new TagHelperOutput("cms-page-head", [],
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

        await helper.ProcessAsync(new TagHelperContext([], new Dictionary<object, object>(), "id"), output);

        Assert.That(output.Content.GetContent(), Does.Contain("<title>T</title>"));
    }

    [Test]
    public void ProcessAsync_NullOutput_Throws()
    {
        var helper = new PageHeadTagHelper(Substitute.For<IPageHeadBuilder>());

        Assert.That(() => helper.ProcessAsync(new TagHelperContext([], new Dictionary<object, object>(), "id"), null!),
            Throws.ArgumentNullException);
    }
}
