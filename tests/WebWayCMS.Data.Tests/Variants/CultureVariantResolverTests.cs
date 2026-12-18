using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class CultureVariantResolverTests
{
    private static readonly SiteCultureInfo English = new("en-us", IsDefault: true, 0);
    private static readonly SiteCultureInfo French = new("fr", IsDefault: false, 1);
    private static readonly SiteCultureInfo FrenchCanada = new("fr-ca", IsDefault: false, 2);

    private static ISiteContext Site(params SiteCultureInfo[] cultures)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(cultures.ToList());
        return site;
    }

    private static IHttpContextAccessor Accessor(string? requestCulture = null)
    {
        var context = new DefaultHttpContext();
        if (requestCulture != null)
            context.Items[CmsRequestCulture.ItemKey] = requestCulture;
        return new HttpContextAccessor { HttpContext = context };
    }

    private static CultureVariantResolver Resolver(ISiteContext site, string? requestCulture = null)
        => new(site, Accessor(requestCulture));

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var site = Site();
        var accessor = Accessor();

        Assert.Multiple(() =>
        {
            Assert.That(() => new CultureVariantResolver(null!, accessor), Throws.ArgumentNullException);
            Assert.That(() => new CultureVariantResolver(site, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void IsCacheable_IsTrue()
        => Assert.That(Resolver(Site(English, French)).IsCacheable, Is.True);

    [Test]
    public void Resolve_BareRequest_IsDefaultAndDoesNotReadCultures()
    {
        var site = Substitute.For<ISiteContext>();
        var resolver = new CultureVariantResolver(site, Accessor());

        var chain = resolver.Resolve();

        Assert.Multiple(() =>
        {
            Assert.That(chain.Entries, Is.EqualTo(new[] { ContentVariant.Default }));
            _ = site.DidNotReceive().Cultures;
        });
    }

    [Test]
    public void Resolve_NoHttpContext_IsDefault()
    {
        var resolver = new CultureVariantResolver(Site(English, French), new HttpContextAccessor());

        Assert.That(resolver.Resolve().Entries, Is.EqualTo(new[] { ContentVariant.Default }));
    }

    [Test]
    public void Resolve_NoEnabledCultures_IsDefault()
        => Assert.That(Resolver(Site(), "fr").Resolve().Entries, Is.EqualTo(new[] { ContentVariant.Default }));

    [Test]
    public void Resolve_RequestedDefaultCulture_IsDefault()
        => Assert.That(Resolver(Site(English, French), "en-us").Resolve().Entries,
            Is.EqualTo(new[] { ContentVariant.Default }));

    [Test]
    public void Resolve_RequestedCultureNotEnabled_IsDefault()
        => Assert.That(Resolver(Site(English, French), "de").Resolve().Entries,
            Is.EqualTo(new[] { ContentVariant.Default }));

    [Test]
    public void Resolve_CulturesWithoutADefault_UsesTheRequestedCulture()
        => Assert.That(Resolver(Site(French), "fr").Resolve().Entries,
            Is.EqualTo(new[] { new ContentVariant("fr", string.Empty), ContentVariant.Default }));

    [Test]
    public void Resolve_RequestedCulture_AddsTheDefaultAfterIt()
        => Assert.That(Resolver(Site(English, French), "fr").Resolve().Entries,
            Is.EqualTo(new[] { new ContentVariant("fr", string.Empty), ContentVariant.Default }));

    [Test]
    public void Resolve_ParentCulturesAreAddedWhenEnabled()
        => Assert.That(Resolver(Site(English, French, FrenchCanada), "fr-ca").Resolve().Entries,
            Is.EqualTo(new[]
            {
                new ContentVariant("fr-ca", string.Empty),
                new ContentVariant("fr", string.Empty),
                ContentVariant.Default
            }));

    [Test]
    public void Resolve_ParentNotEnabled_IsSkipped()
    {
        var site = Site(English, FrenchCanada);

        Assert.That(Resolver(site, "fr-ca").Resolve().Entries,
            Is.EqualTo(new[] { new ContentVariant("fr-ca", string.Empty), ContentVariant.Default }));
    }

    [Test]
    public void Resolve_AdminOnlyParent_IsNeverAFallback()
    {
        var adminOnlyFrench = new SiteCultureInfo("fr", IsDefault: false, 1, IsPublic: false);
        var site = Site(English, adminOnlyFrench, FrenchCanada);

        Assert.That(Resolver(site, "fr-ca").Resolve().Entries,
            Is.EqualTo(new[] { new ContentVariant("fr-ca", string.Empty), ContentVariant.Default }));
    }

    [Test]
    public void Resolve_AdminOnlyCulture_StillResolvesItsOwnChain()
    {
        // A non-public culture is previewable (/preview?culture=es) and usable in the admin.
        var adminOnlyFrench = new SiteCultureInfo("fr", IsDefault: false, 1, IsPublic: false);

        Assert.That(Resolver(Site(English, adminOnlyFrench), "fr").Resolve().Entries,
            Is.EqualTo(new[] { new ContentVariant("fr", string.Empty), ContentVariant.Default }));
    }

    [Test]
    public void Resolve_BlankItem_IsDefault()
        => Assert.That(Resolver(Site(English, French), " ").Resolve().Entries,
            Is.EqualTo(new[] { ContentVariant.Default }));
}
