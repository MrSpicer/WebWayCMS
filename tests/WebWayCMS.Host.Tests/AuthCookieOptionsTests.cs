using NUnit.Framework;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class AuthCookieOptionsTests
{
    [Test]
    public void Defaults_AreEightHoursSliding()
    {
        var options = new AuthCookieOptions();

        Assert.Multiple(() =>
        {
            Assert.That(AuthCookieOptions.SectionName, Is.EqualTo("AuthCookie"));
            Assert.That(options.LifetimeHours, Is.EqualTo(8));
            Assert.That(options.SlidingExpiration, Is.True);
            Assert.That(options.IsValid(), Is.True);
        });
    }

    [TestCase(-1, false)]
    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(720, true)]
    [TestCase(721, false)]
    public void IsValid_LifetimeHours_MustBeWithinRange(int lifetimeHours, bool expected)
    {
        var options = new AuthCookieOptions { LifetimeHours = lifetimeHours };

        Assert.That(options.IsValid(), Is.EqualTo(expected));
    }
}
