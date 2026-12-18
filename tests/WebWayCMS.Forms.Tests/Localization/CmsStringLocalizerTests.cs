using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Forms.Tests.Localization;

[TestFixture]
public class CmsStringLocalizerTests
{
    private static readonly System.Reflection.Assembly Model = typeof(CmsStringLocalizerTests).Assembly;

    private ICmsTextLocalizer _text = null!;

    [SetUp]
    public void SetUp()
    {
        _text = Substitute.For<ICmsTextLocalizer>();
        _text.Find(default!, default!).ReturnsForAnyArgs((string?)null);
        _text.FindName(default).ReturnsForAnyArgs((string?)null);
        _text.FindMessage(default).ReturnsForAnyArgs((string?)null);
    }

    [Test]
    public void Indexer_ModelAssemblyText_WinsOverOtherPackages()
    {
        _text.Find(Model, "Email").Returns("Courriel");
        _text.FindMessage("Email").Returns("E-mail");

        var result = new CmsStringLocalizer(Model, _text)["Email"];

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo("Courriel"));
            Assert.That(result.ResourceNotFound, Is.False);
        });
    }

    [Test]
    public void Indexer_OnlyAPackageMessage_UsesIt()
    {
        _text.FindMessage("Item not found.").Returns("Élément introuvable.");

        Assert.That(new CmsStringLocalizer(Model, _text)["Item not found."].Value, Is.EqualTo("Élément introuvable."));
    }

    [Test]
    public void Indexer_Unknown_ReturnsTheTextAsNotFound()
    {
        var result = new CmsStringLocalizer(Model, _text)["Nope"];

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo("Nope"));
            Assert.That(result.ResourceNotFound, Is.True);
        });
    }

    [Test]
    public void FormatIndexer_FormatsTheTranslationOrTheText()
    {
        _text.FindName("The {0} field is required.").Returns("Le champ {0} est obligatoire.");
        _text.Find(Model, "Min {0}").Returns("Au moins {0}");
        var localizer = new CmsStringLocalizer(Model, _text);

        Assert.Multiple(() =>
        {
            Assert.That(localizer["The {0} field is required.", "Email"].Value, Is.EqualTo("Le champ Email est obligatoire."));
            Assert.That(localizer["Min {0}", 3].Value, Is.EqualTo("Au moins 3"));
            Assert.That(localizer["Other {0}", "x"].Value, Is.EqualTo("Other x"));
            Assert.That(localizer["Other {0}", "x"].ResourceNotFound, Is.True);
        });
    }

    [Test]
    public void GetAllStrings_IsEmpty_AndNullArgumentsThrow()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new CmsStringLocalizer(Model, _text).GetAllStrings(true), Is.Empty);
            Assert.That(() => new CmsStringLocalizer(null!, _text), Throws.ArgumentNullException);
            Assert.That(() => new CmsStringLocalizer(Model, null!), Throws.ArgumentNullException);
        });
    }
}
