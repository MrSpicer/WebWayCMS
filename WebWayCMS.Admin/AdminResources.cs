using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Admin.Resources.AdminResources")]

namespace WebWayCMS.Admin;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Admin (<c>Resources/AdminResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;AdminResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class AdminResources;
