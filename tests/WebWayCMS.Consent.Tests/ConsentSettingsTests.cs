using System.Text.Json;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Cookies;
using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.Consent.Tests;

[TestFixture]
public class ConsentSettingsTests
{
    [Test]
    public void PolicyVersion_ReadsTrimmedSetting_ElseDefault()
    {
        var settings = Substitute.For<ISiteSettings>();
        settings.Get(ConsentSettings.PolicyVersionKey).Returns(" 2 ");
        var blank = Substitute.For<ISiteSettings>();
        blank.Get(ConsentSettings.PolicyVersionKey).Returns(" ");

        Assert.Multiple(() =>
        {
            Assert.That(ConsentSettings.PolicyVersion(settings), Is.EqualTo("2"));
            Assert.That(ConsentSettings.PolicyVersion(blank), Is.EqualTo(ConsentSettings.DefaultPolicyVersion));
            Assert.That(ConsentSettings.PolicyVersion(null), Is.EqualTo(ConsentSettings.DefaultPolicyVersion));
            settings.Get(ConsentSettings.PolicyVersionKey).Returns((string?)null);
            Assert.That(ConsentSettings.PolicyVersion(settings), Is.EqualTo(ConsentSettings.DefaultPolicyVersion));
        });
    }

    [Test]
    public void CategoryKey_NamesEachCategory()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ConsentSettings.CategoryKey(CookieCategory.Necessary), Is.EqualTo("necessary"));
            Assert.That(ConsentSettings.CategoryKey(CookieCategory.Preferences), Is.EqualTo("preferences"));
            Assert.That(ConsentSettings.CategoryKey(CookieCategory.Statistics), Is.EqualTo("statistics"));
            Assert.That(ConsentSettings.CategoryKey(CookieCategory.Marketing), Is.EqualTo("marketing"));
        });
    }

    [Test]
    public void ConfigurationJson_IncludesVersionCookieNameAndDeclaredCookies()
    {
        var cookies = (ICookieRegistry?)null;
        var empty = JsonDocument.Parse(ConsentSettings.ConfigurationJson(cookies, "1")).RootElement;
        var registry = Substitute.For<ICookieRegistry>();
        registry.Cookies.Returns([new CookieDeclaration("c1", "p", null, CookieCategory.Marketing)]);
        var full = JsonDocument.Parse(ConsentSettings.ConfigurationJson(registry, "2")).RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(empty.GetProperty("version").GetString(), Is.EqualTo("1"));
            Assert.That(empty.GetProperty("cookieName").GetString(), Is.EqualTo(ConsentSettings.CookieName));
            Assert.That(empty.GetProperty("cookies").GetArrayLength(), Is.Zero);
            Assert.That(full.GetProperty("version").GetString(), Is.EqualTo("2"));
            Assert.That(full.GetProperty("cookies")[0].GetProperty("name").GetString(), Is.EqualTo("c1"));
            Assert.That(full.GetProperty("cookies")[0].GetProperty("category").GetString(), Is.EqualTo("marketing"));
        });
    }
}
