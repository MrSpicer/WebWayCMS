using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentSeedSiteReaderTests
{
    private static readonly Guid SiteId = Guid.Parse("517e0000-0000-4000-8000-000000000001");

    private static IContentSeedSourceProvider Provider(params ContentSeedSource[] sources)
    {
        var provider = Substitute.For<IContentSeedSourceProvider>();
        provider.GetSources().Returns(sources);
        return provider;
    }

    private static ContentSeedSiteReader Reader(bool enabled = true, params ContentSeedSource[] sources)
        => new([Provider(sources)], Options.Create(new ContentSeedOptions { Enabled = enabled }));

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentSeedSiteReader(null!, Options.Create(new ContentSeedOptions())), Throws.ArgumentNullException);
            Assert.That(() => new ContentSeedSiteReader([], null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void ReadDeclaredSites_SiteBlock_IsDeclaredWithItsSource()
    {
        var json = $$"""{ "site": { "id": "{{SiteId}}", "name": "Main", "publicTheme": "Pub", "adminTheme": "Adm", "hostnames": ["www.example.com"], "cultures": [ { "culture": "en-us", "default": true }, { "culture": "fr-ca" } ] }, "items": [] }""";

        var sites = Reader(sources: new ContentSeedSource("b.json", json)).ReadDeclaredSites();

        Assert.Multiple(() =>
        {
            Assert.That(sites, Has.Count.EqualTo(1));
            Assert.That(sites[0].Id, Is.EqualTo(SiteId));
            Assert.That(sites[0].Name, Is.EqualTo("Main"));
            Assert.That(sites[0].Hostnames, Is.EqualTo(new[] { "www.example.com" }));
            Assert.That(sites[0].Cultures.Select(c => (c.Culture, c.IsDefault)), Is.EqualTo(new[]
            {
                ("en-us", true),
                ("fr-ca", false)
            }));
            Assert.That(sites[0].Source, Is.EqualTo("b.json"));
            Assert.That((sites[0].PublicTheme, sites[0].AdminTheme), Is.EqualTo(("Pub", "Adm")));
        });
    }

    [Test]
    public void ReadDeclaredSites_InSourceNameOrder_SkippingDocumentsWithoutAValidSite()
    {
        var other = Guid.NewGuid();
        var sites = Reader(sources:
        [
            new ContentSeedSource("d.json", $$"""{ "site": { "id": "{{other}}" } }"""),
            new ContentSeedSource("a.json", """{ "items": [] }"""),
            new ContentSeedSource("b.json", "{ not json"),
            new ContentSeedSource("c.json", """{ "site": { "name": "No id" } }"""),
            new ContentSeedSource("e.json", "null"),
            new ContentSeedSource("0.json", $$"""{ "site": { "id": "{{SiteId}}" } }"""),
        ]).ReadDeclaredSites();

        Assert.Multiple(() =>
        {
            Assert.That(sites.Select(s => s.Id), Is.EqualTo(new[] { SiteId, other }));
            Assert.That(sites[0].Name, Is.Null);
            Assert.That(sites[0].Hostnames, Is.Empty);
        });
    }

    [Test]
    public void ReadDeclaredSites_CulturePublicFlag_TrueByDefaultFalseWhenDeclared()
    {
        var json = $$"""{ "site": { "id": "{{SiteId}}", "cultures": [ { "culture": "en-us", "default": true }, { "culture": "es", "public": false } ] }, "items": [] }""";

        var sites = Reader(sources: new ContentSeedSource("a.json", json)).ReadDeclaredSites();

        Assert.That(sites[0].Cultures.Select(c => (c.Culture, c.IsPublic)), Is.EqualTo(new[]
        {
            ("en-us", true),
            ("es", false)
        }));
    }

    [Test]
    public void ReadDeclaredSites_SeedingDisabled_DeclaresNothing()
    {
        var sites = Reader(enabled: false, new ContentSeedSource("a.json", $$"""{ "site": { "id": "{{SiteId}}" } }""")).ReadDeclaredSites();

        Assert.That(sites, Is.Empty);
    }

    [Test]
    public void ReadDeclaredSites_DefaultFlagAndHostnameKinds_AreRead()
    {
        var json = $$"""{ "site": { "id": "{{SiteId}}", "default": true, "hostnames": ["www.example.com", { "name": "admin.example.com", "kind": "Admin" }, "www.example.com"] } }""";

        var site = Reader(sources: new ContentSeedSource("a.json", json)).ReadDeclaredSites().Single();

        Assert.Multiple(() =>
        {
            Assert.That(site.IsDefault, Is.True);
            Assert.That(site.HostnameKinds["www.example.com"], Is.EqualTo(WebWayCMS.Data.Models.SiteHostnameKind.Both));
            Assert.That(site.HostnameKinds["admin.example.com"], Is.EqualTo(WebWayCMS.Data.Models.SiteHostnameKind.Admin));
        });
    }
}
