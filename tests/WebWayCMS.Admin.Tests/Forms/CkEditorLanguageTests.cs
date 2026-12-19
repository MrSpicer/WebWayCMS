using NUnit.Framework;

using WebWayCMS.Accounts.Localization;
using WebWayCMS.Presentation.Localization;

namespace WebWayCMS.Presentation.Tests.Localization;

[TestFixture]
public class CkEditorLanguageTests
{
    [TestCase("fr", "fr")]
    [TestCase("fr-CA", "fr")]
    [TestCase("es-MX", "es")]
    [TestCase("zh-Hans", "zh-cn")]
    [TestCase("zh", "zh-cn")]
    [TestCase("zh-CN", "zh-cn")]
    public void For_ShippedLanguage_ReturnsItsTranslationFile(string culture, string code)
    {
        var language = CkEditorLanguage.For(culture)!;

        Assert.Multiple(() =>
        {
            Assert.That(language.Code, Is.EqualTo(code));
            Assert.That(language.Url, Is.EqualTo($"https://cdn.ckeditor.com/ckeditor5/46.1.1/translations/{code}.umd.js"));
            Assert.That(language.Integrity, Does.StartWith("sha384-"));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("en-US")]
    [TestCase("de")]
    [TestCase("zh-Hant")]
    [TestCase("zh-TW")]
    [TestCase("zh-Hant-HK")]
    public void For_EnglishOrUnshipped_ReturnsNull(string? culture) => Assert.That(CkEditorLanguage.For(culture), Is.Null);

    [Test]
    public void AccountsScriptTexts_ListsTheAccountScriptKeys() =>
        Assert.That(AccountsScriptTexts.Keys, Does.Contain("This field is required."));
}
