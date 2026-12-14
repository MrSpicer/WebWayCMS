using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

using WebWayCMS.Pages;

namespace WebWayCMS.TagHelpers;

/// <summary>
/// <c>&lt;cms-page-head title-suffix=" - Site" /&gt;</c>: a layout's page head. Emits the <c>&lt;title&gt;</c> and the
/// search, canonical, Open Graph and Twitter tags of the current CMS page (<see cref="IPageHeadBuilder"/>), then the
/// page's sanitized additional head tags and custom CSS. Off a CMS page it emits only the title, from
/// <c>ViewData["Title"]</c>. Tags with no value are left out. Use it in place of the layout's <c>&lt;title&gt;</c>.
/// </summary>
[HtmlTargetElement("cms-page-head", TagStructure = TagStructure.WithoutEndTag)]
public sealed class PageHeadTagHelper : TagHelper
{
    private readonly IPageHeadBuilder _builder;

    public PageHeadTagHelper(IPageHeadBuilder builder)
    {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
    }

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    /// <summary>Appended to the title, e.g. <c>" - WebWayCMS"</c>.</summary>
    [HtmlAttributeName("title-suffix")]
    public string? TitleSuffix { get; set; }

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var httpContext = ViewContext.HttpContext;
        var head = await _builder.BuildAsync(httpContext, ViewContext.ViewData["Title"]?.ToString(), httpContext.RequestAborted);

        output.TagName = null;
        output.Content.SetHtmlContent(Render(head, TitleSuffix));
    }

    /// <summary>The head markup of <paramref name="head"/>; every value but the two sanitized fields is encoded.</summary>
    public static IHtmlContent Render(PageHead head, string? titleSuffix)
    {
        ArgumentNullException.ThrowIfNull(head);
        var html = new HtmlContentBuilder();

        var title = new TagBuilder("title");
        title.InnerHtml.Append(head.Title + titleSuffix);
        html.AppendHtml(title).AppendLine();

        Meta(html, "name", "description", head.Description);
        Meta(html, "name", "keywords", head.Keywords);
        Meta(html, "name", "robots", head.Robots);

        if (head.CanonicalUrl.Length > 0)
        {
            var canonical = new TagBuilder("link") { TagRenderMode = TagRenderMode.SelfClosing };
            canonical.Attributes["rel"] = "canonical";
            canonical.Attributes["href"] = head.CanonicalUrl;
            html.AppendHtml(canonical).AppendLine();
        }

        if (head.AlternatesHtml.Length > 0)
            html.AppendHtml(head.AlternatesHtml).AppendLine();

        Meta(html, "property", "og:type", head.OgType);
        Meta(html, "property", "og:title", head.OgTitle);
        Meta(html, "property", "og:description", head.OgDescription);
        Meta(html, "property", "og:url", head.CanonicalUrl);
        Meta(html, "property", "og:image", head.OgImageUrl);
        Meta(html, "property", "og:image:alt", head.OgImageAlt);
        Meta(html, "name", "twitter:card", head.TwitterCard);

        if (head.AdditionalHeadHtml.Length > 0)
            html.AppendHtml(head.AdditionalHeadHtml).AppendLine();

        if (head.Css.Length > 0)
            html.AppendHtml("<style>").AppendHtml(head.Css).AppendHtml("</style>").AppendLine();

        return html;
    }

    private static void Meta(HtmlContentBuilder html, string keyAttribute, string key, string value)
    {
        if (value.Length == 0)
            return;

        var meta = new TagBuilder("meta") { TagRenderMode = TagRenderMode.SelfClosing };
        meta.Attributes[keyAttribute] = key;
        meta.Attributes["content"] = value;
        html.AppendHtml(meta).AppendLine();
    }
}
