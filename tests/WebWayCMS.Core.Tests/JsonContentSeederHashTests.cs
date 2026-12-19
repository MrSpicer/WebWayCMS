using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests;

/// <summary>
/// Pins the content hash of a seed item. The ledger compares it on every boot, so a change to how it is computed
/// would apply every shipped item again and overwrite admin edits. Never update these values to make a test pass.
/// </summary>
[TestFixture]
public class JsonContentSeederHashTests
{
    private const string PlainItem =
        """
        { "id": "c5ed0000-0000-4000-8000-00000000f001", "contentType": "pages", "fields": { "title": "About" } }
        """;

    private const string FullItem =
        """
        {
          "id": "c5ed0000-0000-4000-8000-00000000f002",
          "contentType": "contentzoneitems",
          "publish": false,
          "fields": { "title": "Caf\u00e9", "order": [1, 2.50, null, true] },
          "zone": { "page": "@seed:c5ed0000-0000-4000-8000-00000000f001", "slot": "Main" },
          "culture": "fr",
          "segment": "",
          "variantOf": "@seed:c5ed0000-0000-4000-8000-00000000f003",
          "related": { "RouteIds": { "navigationName": "Accueil" } }
        }
        """;

    [TestCase(PlainItem, "8ED5578203EBB356817E2743857A85F55A27263FBE5AE18BC51B347453031105")]
    [TestCase(FullItem, "033B27EE52795C9505CC85AC41221D5AD7147BA1C7809E83982FAFC25D1BEED6")]
    public async Task SeedAsync_LedgerHoldsThePinnedHash_ItemIsUnchanged(string item, string pinnedHash)
    {
        var registry = Substitute.For<IContentWriteHandlerRegistry>();

        await SeedAsync(registry, item, pinnedHash);

        registry.DidNotReceive().GetHandler(Arg.Any<string>());
    }

    [TestCase(PlainItem)]
    [TestCase(FullItem)]
    public async Task SeedAsync_LedgerHoldsAnotherHash_ItemIsApplied(string item)
    {
        var registry = Substitute.For<IContentWriteHandlerRegistry>();
        registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);

        await SeedAsync(registry, item, new string('0', 64));

        registry.Received(1).GetHandler(Arg.Any<string>());
    }

    private static Task SeedAsync(IContentWriteHandlerRegistry registry, string item, string ledgerHash)
    {
        var provider = Substitute.For<IContentSeedSourceProvider>();
        provider.GetSources().Returns([new ContentSeedSource("a.json", "{ \"items\": [" + item + "] }")]);
        var record = new ContentSeedRecordDTO { NodeId = Guid.NewGuid(), ContentHash = ledgerHash };
        var records = Substitute.For<IContentSeedRecordService>();
        records.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(record);
        records.GetAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(record);
        return new JsonContentSeeder([provider], registry, records, Options.Create(new ContentSeedOptions())).SeedAsync();
    }
}
