using WebWayCMS.Attributes;
using WebWayCMS.Data.Attributes;

namespace WebWayCMS.Controllers;

/// <summary>
/// Optional base for page configuration types: the search, social and head-markup fields every page can have. A page
/// type whose configuration derives from it gets these fields on its admin form, and the layout's
/// <c>&lt;cms-page-head&gt;</c> tag helper turns them into the page's <c>&lt;head&gt;</c> tags (see
/// <see cref="Pages.PageHeadBuilder"/>). A configuration that does not derive from it still gets the defaults (the
/// page title, its canonical URL and the Open Graph title/URL).
///
/// The fields' orders start at 999 (the page layout, then the search, social and head-markup fields at 1000+), so they
/// follow the page type's own fields on the form.
/// </summary>
public class PageConfiguration
{
    public const string SearchGroup = "Search";
    public const string SocialGroup = "Social";
    public const string AdvancedGroup = "Advanced";
    public const string LayoutGroup = "Layout";

    /// <summary>
    /// The page layout (<c>pagelayouts</c>) the page renders in: its layout file and the content of its layout zones.
    /// Empty: the site's default page layout. A reference: a layout a page uses can't be deleted.
    /// </summary>
    /// <remarks>Nullable deliberately: the editor writes null for an empty picker (as on every nullable picker field).</remarks>
    [Invariant]
    [FormProperty(Label = "Page Layout", Group = LayoutGroup, Order = 999,
        HelpText = "The layout this page renders in. Leave empty to use the site's default page layout.")]
    [ContentRelation("pagelayouts")]
    [NotDelivered]
    public Guid? PageLayoutNodeId { get; set; }

    [FormProperty("SEO Title", EditorType.Text,
        HelpText = "The browser tab and search result title. Leave empty to use the page title.",
        Group = SearchGroup, Order = 1000, MaxLength = 120, FormComponent = "Text")]
    public string? SeoTitle { get; set; }

    [FormProperty("Meta Description", EditorType.TextArea,
        HelpText = "The summary search engines show under the title (about 150–160 characters).",
        Group = SearchGroup, Order = 1001, MaxLength = 320, FormComponent = "TextArea")]
    public string? MetaDescription { get; set; }

    [FormProperty("Keywords", EditorType.Text,
        HelpText = "Comma-separated keywords. Most search engines ignore them.",
        Group = SearchGroup, Order = 1002, MaxLength = 500, FormComponent = "Text")]
    public string? Keywords { get; set; }

    [FormProperty("Canonical URL", EditorType.Url,
        HelpText = "The preferred absolute URL of this content. Leave empty to use this page's own URL.",
        Group = SearchGroup, Order = 1003, MaxLength = 2000, FormComponent = "Url",
        Pattern = @"\s*[Hh][Tt][Tt][Pp][Ss]?://.+", PatternErrorMessage = "Canonical URL must be an absolute address that starts with http:// or https://.")]
    public string? CanonicalUrl { get; set; }

    [FormProperty("Hide from search engines (noindex)", EditorType.Checkbox,
        Group = SearchGroup, Order = 1004, GroupWithNext = true, FormComponent = "Checkbox")]
    public bool NoIndex { get; set; }

    [FormProperty("Don't follow links (nofollow)", EditorType.Checkbox,
        Group = SearchGroup, Order = 1005, FormComponent = "Checkbox")]
    public bool NoFollow { get; set; }

    [FormProperty("Social Title", EditorType.Text,
        HelpText = "The title shown when the page is shared. Leave empty to use the SEO title.",
        Group = SocialGroup, Order = 1010, MaxLength = 120, FormComponent = "Text")]
    public string? SocialTitle { get; set; }

    [FormProperty("Social Description", EditorType.TextArea,
        HelpText = "The description shown when the page is shared. Leave empty to use the meta description.",
        Group = SocialGroup, Order = 1011, MaxLength = 320, FormComponent = "TextArea")]
    public string? SocialDescription { get; set; }

    /// <remarks>Nullable deliberately: the editor writes null for an empty picker (as on every nullable picker field).</remarks>
    [FormProperty(Label = "Social Image", Group = SocialGroup, Order = 1012,
        HelpText = "The image shown when the page is shared.")]
    [ContentRelation("images", TargetOptional = true)]
    public Guid? SocialImageNodeId { get; set; }

    [FormProperty("Custom CSS", EditorType.TextArea,
        HelpText = "Inline CSS styles to be injected into the page head. Do not include <style> tags.",
        Group = AdvancedGroup, Order = 1020,
        FormComponent = "TextArea")]
    [NotDelivered]
    public string Style { get; set; } = string.Empty;

    [FormProperty("Additional Head Tags", EditorType.TextArea,
        HelpText = "Extra <meta> and <link> tags for the page head, e.g. <meta name=\"author\" content=\"...\">. Other markup is removed.",
        Group = AdvancedGroup, Order = 1021,
        FormComponent = "TextArea")]
    [NotDelivered]
    public string Meta { get; set; } = string.Empty;
}
