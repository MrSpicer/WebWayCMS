using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Content;
using WebWayCMS.Logging;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Widgets.Tests;

/// <summary>
/// The package's embedded seed files: the default <c>logging-pages</c> seed (the Logs page) and its language
/// translations, which apply by language (see <c>docs/architecture/23-content-variants.md</c>, Seeding).
/// </summary>
[TestFixture]
public class LoggingContentSeedTests
{
    private static IReadOnlyList<ContentSeedSource> LoadSources()
    {
        var provider = new AssemblyContentSeedSourceProvider(
            [typeof(LoggingModule).Assembly],
            Options.Create(new ContentSeedOptions { Enabled = true }));
        return provider.GetSources().ToList();
    }

    [Test]
    public void PackageShipsTheDefaultAndThreeTranslatedLoggingPagesSeeds()
    {
        var names = LoadSources().Select(s => s.Name).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(names, Does.Contain("WebWayCMS.Logging.ContentSeed.logging-pages.contentseed.json"));
            foreach (var language in new[] { "fr", "es", "zh-hans" })
                Assert.That(names, Does.Contain($"WebWayCMS.Logging.ContentSeed.logging-pages.{language}.contentseed.json"));
        });
    }

    [Test]
    public void TranslatedLoggingPagesSeeds_MatchByLanguageAndTranslateTheLogsPage()
    {
        var sources = LoadSources();
        var allIds = sources
            .Select(s => JsonSerializer.Deserialize<ContentSeedDocument>(s.Json, ContentFieldMerger.JsonOptions))
            .SelectMany(d => d?.Items ?? [])
            .Select(i => i.Id)
            .ToHashSet();

        foreach (var language in new[] { "fr", "es", "zh-hans" })
        {
            var name = $"WebWayCMS.Logging.ContentSeed.logging-pages.{language}.contentseed.json";
            var document = JsonSerializer.Deserialize<ContentSeedDocument>(
                sources.Single(s => s.Name == name).Json, ContentFieldMerger.JsonOptions)!;

            Assert.That(document.CultureMatch, Is.EqualTo("language"), $"{name} matches by language");
            Assert.That(document.Items, Has.Count.EqualTo(1), $"{name} declares one item");
            var item = document.Items![0];
            Assert.Multiple(() =>
            {
                Assert.That(item.Culture, Is.EqualTo(language));
                Assert.That(item.ContentType, Is.EqualTo("pages"));
                Assert.That(SeedReferenceResolver.CollectReferences(new JsonObject { ["variantOf"] = item.VariantOf }),
                    Is.SubsetOf(allIds), $"{name} references the default file's Logs page");
                var fields = JsonNode.Parse(item.Fields.GetRawText())!.AsObject();
                Assert.That(fields.Select(p => p.Key), Is.EqualTo(new[] { "title" }));
                Assert.That(fields["title"]!.GetValue<string>(), Is.Not.Empty);
            });
        }
    }
}
