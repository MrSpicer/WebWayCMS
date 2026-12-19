using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Mcp.Resources.McpResources")]

namespace WebWayCMS.Mcp;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Mcp (<c>Resources/McpResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;McpResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class McpResources;
