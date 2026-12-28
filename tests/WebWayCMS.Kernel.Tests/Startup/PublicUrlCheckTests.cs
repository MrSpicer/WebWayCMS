using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Hosting;
using WebWayCMS.Startup;

namespace WebWayCMS.Kernel.Tests.Startup;

/// <summary>Outside Development a host starts only when the links it sends have an address: its own or its default site's.</summary>
[TestFixture]
public class PublicUrlCheckTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private ISiteRegistry _sites = null!;
    private ISiteSettings _settings = null!;

    [SetUp]
    public void SetUp()
    {
        _sites = Substitute.For<ISiteRegistry>();
        _sites.DefaultSiteId.Returns(Site);
        _sites.PrimaryHostname(Site).Returns((string?)null);
        _settings = Substitute.For<ISiteSettings>();
        _settings.Get(Arg.Any<string>()).Returns((string?)null);
    }

    private void Run(string environmentName = "Production", string? baseUrl = null)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        using var services = new ServiceCollection()
            .AddSingleton(environment).AddSingleton(_sites).AddScoped(_ => _settings)
            .Configure<PublicUrlOptions>(o => o.BaseUrl = baseUrl)
            .BuildServiceProvider();
        PublicUrlCheck.Run(services);
    }

    [Test]
    public void NoAddress_StopsTheHost_OutsideDevelopment()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => Run(), Throws.InvalidOperationException.With.Message.EqualTo(PublicUrlOptions.ValidationMessage));
            Assert.That(() => Run("Development"), Throws.Nothing);
            Assert.That(() => Run(baseUrl: "https://www.example.com"), Throws.Nothing);
        });
    }

    [Test]
    public void TheDefaultSitesHostName_IsEnough()
    {
        _sites.PrimaryHostname(Site).Returns("www.example.com");

        Assert.That(() => Run(), Throws.Nothing);
    }

    [TestCase("https://www.example.com", true)]
    [TestCase("not a url", false)]
    public void TheDefaultSitesOwnSetting_IsEnoughWhenItIsAnAddress(string value, bool starts)
    {
        Guid? readIn = null;
        _settings.Get("PublicUrl:BaseUrl").Returns(_ =>
        {
            readIn = new SiteScope().SiteId;
            return value;
        });

        Assert.That(() => Run(), starts ? Throws.Nothing : Throws.InvalidOperationException);
        Assert.That(readIn, Is.EqualTo(Site));
    }

    [Test]
    public void ADatabaseThatIsNotReadyYet_DoesNotStopTheHost()
    {
        _sites.DefaultSiteId.Returns((Guid?)null);
        Assert.That(() => Run(), Throws.Nothing, "no site yet");

        _sites.DefaultSiteId.Returns(_ => throw new TimeoutException("down"));
        Assert.That(() => Run(), Throws.Nothing, "unreachable");
    }
}
