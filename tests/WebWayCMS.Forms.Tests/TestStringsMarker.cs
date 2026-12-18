using WebWayCMS.Forms.Localization;

// Only a French resource and no neutral one: a missing key throws MissingManifestResourceException inside the
// resource manager, which CmsTextLocalizer must swallow.
[assembly: CmsStrings("WebWayCMS.Forms.Tests.Resources.TestStrings")]

namespace WebWayCMS.Forms.Tests;

/// <summary>Marks this assembly's test string resource (<c>Resources/TestStrings.fr.resx</c>).</summary>
public sealed class TestStringsMarker;
