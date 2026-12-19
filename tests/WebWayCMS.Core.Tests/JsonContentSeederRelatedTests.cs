using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests;

/// <summary>
/// A seed item's <c>related</c> fields: the targets of one of its relations are saved in the item's variant, before
/// the item itself (a page translation translates the routes it owns).
/// </summary>
[TestFixture]
public class JsonContentSeederRelatedTests
{
    private static readonly Guid PageNodeId = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000001");
    private static readonly Guid Route1 = Guid.NewGuid();
    private static readonly Guid Route2 = Guid.NewGuid();

    private IContentWriteHandlerRegistry _registry = null!;
    private IContentSeedRecordService _records = null!;
    private IAdminCrudHandler _pages = null!;
    private IAdminCrudHandler _routes = null!;
    private ContentVariantScope _scope = null!;
    private List<string> _saves = null!;

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<IContentWriteHandlerRegistry>();
        _records = Substitute.For<IContentSeedRecordService>();
        _pages = Substitute.For<IAdminCrudHandler>();
        _routes = Substitute.For<IAdminCrudHandler>();
        _scope = new ContentVariantScope();
        _saves = [];
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _registry.GetHandler("pages").Returns(_pages);
        _registry.GetHandler("routes").Returns(_routes);

        _pages.SupportsVersionHistory.Returns(true);
        _pages.SupportsPublishing.Returns(false);
        _pages.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(_ => _scope.Current == ContentVariant.Default
                ? new SeedFakePageUpsert { Title = "Users", RouteIds = [Route1, Route2] }
                : null);
        _pages.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true, NodeId: PageNodeId))
            .AndDoes(c => _saves.Add("page " + ((SeedFakePageUpsert)c.Arg<object>()).Title + " " + _scope.Current.Culture));

        _routes.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(_ => _scope.Current == ContentVariant.Default ? new SeedFakeRouteUpsert { NavigationName = "Users" } : null);
        _routes.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true))
            .AndDoes(c => _saves.Add("route " + ((SeedFakeRouteUpsert)c.Arg<object>()).NavigationName + " " + _scope.Current.Culture));
    }

    private Task SeedAsync(string related, string? variantOf = null)
    {
        var json = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"contentType\":\"pages\",\"culture\":\"fr\"," +
                   "\"variantOf\":\"" + (variantOf ?? PageNodeId.ToString()) + "\",\"publish\":false," +
                   "\"fields\":{\"title\":\"Utilisateurs\"},\"related\":" + related + "}]}";
        var provider = Substitute.For<IContentSeedSourceProvider>();
        provider.GetSources().Returns(new[] { new ContentSeedSource("a.json", json) });
        return new JsonContentSeeder(new[] { provider }, _registry, _records,
            Options.Create(new ContentSeedOptions { Enabled = true }), variantScope: _scope).SeedAsync();
    }

    [Test]
    public async Task Seed_RelatedObject_SavesEveryTargetInTheVariantBeforeTheItem()
    {
        await SeedAsync("{\"RouteIds\":{\"navigationName\":\"Utilisateurs\"}}");

        Assert.That(_saves, Is.EqualTo(new[] { "route Utilisateurs fr", "route Utilisateurs fr", "page Utilisateurs fr" }));
        await _records.Received(1).UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_RelatedArray_SavesTheTargetsInOrder_NullSkipsOne()
    {
        await SeedAsync("{\"RouteIds\":[null,{\"navigationName\":\"Second\"},{\"navigationName\":\"Beyond the targets\"}]}");

        Assert.That(_saves, Is.EqualTo(new[] { "route Second fr", "page Utilisateurs fr" }));
        await _routes.DidNotReceive().GetUpsertViewModelAsync(Route1, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>());
    }

    [TestCase("{\"Unknown\":{\"navigationName\":\"x\"}}", TestName = "Seed_RelatedNotARelation_SkipsTheItem")]
    [TestCase("{\"RouteIds\":\"text\"}", TestName = "Seed_RelatedNotAFieldsObject_SkipsTheItem")]
    [TestCase("{\"RouteIds\":[1]}", TestName = "Seed_RelatedArrayOfNonObjects_SkipsTheItem")]
    public async Task Seed_RelatedInvalid_SkipsTheItem(string related)
    {
        await SeedAsync(related);

        Assert.That(_saves, Is.Empty);
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_RelatedTargetSaveFails_SkipsTheItemForTheNextBoot()
    {
        _routes.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(false, "nope"));

        await SeedAsync("{\"RouteIds\":{\"navigationName\":\"Utilisateurs\"}}");

        await _pages.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_RelatedTargetGone_SkipsTheItem()
    {
        _routes.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns((object?)null);

        await SeedAsync("{\"RouteIds\":{\"navigationName\":\"Utilisateurs\"}}");

        Assert.That(_saves, Is.Empty);
    }

    [Test]
    public async Task Seed_RelatedOnANewItem_SkipsIt()
    {
        _pages.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns((object?)null);
        _pages.CreateEmptyUpsertViewModel().Returns(new SeedFakePageUpsert());

        await SeedAsync("{\"RouteIds\":{\"navigationName\":\"Utilisateurs\"}}");

        Assert.That(_saves, Is.Empty);
    }
}
