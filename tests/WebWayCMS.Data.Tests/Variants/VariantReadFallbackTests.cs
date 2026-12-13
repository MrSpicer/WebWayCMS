using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class VariantReadFallbackTests
{
    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private async Task SeedAsync(params SeedSpec[] specs)
    {
        await using var ctx = TestContexts.Cms(_db);
        foreach (var node in specs.GroupBy(s => s.NodeId))
        {
            var identity = new ContentNode { Id = node.Key, ContentTypeKey = "contentblocks" };
            foreach (var spec in node)
                ctx.Set<ContentBlockDTO>().Add(Block(identity, spec));
        }
        await ctx.SaveChangesAsync();
    }

    private static ContentBlockDTO Block(ContentNode node, SeedSpec spec)
    {
        var id = Guid.NewGuid();
        return new ContentBlockDTO
        {
            VersionId = id,
            Content = spec.Content,
            Version = new ContentVersion
            {
                Id = id,
                NodeId = node.Id,
                Node = node,
                VersionNumber = spec.Number,
                Culture = spec.Culture,
                Segment = spec.Segment,
                State = spec.State,
                IsCurrentDraft = spec.CurrentDraft
            }
        };
    }

    private async Task<Dictionary<string, string>> ReadAsync(IContentReadContext readContext)
    {
        await using var ctx = TestContexts.Cms(_db);
        var rows = await ctx.Set<ContentBlockDTO>().AsNoTracking()
            .AtReadContext(readContext)
            .Select(b => new { b.Version.NodeId, b.Content })
            .ToListAsync();
        return rows.ToDictionary(r => r.NodeId.ToString(), r => r.Content);
    }

    private static ContentVariant Fr => new("fr", string.Empty);
    private static ContentVariant FrCa => new("fr-ca", string.Empty);
    private static ContentVariant De => new("de", string.Empty);

    [Test]
    public async Task AtReadContext_MissingTranslation_FallsBackToDefault()
    {
        var translated = Guid.NewGuid();
        var untranslated = Guid.NewGuid();
        await SeedAsync(
            new SeedSpec(translated, "fr", "", 1, ContentVersionState.Published, true, "fr"),
            new SeedSpec(translated, "", "", 1, ContentVersionState.Published, true, "en"),
            new SeedSpec(untranslated, "", "", 1, ContentVersionState.Published, true, "en-only"));

        var read = await ReadAsync(new VariantReadContext(ContentReadMode.Published, Fr, ContentVariant.Default));

        Assert.Multiple(() =>
        {
            Assert.That(read[translated.ToString()], Is.EqualTo("fr"));
            Assert.That(read[untranslated.ToString()], Is.EqualTo("en-only"));
        });
    }

    [Test]
    public async Task AtReadContext_PrefersTheBestRankedVariant()
    {
        var node = Guid.NewGuid();
        await SeedAsync(
            new SeedSpec(node, "fr-ca", "", 1, ContentVersionState.Published, true, "fr-ca"),
            new SeedSpec(node, "fr", "", 1, ContentVersionState.Published, true, "fr"),
            new SeedSpec(node, "", "", 1, ContentVersionState.Published, true, "en"));

        var read = await ReadAsync(new VariantReadContext(
            ContentReadMode.Published, FrCa, Fr, ContentVariant.Default));

        Assert.That(read[node.ToString()], Is.EqualTo("fr-ca"));
    }

    [Test]
    public async Task AtReadContext_VariantOnlyNode_IsHiddenWhenNotInTheChain()
    {
        var frOnly = Guid.NewGuid();
        await SeedAsync(new SeedSpec(frOnly, "fr", "", 1, ContentVersionState.Published, true, "fr-only"));

        var without = await ReadAsync(new VariantReadContext(ContentReadMode.Published, ContentVariant.Default));
        var with = await ReadAsync(new VariantReadContext(ContentReadMode.Published, Fr, ContentVariant.Default));

        Assert.Multiple(() =>
        {
            Assert.That(without, Does.Not.ContainKey(frOnly.ToString()));
            Assert.That(with[frOnly.ToString()], Is.EqualTo("fr-only"));
        });
    }

    [Test]
    public async Task AtReadContext_UnrelatedCulture_IsNotRead()
    {
        var frOnly = Guid.NewGuid();
        await SeedAsync(new SeedSpec(frOnly, "fr", "", 1, ContentVersionState.Published, true, "fr-only"));

        var read = await ReadAsync(new VariantReadContext(ContentReadMode.Published, De, ContentVariant.Default));

        Assert.That(read, Does.Not.ContainKey(frOnly.ToString()));
    }

    [Test]
    public async Task AtReadContext_DraftMode_SelectsTheVariantDraft()
    {
        var node = Guid.NewGuid();
        await SeedAsync(
            new SeedSpec(node, "fr", "", 1, ContentVersionState.Draft, true, "fr-draft"),
            new SeedSpec(node, "", "", 0, ContentVersionState.Published, true, "en-live"));

        var published = await ReadAsync(new VariantReadContext(
            ContentReadMode.Published, Fr, ContentVariant.Default));
        var draft = await ReadAsync(new VariantReadContext(
            ContentReadMode.Draft, Fr, ContentVariant.Default));

        Assert.Multiple(() =>
        {
            Assert.That(published[node.ToString()], Is.EqualTo("en-live"));
            Assert.That(draft[node.ToString()], Is.EqualTo("fr-draft"));
        });
    }

    [Test]
    public async Task AtReadContext_SingleEntry_ReadsOnlyThatVariant()
    {
        var node = Guid.NewGuid();
        await SeedAsync(
            new SeedSpec(node, "", "", 1, ContentVersionState.Published, true, "en"),
            new SeedSpec(node, "fr", "", 1, ContentVersionState.Published, true, "fr"));

        var read = await ReadAsync(new VariantReadContext(ContentReadMode.Published, ContentVariant.Default));

        Assert.That(read.Values, Is.EqualTo(new[] { "en" }));
    }

    private readonly record struct SeedSpec(
        Guid NodeId, string Culture, string Segment, int Number,
        ContentVersionState State, bool CurrentDraft, string Content);
}
