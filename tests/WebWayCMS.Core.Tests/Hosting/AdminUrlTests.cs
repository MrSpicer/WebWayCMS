using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Hosting;

namespace WebWayCMS.Core.Tests.Hosting;

/// <summary>The address of the links to the admin, account and MCP paths.</summary>
[TestFixture]
public class AdminUrlTests
{
    private readonly Guid _site = Guid.NewGuid();
    private ISiteSettings _settings = null!;
    private ISiteRegistry _registry = null!;
    private PublicUrlOptions _options = null!;
    private PublicUrlBuilder _urls = null!;

    [SetUp]
    public void SetUp()
    {
        _settings = Substitute.For<ISiteSettings>();
        _settings.Get(Arg.Any<string>()).Returns((string?)null);
        _registry = Substitute.For<ISiteRegistry>();
        _registry.PrimaryHostname(_site).Returns("primary.test");
        _registry.PublicHostname(_site).Returns("www.test");
        _registry.AdminHostname(_site).Returns((string?)null);
        var site = Substitute.For<ISiteContext>();
        site.SiteId.Returns(_site);
        var http = new DefaultHttpContext();
        http.Request.PathBase = "/base";
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(http);
        _options = new PublicUrlOptions();
        _urls = new PublicUrlBuilder(Options.Create(_options), accessor, _settings, site, _registry);
    }

    [Test]
    public void TheAdminAddress_IsTheSitesSetting_ThenTheOption_ThenTheAdminName_ThenThePublicOne()
    {
        var plain = _urls.AdminAbsolute("/x");
        _registry.AdminHostname(_site).Returns("cms.test");
        _options.BaseUrl = "https://configured.test";
        var name = _urls.AdminAbsolute("x");
        _options.AdminBaseUrl = "https://option.test/";
        var option = _urls.AdminAbsolute("/x");
        _settings.Get("PublicUrl:AdminBaseUrl").Returns("https://setting.test/cms");
        var setting = _urls.AdminAbsolute("/x");

        Assert.That(new[] { plain, name, option, setting }, Is.EqualTo(new[]
        {
            "https://www.test/x", "https://cms.test/x", "https://option.test/x", "https://setting.test/cms/x"
        }));
        Assert.That(_urls.Absolute("/x"), Is.EqualTo("https://configured.test/x"), "a page link keeps the public address");
    }

    [Test]
    public void APageLink_PrefersANameThatIsNotTheAdmins()
    {
        var chosen = _urls.Absolute("/x");
        _registry.PublicHostname(_site).Returns((string?)null);

        Assert.That((chosen, _urls.Absolute("/x")), Is.EqualTo(("https://www.test/x", "https://primary.test/x")));
    }

    [Test]
    public void WithoutSites_TheAdminAddressIsTheConfiguredPublicOne()
    {
        _options.BaseUrl = "https://configured.test";
        var urls = new PublicUrlBuilder(Options.Create(_options), Substitute.For<IHttpContextAccessor>());

        Assert.That(urls.AdminAbsolute("/x"), Is.EqualTo("https://configured.test/x"));
    }

    [Test]
    public void AdminAbsoluteFromRequestPath_StripsThePathBase()
        => Assert.That(_urls.AbsoluteForAdminFromRequestPath("/base/Identity"), Is.EqualTo("https://www.test/Identity"));

    [Test]
    public void ABuilderWithoutAnAdminAddress_UsesItsPublicOne()
    {
        var own = Substitute.For<IPublicUrlBuilder>();
        own.Absolute("/x").Returns("own");
        own.AbsoluteFromRequestPath("/x").Returns("own from request");
        _registry.AdminHostname(_site).Returns("cms.test");

        Assert.Multiple(() =>
        {
            Assert.That(own.AbsoluteForAdmin("/x"), Is.EqualTo("own"));
            Assert.That(own.AbsoluteForAdminFromRequestPath("/x"), Is.EqualTo("own from request"));
            Assert.That(_urls.AbsoluteForAdmin("/x"), Is.EqualTo("https://cms.test/x"));
            Assert.That(() => ((IPublicUrlBuilder)null!).AbsoluteForAdmin("/x"), Throws.ArgumentNullException);
            Assert.That(() => ((IPublicUrlBuilder)null!).AbsoluteForAdminFromRequestPath("/x"), Throws.ArgumentNullException);
        });
    }

    [TestCase(null, true, null)]
    [TestCase(" ", true, null)]
    [TestCase("not a url", false, null)]
    [TestCase("https://cms.test/", true, "https://cms.test")]
    public void Options_AdminBaseUrl_IsOptionalButMustBeUsable(string? value, bool valid, string? normalized)
    {
        var options = new PublicUrlOptions { AdminBaseUrl = value };

        Assert.That((options.IsAdminValid(), options.NormalizedAdminBaseUrl()), Is.EqualTo((valid, normalized)));
    }
}
