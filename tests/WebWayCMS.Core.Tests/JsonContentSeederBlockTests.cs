using System.Text.Json;

using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests;

/// <summary>A seed document's other top-level blocks go to the handler of that name, after the items, per site.</summary>
[TestFixture]
public class JsonContentSeederBlockTests
{
    private static readonly Guid Main = Guid.Parse("517e0000-0000-4000-8000-000000000011");
    private static readonly Guid Second = Guid.Parse("517e0000-0000-4000-8000-000000000012");

    /// <summary>Records the blocks it is given; throws <see cref="Failure"/> when set.</summary>
    private sealed class RecordingHandler(string block, Exception? failure = null) : IContentSeedBlockHandler
    {
        public string Block { get; } = block;

        public List<ContentSeedBlock> Applied { get; } = [];

        public Task ApplyAsync(IReadOnlyList<ContentSeedBlock> blocks, CancellationToken ct = default)
        {
            Applied.AddRange(blocks);
            return failure == null ? Task.CompletedTask : Task.FromException(failure);
        }
    }

    private static async Task SeedAsync(IEnumerable<IContentSeedBlockHandler>? handlers, params ContentSeedSource[] sources)
    {
        var provider = Substitute.For<IContentSeedSourceProvider>();
        provider.GetSources().Returns(sources);
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([Main, Second]);
        sites.DefaultSiteId.Returns(Main);
        var site = Substitute.For<ISiteContext>();
        site.SiteId.Returns(Main);

        await new JsonContentSeeder([provider], Substitute.For<IContentWriteHandlerRegistry>(), Substitute.For<IContentSeedRecordService>(),
            Options.Create(new ContentSeedOptions { Enabled = true }), siteContext: site, siteRegistry: sites, blockHandlers: handlers).SeedAsync();
    }

    [Test]
    public async Task Seed_HandsEachBlockToItsHandler_InFileOrder_ForTheDocumentsOfThisSite()
    {
        var permissions = new RecordingHandler("permissions");
        var other = new RecordingHandler("other");

        await SeedAsync([permissions, other],
            new ContentSeedSource("b.json", """{ "everySite": true, "Permissions": [ 2 ] }"""),
            new ContentSeedSource("a.json", """{ "$schema": "x", "items": [], "permissions": [ 1 ] }"""),
            new ContentSeedSource("c.json", $$"""{ "site": { "id": "{{Second}}" }, "permissions": [ 3 ] }"""));

        Assert.Multiple(() =>
        {
            Assert.That(permissions.Applied.Select(b => b.Source.Name), Is.EqualTo(new[] { "a.json", "b.json" }),
                "case-insensitive, sources in name order, another site's file left out");
            Assert.That(permissions.Applied.Select(b => b.Value[0].GetInt32()), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(other.Applied, Is.Empty, "nothing names it, and $schema goes nowhere");
        });
    }

    [Test]
    public async Task Seed_ABlockNothingApplies_OrAFailingHandler_DoesNotStopTheRest()
    {
        var failing = new RecordingHandler("broken", new InvalidOperationException("boom"));
        var after = new RecordingHandler("permissions");

        await SeedAsync([failing, after],
            new ContentSeedSource("a.json", """{ "broken": {}, "unknown": true, "permissions": [] }"""));

        Assert.Multiple(() =>
        {
            Assert.That(failing.Applied, Has.Count.EqualTo(1));
            Assert.That(after.Applied, Has.Count.EqualTo(1));
            Assert.That(after.Applied[0].Value.ValueKind, Is.EqualTo(JsonValueKind.Array));
        });
    }

    [Test]
    public void Seed_ACancelledHandler_IsNotSwallowed()
    {
        var cancelled = new RecordingHandler("permissions", new OperationCanceledException());

        Assert.That(() => SeedAsync([cancelled], new ContentSeedSource("a.json", """{ "permissions": [] }""")),
            Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task Seed_WithoutHandlers_WarnsAndGoesOn()
        => await SeedAsync(null, new ContentSeedSource("a.json", """{ "permissions": [] }"""));
}
