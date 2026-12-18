namespace WebWayCMS.Forms.Localization;

/// <summary>
/// Names an assembly's shared string resource: the <c>.resx</c> base name its translations live under (e.g.
/// <c>WebWayCMS.Admin.Resources.AdminResources</c>, built from <c>Resources/AdminResources.fr.resx</c>). The CMS's
/// packages carry one each; a host may add its own to translate its types', widgets' and form fields' names.
/// Keys are the English text, which is also what is shown when a translation is missing.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class CmsStringsAttribute(string baseName) : Attribute
{
    /// <summary>The resource base name, as passed to <see cref="System.Resources.ResourceManager"/>.</summary>
    public string BaseName { get; } = baseName ?? throw new ArgumentNullException(nameof(baseName));
}
