using System.Globalization;

using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Localization;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Forms.Tests.Localization;

[TestFixture]
public class CmsViewLocalizerTests
{
    private static readonly System.Reflection.Assembly Package = typeof(TestStringsMarker).Assembly;

    private IViewLocalizer _view = null!;
    private ICmsTextLocalizer _text = null!;

    [SetUp]
    public void SetUp()
    {
        _view = Substitute.For<IViewLocalizer, IViewContextAware>();
        _text = Substitute.For<ICmsTextLocalizer>();
        // NSubstitute would answer "" for a string return; an untranslated text is null.
        _text.Find(default!, default!).ReturnsForAnyArgs((string?)null);
        _text.FindName(default).ReturnsForAnyArgs((string?)null);
        _text.FindMessage(default).ReturnsForAnyArgs((string?)null);
        _view[Arg.Any<string>()].Returns(c => new LocalizedHtmlString(c.Arg<string>(), c.Arg<string>(), true));
        _view[Arg.Any<string>(), Arg.Any<object[]>()]
            .Returns(c => new LocalizedHtmlString(c.Arg<string>(), c.Arg<string>(), true));
        _view.GetString(Arg.Any<string>()).Returns(c => new LocalizedString(c.Arg<string>(), c.Arg<string>(), true));
        _view.GetString(Arg.Any<string>(), Arg.Any<object[]>())
            .Returns(c => new LocalizedString(c.Arg<string>(), c.Arg<string>(), true));
    }

    private CmsViewLocalizer<TestStringsMarker> Create() => new(_view, _text);

    private static string Render(LocalizedHtmlString html)
    {
        using var writer = new StringWriter();
        html.WriteTo(writer, System.Text.Encodings.Web.HtmlEncoder.Default);
        return writer.ToString();
    }

    [Test]
    public void Ctor_NullView_Throws()
        => Assert.That(() => new CmsViewLocalizer<TestStringsMarker>(null!, _text), Throws.ArgumentNullException);

    [Test]
    public void Ctor_NullText_Throws()
        => Assert.That(() => new CmsViewLocalizer<TestStringsMarker>(_view, null!), Throws.ArgumentNullException);

    [Test]
    public void Indexer_HostResourceHasText_UsesTheHost()
    {
        _view["Save"].Returns(new LocalizedHtmlString("Save", "Sauver"));

        var result = Create()["Save"];

        Assert.That(result.Value, Is.EqualTo("Sauver"));
        _text.DidNotReceiveWithAnyArgs().Find(default!, default!);
    }

    [Test]
    public void Indexer_HostMissing_UsesThePackage()
    {
        _text.Find(Package, "Save").Returns("Enregistrer");

        var result = Create()["Save"];

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo("Enregistrer"));
            Assert.That(result.IsResourceNotFound, Is.False);
        });
    }

    [Test]
    public void Indexer_NowhereTranslated_ShowsTheEnglishText()
    {
        var result = Create()["Save"];

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo("Save"));
            Assert.That(result.IsResourceNotFound, Is.True);
        });
    }

    [Test]
    public void IndexerWithArguments_HostResourceHasText_UsesTheHost()
    {
        _view["Hi {0}", Arg.Any<object[]>()].Returns(new LocalizedHtmlString("Hi {0}", "Salut {0}", false, "x"));

        Assert.That(Render(Create()["Hi {0}", "x"]), Is.EqualTo("Salut x"));
    }

    [Test]
    public void IndexerWithArguments_HostMissing_FormatsThePackageTextAndEncodes()
    {
        _text.Find(Package, "Hi {0}").Returns("Salut {0}");

        Assert.That(Render(Create()["Hi {0}", "<b>"]), Is.EqualTo("Salut &lt;b&gt;"));
    }

    [Test]
    public void GetString_HostResourceHasText_UsesTheHost()
    {
        _view.GetString("Save").Returns(new LocalizedString("Save", "Sauver"));

        Assert.That(Create().GetString("Save").Value, Is.EqualTo("Sauver"));
    }

    [Test]
    public void GetString_HostMissing_UsesThePackage()
    {
        _text.Find(Package, "Save").Returns("Enregistrer");

        var result = Create().GetString("Save");

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo("Enregistrer"));
            Assert.That(result.ResourceNotFound, Is.False);
        });
    }

    [Test]
    public void GetString_NowhereTranslated_ReturnsTheEnglishText()
    {
        var result = Create().GetString("Save");

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo("Save"));
            Assert.That(result.ResourceNotFound, Is.True);
        });
    }

    [Test]
    public void GetStringWithArguments_HostResourceHasText_UsesTheHost()
    {
        _view.GetString("Hi {0}", Arg.Any<object[]>()).Returns(new LocalizedString("Hi {0}", "Salut x"));

        Assert.That(Create().GetString("Hi {0}", "x").Value, Is.EqualTo("Salut x"));
    }

    [Test]
    public void GetStringWithArguments_HostMissing_FormatsThePackageText()
    {
        _text.Find(Package, "Hi {0}").Returns("Salut {0}");

        Assert.That(Create().GetString("Hi {0}", 3).Value, Is.EqualTo("Salut 3"));
    }

    [Test]
    public void GetStringWithArguments_NowhereTranslated_FormatsTheEnglishText()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Assert.That(Create().GetString("Hi {0}", 1.5).Value, Is.EqualTo("Hi 1.5"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Test]
    public void GetAllStrings_ComesFromTheHost()
    {
        var all = new[] { new LocalizedString("a", "b") };
        _view.GetAllStrings(true).Returns(all);

        Assert.That(Create().GetAllStrings(true), Is.SameAs(all));
    }

    [Test]
    public void Contextualize_ViewContextAwareHost_PassesTheContext()
    {
        var context = new ViewContext();

        Create().Contextualize(context);

        ((IViewContextAware)_view).Received(1).Contextualize(context);
    }

    [Test]
    public void Contextualize_PlainHost_DoesNothing()
    {
        var plain = Substitute.For<IViewLocalizer>();

        Assert.That(() => new CmsViewLocalizer<TestStringsMarker>(plain, _text).Contextualize(new ViewContext()),
            Throws.Nothing);
    }

    [Test]
    public void Name_Translated_ReturnsTranslation()
    {
        _text.FindName("Pages").Returns("Pages FR");

        Assert.That(Create().Name("Pages"), Is.EqualTo("Pages FR"));
    }

    [Test]
    public void Name_Untranslated_ReturnsTheName()
        => Assert.That(Create().Name("My Pages"), Is.EqualTo("My Pages"));

    [Test]
    public void Name_Null_ReturnsEmpty()
        => Assert.That(Create().Name(null), Is.Empty);

    [Test]
    public void GetString_BuiltMessageOnlyAnotherPackageKnows_UsesFindMessage()
    {
        _text.FindMessage("Component 'Faq' not found.").Returns("Composant « Faq » introuvable.");

        var result = Create().GetString("Component 'Faq' not found.");

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo("Composant « Faq » introuvable."));
            Assert.That(result.ResourceNotFound, Is.False);
        });
    }
}
