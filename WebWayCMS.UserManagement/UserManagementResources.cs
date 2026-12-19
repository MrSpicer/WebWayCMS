using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.UserManagement.Resources.UserManagementResources")]

namespace WebWayCMS.UserManagement;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.UserManagement (<c>Resources/UserManagementResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;UserManagementResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class UserManagementResources;
