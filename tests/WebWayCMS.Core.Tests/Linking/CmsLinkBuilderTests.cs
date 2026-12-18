using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Linking;

namespace WebWayCMS.Core.Tests.Linking;

[TestFixture]
public class CmsLinkBuilderTests
{
    private sealed class FixedReadContext(params ContentVariant[] entries) : IContentReadContext
    {
        private readonly ContentVariantChain _chain = new(entries);

        public ContentReadMode Mode => ContentReadMode.Published;
        public string Culture => _chain.Entries[0].Culture;
        public string Segment => _chain.Entries[0].Segment;
        public ContentVariantChain Variants => _chain;
    }

    private static ISiteContext Site(params SiteCultureInfo[] cultures)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(cultures.ToList());
        return site;
    }

    private static CmsLinkBuilder Builder(string? culture = null, params SiteCultureInfo[] cultures)
        => new(
            culture == null
                ? new FixedReadContext(ContentVariant.Default)
                : new FixedReadContext(new ContentVariant(culture, string.Empty)),
            Site(cultures));

    private static readonly SiteCultureInfo English = new("en-us", true, 0);
    private static readonly SiteCultureInfo French = new("fr", false, 1);

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new CmsLinkBuilder(null!, Site()), Throws.ArgumentNullException);
            Assert.That(() => new CmsLinkBuilder(new FixedReadContext(ContentVariant.Default), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Culture_IsTheReadChainsFirstCulture()
        => Assert.That(Builder("fr", English, French).Culture, Is.EqualTo("fr"));

    [Test]
    public void CultureOrder_IsTheChainsDistinctCultures()
    {
        var builder = new CmsLinkBuilder(
            new FixedReadContext(new ContentVariant("fr", "seg"), new ContentVariant("fr", string.Empty)),
            Site(English, French));

        Assert.That(builder.CultureOrder, Is.EqualTo(new[] { "fr", string.Empty }));
    }

    [Test]
    public void Url_DefaultCulture_IsBare()
        => Assert.That(Builder(null, English, French).Url("/about"), Is.EqualTo("/about"));

    [Test]
    public void Url_NonDefaultCulture_IsPrefixed()
        => Assert.That(Builder("fr", English, French).Url("/about"), Is.EqualTo("/fr/about"));

    [Test]
    public void Url_RootInACulture_IsThePrefix()
        => Assert.That(Builder("fr", English, French).Url("/"), Is.EqualTo("/fr"));

    [Test]
    public void Url_DefaultCultureTag_IsBare()
        => Assert.That(Builder(null, English, French).Url("/about", "en-us"), Is.EqualTo("/about"));

    [Test]
    public void Url_EmptyOrBlankCulture_IsBare()
    {
        var builder = Builder(null, English, French);

        Assert.Multiple(() =>
        {
            Assert.That(builder.Url("/about", string.Empty), Is.EqualTo("/about"));
            Assert.That(builder.Url("/about", "  "), Is.EqualTo("/about"));
        });
    }

    [Test]
    public void Url_NormalizesThePattern()
        => Assert.That(Builder("fr", English, French).Url("about/"), Is.EqualTo("/fr/about"));

    [Test]
    public void Url_NoDefaultCultureConfigured_PrefixesTheCulture()
        => Assert.That(Builder(null, French).Url("/about", "fr"), Is.EqualTo("/fr/about"));

    [TestCase("/wadmin")]
    [TestCase("/wadmin/users")]
    [TestCase("/WADMIN/Pages")]
    [TestCase("/_preview/1")]
    [TestCase("/Identity/Account/Login")]
    [TestCase("/api/contentzones/items")]
    [TestCase("/mcp")]
    public void Url_ReservedPath_IsNotPrefixed(string pattern)
    {
        var expected = RoutePatternRules.Normalize(pattern);

        Assert.Multiple(() =>
        {
            Assert.That(Builder("fr", English, French).Url(pattern), Is.EqualTo(expected));
            Assert.That(Builder(null, English, French).Url(pattern, "fr"), Is.EqualTo(expected));
        });
    }

    [Test]
    public void Url_PathOnlyStartingLikeAReservedPath_IsPrefixable()
        => Assert.That(Builder("fr", English, French).Url("/wadminx"), Is.EqualTo("/fr/wadminx"));

    [Test]
    public void Url_AdminOnlyCulture_IsBare()
    {
        var spanish = new SiteCultureInfo("es", false, 2, IsPublic: false);

        Assert.Multiple(() =>
        {
            Assert.That(Builder("es", English, French, spanish).Url("/about"), Is.EqualTo("/about"));
            Assert.That(Builder(null, English, French, spanish).Url("/about", "es"), Is.EqualTo("/about"));
        });
    }
}
