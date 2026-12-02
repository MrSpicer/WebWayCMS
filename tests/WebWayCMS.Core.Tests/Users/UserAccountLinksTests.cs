using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Hosting;
using WebWayCMS.Users;

namespace WebWayCMS.Core.Tests.Users;

[TestFixture]
public class UserAccountLinksTests
{
    [Test]
    public void Links_AreBuiltOnThePublicBaseUrlAndEscapeValues()
    {
        var urls = Substitute.For<IPublicUrlBuilder>();
        urls.Absolute(Arg.Any<string>()).Returns(call => "https://cms.example/site" + call.Arg<string>());
        var links = new UserAccountLinks(urls);

        Assert.Multiple(() =>
        {
            Assert.That(links.ConfirmEmail("u 1", "a+b="), Is.EqualTo("https://cms.example/site/Identity/Account/ConfirmEmail?userId=u%201&code=a%2Bb%3D"));
            Assert.That(links.ResetPassword("c"), Is.EqualTo("https://cms.example/site/Identity/Account/ResetPassword?code=c"));
            Assert.That(links.AcceptInvitation("u", "c"), Is.EqualTo("https://cms.example/site/Identity/Account/AcceptInvitation?userId=u&code=c"));
        });
    }

    [Test]
    public void Constructor_NullBuilder_Throws()
    {
        Assert.That(() => new UserAccountLinks(null!), Throws.ArgumentNullException);
    }
}
