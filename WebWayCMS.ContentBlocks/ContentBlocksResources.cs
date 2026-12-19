using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.ContentBlocks.Resources.ContentBlocksResources")]

namespace WebWayCMS.ContentBlocks;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.ContentBlocks (<c>Resources/ContentBlocksResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;ContentBlocksResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class ContentBlocksResources;
