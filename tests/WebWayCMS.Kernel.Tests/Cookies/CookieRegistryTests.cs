using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Cookies;

namespace WebWayCMS.Kernel.Tests.Cookies;

[TestFixture]
public class CookieRegistryTests
{
    [Test]
    public void Constructor_NullDeclarations_Throws()
    {
        Assert.That(() => new CookieRegistry(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void Cookies_AreOrderedByCategoryAndName_AndLaterDuplicateWins()
    {
        var registry = new CookieRegistry([
            new CookieDeclaration("b", "p1", null, CookieCategory.Marketing),
            new CookieDeclaration("a", "p2", TimeSpan.FromDays(1), CookieCategory.Preferences),
            new CookieDeclaration("B", "p3", null, CookieCategory.Statistics),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(registry.Cookies.Select(c => c.Name), Is.EqualTo(new[] { "a", "B" }));
            Assert.That(registry.Cookies[1].Purpose, Is.EqualTo("p3"));
        });
    }

    [Test]
    public void AddCookie_RegistersTheDeclaration()
    {
        var services = new ServiceCollection();
        var builder = new WebWayCmsBuilder(services, new ConfigurationBuilder().Build());
        var cookie = new CookieDeclaration("x", "p", null, CookieCategory.Necessary);

        var result = builder.AddCookie(cookie);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.SameAs(builder));
            Assert.That(services.Single(d => d.ServiceType == typeof(CookieDeclaration)).ImplementationInstance, Is.SameAs(cookie));
            Assert.That(() => builder.AddCookie(null!), Throws.ArgumentNullException);
        });
    }
}
