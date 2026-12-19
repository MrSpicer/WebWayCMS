using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentSeedTenantReaderTests
{
    private static ContentSeedSiteReader Reader(bool enabled, params ContentSeedSource[] sources)
    {
        var provider = Substitute.For<IContentSeedSourceProvider>();
        provider.GetSources().Returns(sources);
        return new ContentSeedSiteReader([provider], Options.Create(new ContentSeedOptions { Enabled = enabled }));
    }

    [Test]
    public void ReadDeclaredTenants_ParsesBlocks_AndSkipsDisabledInvalidOrEmptyIds()
    {
        var id = Guid.NewGuid();
        var json = $$"""{ "tenant": { "id": "{{id}}", "name": "Acme", "connectionString": "Tenants:Acme" }, "site": { "id": "{{Guid.NewGuid()}}", "tenant": "{{id}}", "settings": { "Smtp:Host": "mail" } } }""";
        var tenants = Reader(true,
            new ContentSeedSource("b.json", json),
            new ContentSeedSource("a.json", "{ not json"),
            new ContentSeedSource("c.json", """{ "tenant": { "name": "No id" } }"""),
            new ContentSeedSource("d.json", """{ "items": [] }"""),
            new ContentSeedSource("e.json", "null")).ReadDeclaredTenants();
        var sites = Reader(true, new ContentSeedSource("b.json", json)).ReadDeclaredSites();

        Assert.Multiple(() =>
        {
            Assert.That(tenants, Has.Count.EqualTo(1));
            Assert.That(tenants[0].Id, Is.EqualTo(id));
            Assert.That(tenants[0].Name, Is.EqualTo("Acme"));
            Assert.That(tenants[0].ConnectionStringReference, Is.EqualTo("Tenants:Acme"));
            Assert.That(tenants[0].Source, Is.EqualTo("b.json"));
            Assert.That(sites[0].TenantId, Is.EqualTo(id));
            Assert.That(sites[0].Settings["Smtp:Host"], Is.EqualTo("mail"));
            Assert.That(Reader(false, new ContentSeedSource("b.json", json)).ReadDeclaredTenants(), Is.Empty);
        });
    }
}
