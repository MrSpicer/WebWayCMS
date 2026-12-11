using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Content;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Host.Tests;

/// <summary>
/// The CMS ships its own pages (Home, Dashboard, Users, Roles) as an embedded seed file in the admin assembly,
/// imported by the ordinary JSON content seeder.
/// </summary>
[TestFixture]
public class CmsPagesContentSeedTests
{
    private const string ResourceSuffix = "cms-pages.contentseed.json";

    private static ContentSeedSource LoadCmsPagesSource() => LoadCmsPagesSeed().Source;

    private static (ContentSeedSource Source, Dictionary<string, object> EmptyModels) LoadCmsPagesSeed()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=u;Password=p"
        });
        builder.Services.AddWebWayCmsAdmin(builder.Configuration);
        using var app = builder.Build();
        using var scope = app.Services.CreateScope();

        var source = scope.ServiceProvider.GetServices<IContentSeedSourceProvider>()
            .SelectMany(p => p.GetSources())
            .Single(s => s.Name.EndsWith(ResourceSuffix, StringComparison.Ordinal));
        var registry = scope.ServiceProvider.GetRequiredService<Controllers.Admin.Handlers.IAdminHandlerRegistry>();
        var document = JsonSerializer.Deserialize<ContentSeedDocument>(source.Json, ContentFieldMerger.JsonOptions)!;
        var models = document.Items!.Select(i => i.ContentType).Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(t => t, t => registry.GetHandler(t)!.CreateEmptyUpsertViewModel(), StringComparer.OrdinalIgnoreCase);
        return (source, models);
    }

    [Test]
    public void AdminHost_DiscoversTheEmbeddedCmsPagesSeed()
    {
        var source = LoadCmsPagesSource();

        Assert.That(source.Assembly, Is.SameAs(typeof(Controllers.Admin.AdminContentController).Assembly));
    }

    [Test]
    public void CmsPagesSeed_EveryFieldNamesAPropertyOfItsUpsertViewModel()
    {
        // The seeder refuses an item with an unknown field name, so a stale or misspelled key would keep a CMS page
        // from seeding. Compared the way ContentFieldMerger does: against the serialized model, case-insensitively.
        var (source, models) = LoadCmsPagesSeed();
        var document = JsonSerializer.Deserialize<ContentSeedDocument>(source.Json, ContentFieldMerger.JsonOptions)!;

        var unknown = document.Items!
            .SelectMany(item =>
            {
                var model = models[item.ContentType];
                var known = JsonSerializer.SerializeToNode(model, model.GetType(), ContentFieldMerger.JsonOptions)!.AsObject()
                    .Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return JsonNode.Parse(item.Fields.GetRawText())!.AsObject()
                    .Select(p => p.Key)
                    .Where(k => !known.Contains(k))
                    .Select(k => $"{item.Id}: {item.ContentType}.{k}");
            })
            .ToList();

        Assert.That(unknown, Is.Empty);
    }

    [Test]
    public void CmsPagesSeed_ParsesAndEverySeedReferenceNamesAnItemInTheFile()
    {
        var json = LoadCmsPagesSource().Json;
        var document = JsonSerializer.Deserialize<ContentSeedDocument>(json, ContentFieldMerger.JsonOptions)!;
        var ids = document.Items!.Select(i => i.Id).ToHashSet();
        var referenced = SeedReferenceResolver.CollectReferences(JsonNode.Parse(json));

        Assert.Multiple(() =>
        {
            Assert.That(document.Items!.Select(i => i.ContentType), Is.SupersetOf(new[] { "routes", "pages", "contentzoneitems" }));
            Assert.That(ids, Has.Count.EqualTo(document.Items!.Count), "seed ids are unique");
            Assert.That(referenced, Is.Not.Empty);
            Assert.That(referenced, Is.SubsetOf(ids));
        });
    }
}
