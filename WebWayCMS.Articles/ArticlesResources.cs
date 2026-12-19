using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Articles.Resources.ArticlesResources")]

namespace WebWayCMS.Articles;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Articles (<c>Resources/ArticlesResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;ArticlesResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class ArticlesResources;
