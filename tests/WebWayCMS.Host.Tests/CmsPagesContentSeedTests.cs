using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Content;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Host.Tests;

/// <summary>
/// The CMS ships its own pages (Home, Dashboard, Users, Roles, Logs) as embedded seed files, each in the module the
/// page belongs to, imported together by the ordinary JSON content seeder.
/// </summary>
[TestFixture]
public class CmsPagesContentSeedTests
{
    private const string IdPrefix = "c5ed0000-0000-4000-8000-000000000";
    private static readonly string[] Languages = ["fr", "es", "zh-hans"];

    private IReadOnlyList<ContentSeedSource> _sources = [];
    private Dictionary<string, HashSet<string>> _fields = [];

    [OneTimeSetUp]
    public void LoadHost()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=u;Password=p"
        });
        builder.Services.AddWebWayCmsAdmin(builder.Configuration);
        using var app = builder.Build();
        using var scope = app.Services.CreateScope();

        _sources = scope.ServiceProvider.GetServices<IContentSeedSourceProvider>()
            .SelectMany(p => p.GetSources())
            .Where(s => s.Assembly?.GetName().Name?.StartsWith("WebWayCMS.", StringComparison.Ordinal) == true)
            .ToList();
        var registry = scope.ServiceProvider.GetRequiredService<IAdminHandlerRegistry>();
        // Compared the way ContentFieldMerger does: against the serialized model, case-insensitively.
        _fields = _sources.SelectMany(Items).Select(i => i.ContentType).Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(type => type, type =>
            {
                var model = registry.GetHandler(type)!.CreateEmptyUpsertViewModel();
                return JsonSerializer.SerializeToNode(model, model.GetType(), ContentFieldMerger.JsonOptions)!.AsObject()
                    .Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            }, StringComparer.OrdinalIgnoreCase);
    }

    private static ContentSeedDocument Document(ContentSeedSource source)
        => JsonSerializer.Deserialize<ContentSeedDocument>(source.Json, ContentFieldMerger.JsonOptions)!;

    private static IReadOnlyList<ContentSeedItem> Items(ContentSeedSource source) => Document(source).Items ?? [];

    private static bool IsTranslation(ContentSeedSource source)
        => Languages.Any(l => source.Name.EndsWith($".{l}.contentseed.json", StringComparison.Ordinal));

    // The seed ledger of an existing database is keyed by these ids, so an item may move between modules, never change its id.
    [TestCase("WebWayCMS.Kernel", "101", "001", "002")]
    [TestCase("WebWayCMS.Admin", "102", "003")]
    [TestCase("WebWayCMS.Dashboard", "008", "009", "00a", "00b", "00c", "00d", "00e")]
    [TestCase("WebWayCMS.UserManagement", "004", "005", "006", "007")]
    [TestCase("WebWayCMS.Logging", "00f", "010")]
    public void AdminHost_DiscoversEachModulesOwnPages(string module, params string[] ids)
    {
        var items = _sources.Where(s => s.Assembly!.GetName().Name == module && !IsTranslation(s)).SelectMany(Items);

        Assert.That(items.Select(i => i.Id), Is.EqualTo(ids.Select(id => Guid.Parse(IdPrefix + id))));
    }

    [TestCase("WebWayCMS.Admin", 1)]
    [TestCase("WebWayCMS.Dashboard", 1)]
    [TestCase("WebWayCMS.UserManagement", 2)]
    [TestCase("WebWayCMS.Logging", 1)]
    public void AdminHost_DiscoversEachModulesTranslatedPages(string module, int count)
    {
        Assert.Multiple(() =>
        {
            foreach (var language in Languages)
            {
                var sources = _sources.Where(s => s.Assembly!.GetName().Name == module
                    && s.Name.EndsWith($".{language}.contentseed.json", StringComparison.Ordinal)).ToList();
                Assert.That(sources, Has.Count.EqualTo(1), $"{module} ships one {language} seed");
                Assert.That(sources.SelectMany(Items).Count(), Is.EqualTo(count), $"{module} {language}");
            }
        });
    }

    [Test]
    public void TranslatedSeeds_MatchByLanguageAndTranslateAnItemOfTheSameModule()
    {
        foreach (var source in _sources.Where(IsTranslation))
        {
            var document = Document(source);
            var ownIds = _sources.Where(s => s.Assembly == source.Assembly && !IsTranslation(s)).SelectMany(Items).Select(i => i.Id).ToHashSet();
            Assert.That(document.CultureMatch, Is.EqualTo("language"), $"{source.Name} matches by language");

            foreach (var item in document.Items!)
            {
                Assert.That(source.Name, Does.EndWith($".{item.Culture}.contentseed.json"), $"{source.Name} item {item.Id} names its culture");
                Assert.That(item.VariantOf, Is.Not.Null, $"{source.Name} item {item.Id} translates a known item");
                Assert.That(SeedReferenceResolver.CollectReferences(new JsonObject { ["variantOf"] = item.VariantOf }),
                    Is.SubsetOf(ownIds), $"{source.Name} item {item.Id} translates an item its own module ships");
            }
        }
    }

    [Test]
    public void Seeds_EveryFieldNamesAPropertyOfItsUpsertViewModel()
    {
        // The seeder refuses an item with an unknown field name, so a stale or misspelled key would keep a CMS page
        // from seeding.
        var unknown = _sources
            .SelectMany(source => Items(source).SelectMany(item => JsonNode.Parse(item.Fields.GetRawText())!.AsObject()
                .Select(p => p.Key)
                .Where(k => !_fields[item.ContentType].Contains(k))
                .Select(k => $"{source.Name} {item.Id}: {item.ContentType}.{k}")))
            .ToList();

        Assert.That(unknown, Is.Empty);
    }

    [Test]
    public void Seeds_IdsAreUnique_AndEveryReferenceNamesAnItemInstalledWithIt()
    {
        var ids = _sources.SelectMany(Items).Select(i => i.Id).ToList();
        var owners = _sources.SelectMany(s => Items(s).Select(i => (i.Id, s.Assembly))).ToLookup(o => o.Id, o => o.Assembly!);

        Assert.That(ids, Is.Unique);
        foreach (var source in _sources)
        {
            // A module for every kind of host may still add an admin page: its parent waits for the admin module.
            var reachable = Reachable(source.Assembly!).Append(typeof(WebWayCMS.Admin.AdminModule).Assembly).ToHashSet();
            foreach (var reference in SeedReferenceResolver.CollectReferences(JsonNode.Parse(source.Json)))
                Assert.That(owners[reference].Any(reachable.Contains), Is.True,
                    $"{source.Name} refers to {reference}, which must ship with the module, one it references, or the admin");
        }
    }

    /// <summary>The assembly and every CMS assembly it references, directly or not: installed whenever it is.</summary>
    private static HashSet<Assembly> Reachable(Assembly assembly)
    {
        var found = new HashSet<Assembly> { assembly };
        var open = new Queue<Assembly>(found);
        while (open.TryDequeue(out var next))
        {
            foreach (var name in next.GetReferencedAssemblies().Where(n => n.Name!.StartsWith("WebWayCMS.", StringComparison.Ordinal)))
            {
                var referenced = Assembly.Load(name);
                if (found.Add(referenced))
                    open.Enqueue(referenced);
            }
        }
        return found;
    }
}
