using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Forms.Tests.Localization;

[TestFixture]
public class FormPropertyLocalizerTests
{
    private static readonly System.Reflection.Assembly TestAssembly = typeof(LocalizedFieldsModel).Assembly;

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
    public void Localize_DeclaringAssemblyHasTexts_TranslatesEveryShownText()
    {
        foreach (var s in new[] { "Title", "Help", "Type", "Main", "Bad", "Mode", "Alpha" })
            _text.Find(TestAssembly, s).Returns(s + "-fr");
        var properties = FormPropertyBuilder.BuildPropertyInfos(typeof(LocalizedFieldsModel));

        FormPropertyLocalizer.Localize(properties, typeof(LocalizedFieldsModel), _text);

        var title = properties.Single(p => p.Name == "Title");
        var mode = properties.Single(p => p.Name == "Mode");
        Assert.Multiple(() =>
        {
            Assert.That(title.Label, Is.EqualTo("Title-fr"));
            Assert.That(title.HelpText, Is.EqualTo("Help-fr"));
            Assert.That(title.Placeholder, Is.EqualTo("Type-fr"));
            Assert.That(title.Group, Is.EqualTo("Main-fr"));
            Assert.That(title.PatternErrorMessage, Is.EqualTo("Bad-fr"));
            Assert.That(mode.Label, Is.EqualTo("Mode-fr"));
            Assert.That(mode.DropdownOptions["a"], Is.EqualTo("Alpha-fr"));
            Assert.That(mode.DropdownOptions["b"], Is.EqualTo("Beta"));
            Assert.That(mode.HelpText, Is.Empty);
        });
    }

    [Test]
    public void Localize_OnlyAPackageName_UsesIt()
    {
        _text.FindName("Title").Returns("Titre");
        var properties = FormPropertyBuilder.BuildPropertyInfos(typeof(DerivedLocalizedFieldsModel));

        FormPropertyLocalizer.Localize(properties, typeof(DerivedLocalizedFieldsModel), _text);

        Assert.That(properties.Single(p => p.Name == "Title").Label, Is.EqualTo("Titre"));
    }

    [Test]
    public void Localize_PropertyNotOnTheModel_UsesTheModelAssembly()
    {
        var property = new FormPropertyInfo { Name = "Missing", Label = "Gone" };
        _text.Find(TestAssembly, "Gone").Returns("Parti");

        FormPropertyLocalizer.Localize([property], typeof(LocalizedFieldsModel), _text);

        Assert.That(property.Label, Is.EqualTo("Parti"));
    }

    [Test]
    public void Localize_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => FormPropertyLocalizer.Localize(null!, typeof(object), _text), Throws.ArgumentNullException);
            Assert.That(() => FormPropertyLocalizer.Localize([], null!, _text), Throws.ArgumentNullException);
            Assert.That(() => FormPropertyLocalizer.Localize([], typeof(object), null!), Throws.ArgumentNullException);
        });
    }
}
