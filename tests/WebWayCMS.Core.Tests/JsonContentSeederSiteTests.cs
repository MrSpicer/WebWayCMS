using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests;

/// <summary>Which seed documents a run applies: one run seeds one site, the current one.</summary>
[TestFixture]
public class JsonContentSeederSiteTests
{
    private static readonly Guid Main = Guid.Parse("517e0000-0000-4000-8000-000000000001");
    private static readonly Guid Second = Guid.Parse("517e0000-0000-4000-8000-000000000002");
    private static readonly Guid Plain = Guid.NewGuid();
    private static readonly Guid Every = Guid.NewGuid();
    private static readonly Guid OfMain = Guid.NewGuid();
    private static readonly Guid OfSecond = Guid.NewGuid();

    private static string Doc(Guid item, string extra = "")
        => $$"""{ {{extra}} "items": [ { "id": "{{item}}", "contentType": "pages", "fields": { "title": "T" } } ] }""";

    private static string Site(Guid id, string more = "") => $$""" "site": { "id": "{{id}}"{{more}} }, """;

    private static readonly ContentSeedSource[] Sources =
    [
        new("a.json", Doc(OfMain, Site(Main, ", \"name\": \"Main\""))),
        new("b.json", Doc(OfSecond, Site(Second))),
        new("c.json", Doc(Plain)),
        new("d.json", Doc(Every, "\"everySite\": true,")),
        new("e.json", "{ not json"),
    ];

    /// <summary>The seed ids applied in <paramref name="current"/>, with <paramref name="existing"/> in the database, the first the default.</summary>
    private static async Task<List<Guid>> SeededAsync(Guid? current, Guid[] existing, params ContentSeedSource[] sources)
    {
        var provider = Substitute.For<IContentSeedSourceProvider>();
        provider.GetSources().Returns(sources);
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns("pages");
        handler.SupportsVersionHistory.Returns(true);
        handler.CreateEmptyUpsertViewModel().Returns(new SeedFakeUpsert());
        handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>()).Returns((object?)null);
        handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(_ => new AdminSaveResult(true, NodeId: Guid.NewGuid()));
        var registry = Substitute.For<IContentWriteHandlerRegistry>();
        registry.GetHandler("pages").Returns(handler);
        var applied = new List<Guid>();
        var records = Substitute.For<IContentSeedRecordService>();
        records.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentSeedRecordDTO?)null);
        records.When(r => r.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>()))
            .Do(c => applied.Add(c.Arg<ContentSeedRecordDTO>().SeedId));
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns(existing);
        sites.DefaultSiteId.Returns(existing[0]);
        var site = Substitute.For<ISiteContext>();
        site.SiteId.Returns(current);

        await new JsonContentSeeder([provider], registry, records, Options.Create(new ContentSeedOptions { Enabled = true }),
            siteContext: site, siteRegistry: sites).SeedAsync();
        return applied;
    }

    [Test]
    public async Task Seed_EachSite_GetsItsOwnFilesAndTheEverySiteOnes()
    {
        var main = await SeededAsync(Main, [Main, Second], Sources);
        var second = await SeededAsync(Second, [Main, Second], Sources);
        var none = await SeededAsync(null, [Main, Second], Sources);

        Assert.Multiple(() =>
        {
            Assert.That(main, Is.EquivalentTo(new[] { OfMain, Plain, Every }), "files without a site belong to the default site");
            Assert.That(second, Is.EquivalentTo(new[] { OfSecond, Every }));
            Assert.That(none, Is.EqualTo(new[] { Every }));
        });
    }

    [Test]
    public async Task Seed_DeclaredDefaultUnknownToTheDatabase_ItsFilesGoToTheExistingDefaultSite()
    {
        var existing = Guid.NewGuid();

        Assert.That(await SeededAsync(existing, [existing], new ContentSeedSource("a.json", Doc(OfMain, Site(Main)))), Is.EqualTo(new[] { OfMain }));
    }

    [Test]
    public async Task Seed_RefusedSite_ItsFilesAreSkipped()
        => Assert.That(await SeededAsync(Main, [Main], Sources), Is.EquivalentTo(new[] { OfMain, Plain, Every }));

    [Test]
    public async Task Seed_SiteBlockWithoutAnId_CountsAsNone()
        => Assert.That(
            await SeededAsync(Main, [Main, Second], new ContentSeedSource("a.json", Doc(Plain, "\"site\": { \"name\": \"x\" },"))),
            Is.EqualTo(new[] { Plain }));

    [Test]
    public async Task Seed_SitesButNoSiteContext_AppliesOnlyEverySiteFiles()
    {
        var provider = Substitute.For<IContentSeedSourceProvider>();
        provider.GetSources().Returns(Sources);
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([]);
        var registry = Substitute.For<IContentWriteHandlerRegistry>();
        registry.GetHandler("pages").Returns((IAdminCrudHandler?)null);

        await new JsonContentSeeder([provider], registry, Substitute.For<IContentSeedRecordService>(),
            Options.Create(new ContentSeedOptions { Enabled = true }), siteRegistry: sites).SeedAsync();

        registry.Received(1).GetHandler("pages");
    }
}
