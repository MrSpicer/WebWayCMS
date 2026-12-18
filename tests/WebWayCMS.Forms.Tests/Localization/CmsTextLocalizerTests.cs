using System.Globalization;

using NUnit.Framework;

using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Forms.Tests.Localization;

[TestFixture]
public class CmsTextLocalizerTests
{
    private static readonly System.Reflection.Assembly TestAssembly = typeof(TestStringsMarker).Assembly;

    private CultureInfo _previous = null!;

    [SetUp]
    public void SetUp() => _previous = CultureInfo.CurrentUICulture;

    [TearDown]
    public void TearDown() => CultureInfo.CurrentUICulture = _previous;

    [Test]
    public void Find_KnownTextInFrench_ReturnsTranslation()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Find(TestAssembly, "Save"), Is.EqualTo("Enregistrer"));
    }

    [Test]
    public void Find_LowercaseTextOfACapitalizedKey_ReturnsTheTranslationInLowercase()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Find(TestAssembly, "save"), Is.EqualTo("enregistrer"));
    }

    [Test]
    public void Find_LowercaseKey_ReturnsItsTranslation()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Find(TestAssembly, "draft"), Is.EqualTo("brouillon"));
    }

    [Test]
    public void Find_UppercaseTextOfACapitalizedKey_KeepsTheTranslation()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Find(TestAssembly, "SAVE"), Is.EqualTo("Enregistrer"));
    }

    [Test]
    public void Find_RegionalCulture_UsesTheLanguage()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr-CA");

        Assert.That(new CmsTextLocalizer().Find(TestAssembly, "Save"), Is.EqualTo("Enregistrer"));
    }

    [Test]
    public void Find_SecondLookup_ReusesTheResourceManager()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");
        var localizer = new CmsTextLocalizer();
        localizer.Find(TestAssembly, "Save");

        Assert.That(localizer.Find(TestAssembly, "Save"), Is.EqualTo("Enregistrer"));
    }

    [Test]
    public void Find_MissingKeyWithNoNeutralResource_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Find(TestAssembly, "Missing"), Is.Null);
    }

    [Test]
    public void Find_EmptyTranslation_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Find(TestAssembly, "Blank"), Is.Null);
    }

    [Test]
    public void Find_InvariantCulture_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        Assert.That(new CmsTextLocalizer().Find(TestAssembly, "Save"), Is.Null);
    }

    [Test]
    public void Find_AssemblyWithoutAttribute_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Find(typeof(object).Assembly, "Save"), Is.Null);
    }

    [TestCase(null)]
    [TestCase("")]
    public void Find_EmptyText_ReturnsNull(string? text)
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Find(TestAssembly, text!), Is.Null);
    }

    [Test]
    public void Find_NullAssembly_Throws()
        => Assert.That(() => new CmsTextLocalizer().Find(null!, "Save"), Throws.ArgumentNullException);

    [Test]
    public void Get_Translated_ReturnsTranslation()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Get(TestAssembly, "Save"), Is.EqualTo("Enregistrer"));
    }

    [Test]
    public void Get_Untranslated_ReturnsTheEnglishText()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().Get(TestAssembly, "Missing"), Is.EqualTo("Missing"));
    }

    [Test]
    public void FindName_NameInALoadedAssembly_ReturnsTranslation()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().FindName("Save"), Is.EqualTo("Enregistrer"));
    }

    [Test]
    public void FindName_UnknownName_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer(() => [TestAssembly, typeof(object).Assembly]).FindName("My Type"), Is.Null);
    }

    [Test]
    public void FindName_SkipsDynamicAssemblies()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");
        var dynamic = System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(
            new System.Reflection.AssemblyName("Dyn"), System.Reflection.Emit.AssemblyBuilderAccess.Run);

        Assert.That(new CmsTextLocalizer(() => [dynamic, TestAssembly]).FindName("Save"), Is.EqualTo("Enregistrer"));
    }

    [TestCase(null)]
    [TestCase("")]
    public void FindName_EmptyName_ReturnsNull(string? name)
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(new CmsTextLocalizer().FindName(name), Is.Null);
    }

    [Test]
    public void FindName_InvariantCulture_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        Assert.That(new CmsTextLocalizer().FindName("Save"), Is.Null);
    }

    [Test]
    public void Ctor_NullAssemblies_Throws()
        => Assert.That(() => new CmsTextLocalizer(null!), Throws.ArgumentNullException);

    [Test]
    public void FindMessage_ExactKey_ReturnsTranslation()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(Localizer().FindMessage("Save"), Is.EqualTo("Enregistrer"));
    }

    [Test]
    public void FindMessage_PlaceholderKey_FormatsTheTranslationWithTheValues()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");
        var localizer = Localizer();

        Assert.Multiple(() =>
        {
            Assert.That(localizer.FindMessage("Component 'Faq' not found."), Is.EqualTo("Composant « Faq » introuvable."));
            Assert.That(localizer.FindMessage("Component 'Save' not found."), Is.EqualTo("Composant « Enregistrer » introuvable."));
            Assert.That(localizer.FindMessage("Moved A to B"), Is.EqualTo("B reçoit A"));
        });
    }

    [Test]
    public void FindMessage_NoMatchingKey_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");

        Assert.That(Localizer().FindMessage("Something else."), Is.Null);
    }

    [Test]
    public void FindMessage_EmptyTooLongOrInvariant_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("fr");
        var localizer = Localizer();
        var tooLong = "Component '" + new string('x', CmsTextLocalizer.MaxMessageLength) + "' not found.";

        Assert.Multiple(() =>
        {
            Assert.That(localizer.FindMessage(null), Is.Null);
            Assert.That(localizer.FindMessage(string.Empty), Is.Null);
            Assert.That(localizer.FindMessage(tooLong), Is.Null);
        });

        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        Assert.That(localizer.FindMessage("Component 'Faq' not found."), Is.Null);
    }

    [Test]
    public void FindMessage_CultureWithoutResource_ReturnsNull()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("de");

        Assert.That(Localizer().FindMessage("Component 'Faq' not found."), Is.Null);
    }

    private static CmsTextLocalizer Localizer() => new(() => [TestAssembly]);

    [Test]
    public void Shared_IsOneInstance() => Assert.That(CmsTextLocalizer.Shared, Is.SameAs(CmsTextLocalizer.Shared));
}
