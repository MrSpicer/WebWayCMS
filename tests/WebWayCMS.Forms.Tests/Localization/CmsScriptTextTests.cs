using System.Globalization;

using NUnit.Framework;

using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Forms.Tests.Localization;

[TestFixture]
public class CmsScriptTextTests
{
    private CultureInfo _previous = null!;

    [SetUp]
    public void SetUp() => _previous = CultureInfo.CurrentUICulture;

    [TearDown]
    public void TearDown() => CultureInfo.CurrentUICulture = _previous;

    [Test]
    public void Build_Translation_ListsOnlyTheTranslatedKeys()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        var json = CmsScriptText.Build(["Save", "Close", "Saved \"{0}\""],
            k => k switch { "Save" => "Enregistrer", "Saved \"{0}\"" => "« {0} » enregistré", _ => k });

        Assert.That(json, Is.EqualTo("{\"Save\":\"Enregistrer\",\"Saved \\u0022{0}\\u0022\":\"« {0} » enregistré\"}"
            .Replace("\\u0022", "\\\"")));
    }

    [Test]
    public void Build_NeutralCulture_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        Assert.That(CmsScriptText.Build(["Save"], _ => "Enregistrer"), Is.Null);
    }

    [Test]
    public void Build_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => CmsScriptText.Build(null!, k => k), Throws.ArgumentNullException);
            Assert.That(() => CmsScriptText.Build([], null!), Throws.ArgumentNullException);
        });
    }
}
