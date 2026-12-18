using Microsoft.AspNetCore.Http;

using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class AdminCultureSelectionTests
{
    private static readonly SiteCultureInfo English = new("en-us", true, 0);
    private static readonly SiteCultureInfo French = new("fr-ca", false, 1);
    private static readonly SiteCultureInfo[] Cultures = [English, French];

    private static DefaultHttpContext Http(string? cookie = null, string? recorded = null)
    {
        var http = new DefaultHttpContext();
        if (cookie != null)
            http.Request.Headers.Cookie = $"{AdminCultureSelection.CookieName}={cookie}";
        if (recorded != null)
            http.Items[AdminCultureSelection.SelectionItemKey] = recorded;
        return http;
    }

    [Test]
    public void ResolveEnabledCulture_ValidEnabled_ReturnsTheSitesTag()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureSelection.ResolveEnabledCulture(" FR-CA ", Cultures), Is.EqualTo("fr-ca"));
            Assert.That(AdminCultureSelection.ResolveEnabledCulture("en-us", Cultures), Is.EqualTo("en-us"));
        });
    }

    [TestCase(null)]
    [TestCase("not a tag")]
    [TestCase("de")]
    public void ResolveEnabledCulture_InvalidOrDisabled_ReturnsNull(string? culture)
        => Assert.That(AdminCultureSelection.ResolveEnabledCulture(culture, Cultures), Is.Null);

    [Test]
    public void ResolveEnabledCulture_NoCultures_ReturnsNull()
        => Assert.That(AdminCultureSelection.ResolveEnabledCulture("fr-ca", []), Is.Null);

    [Test]
    public void ResolveSelection_ValidCookie_ElseDefault()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureSelection.ResolveSelection("fr-ca", Cultures), Is.EqualTo("fr-ca"));
            Assert.That(AdminCultureSelection.ResolveSelection("de", Cultures), Is.EqualTo("en-us"));
            Assert.That(AdminCultureSelection.ResolveSelection(null, Cultures), Is.EqualTo("en-us"));
            Assert.That(AdminCultureSelection.ResolveSelection(null, [French]), Is.Null);
            Assert.That(AdminCultureSelection.ResolveSelection("fr-ca", []), Is.Null);
        });
    }

    [Test]
    public void VariantFor_DefaultCultureIsTheBareDefault_OtherEnabledIsItsCulture()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureSelection.VariantFor("en-us", Cultures), Is.EqualTo(ContentVariant.Default));
            Assert.That(AdminCultureSelection.VariantFor("fr-ca", Cultures), Is.EqualTo(new ContentVariant("fr-ca", string.Empty)));
            Assert.That(AdminCultureSelection.VariantFor("de", Cultures), Is.EqualTo(ContentVariant.Default));
            Assert.That(AdminCultureSelection.VariantFor(null, Cultures), Is.EqualTo(ContentVariant.Default));
        });
    }

    [Test]
    public void CultureTagForVariant_OwnCultureElseDefaultTag()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureSelection.CultureTagForVariant(new ContentVariant("fr", string.Empty), Cultures), Is.EqualTo("fr"));
            Assert.That(AdminCultureSelection.CultureTagForVariant(ContentVariant.Default, Cultures), Is.EqualTo("en-us"));
            Assert.That(AdminCultureSelection.CultureTagForVariant(ContentVariant.Default, []), Is.Empty);
        });
    }

    [Test]
    public void SelectedCultureTag_RecordedThenCookieThenDefault()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureSelection.SelectedCultureTag(Http(recorded: "fr-ca", cookie: "en-us"), Cultures), Is.EqualTo("fr-ca"));
            Assert.That(AdminCultureSelection.SelectedCultureTag(Http(recorded: "de", cookie: "fr-ca"), Cultures), Is.EqualTo("fr-ca"));
            Assert.That(AdminCultureSelection.SelectedCultureTag(Http(), Cultures), Is.EqualTo("en-us"));
            Assert.That(AdminCultureSelection.SelectedCultureTag(null, Cultures), Is.EqualTo("en-us"));
            Assert.That(AdminCultureSelection.SelectedCultureTag(Http(), []), Is.Null);
        });
    }

    [Test]
    public void HomeUrl_DefaultOrUnknownIsRoot_OtherEnabledIsPrefixed()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureSelection.HomeUrl("en-us", Cultures), Is.EqualTo("/"));
            Assert.That(AdminCultureSelection.HomeUrl("fr-ca", Cultures), Is.EqualTo("/fr-ca"));
            Assert.That(AdminCultureSelection.HomeUrl(null, Cultures), Is.EqualTo("/"));
            Assert.That(AdminCultureSelection.HomeUrl("de", Cultures), Is.EqualTo("/"));
        });
    }

    [Test]
    public void HomeUrl_AdminOnlyCulture_IsTheBareHome()
    {
        var cultures = new[] { English, new SiteCultureInfo("es", false, 1, IsPublic: false) };

        Assert.That(AdminCultureSelection.HomeUrl("es", cultures), Is.EqualTo("/"));
    }

    [Test]
    public void RedirectCulture_PostedDifferentFromCookie_ReturnsPostedTag()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminCultureSelection.RedirectCulture("en-us", "fr-ca", Cultures), Is.EqualTo("en-us"));
            Assert.That(AdminCultureSelection.RedirectCulture("fr-ca", "fr-ca", Cultures), Is.Null);
            Assert.That(AdminCultureSelection.RedirectCulture("fr-ca", null, Cultures), Is.EqualTo("fr-ca"));
            Assert.That(AdminCultureSelection.RedirectCulture("en-us", null, Cultures), Is.Null);
            Assert.That(AdminCultureSelection.RedirectCulture("en-us", "de", Cultures), Is.Null);
            Assert.That(AdminCultureSelection.RedirectCulture("de", "fr-ca", Cultures), Is.Null);
            Assert.That(AdminCultureSelection.RedirectCulture(null, "fr-ca", Cultures), Is.Null);
        });
    }

    [TestCase("fr", "Français")]
    [TestCase("fr-ca", "Français (Canada)")]
    [TestCase("es", "Español")]
    [TestCase("es-mx", "Español (México)")]
    [TestCase("en-us", "English (United States)")]
    [TestCase("zh-hans", "简体中文")]
    [TestCase("zh-hant", "繁體中文")]
    [TestCase("not a tag", "not a tag")]
    [TestCase("zz", "Zz")]
    public void DisplayName_IsTheLanguageNameInItself(string tag, string expected)
        => Assert.That(AdminCultureSelection.DisplayName(tag), Is.EqualTo(expected));
}
