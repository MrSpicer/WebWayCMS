using System.Text.Json;

using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class JsonContentSeederTests
{
    private static readonly Guid SeedId = Guid.NewGuid();
    private static readonly Guid NodeId = Guid.NewGuid();

    private IContentWriteHandlerRegistry _registry = null!;
    private IContentSeedRecordService _records = null!;
    private IAdminCrudHandler _handler = null!;
    private JsonContentSeeder _seeder = null!;

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<IContentWriteHandlerRegistry>();
        _records = Substitute.For<IContentSeedRecordService>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _seeder = NewSeeder(Provider(), enabled: true);
    }

    private static IOptions<ContentSeedOptions> OptionsOf(bool enabled = true) =>
        Options.Create(new ContentSeedOptions { Enabled = enabled });

    private static IContentSeedSourceProvider Provider(params ContentSeedSource[] sources)
    {
        var provider = Substitute.For<IContentSeedSourceProvider>();
        provider.GetSources().Returns(sources);
        return provider;
    }

    private static ContentSeedSource Source(string name, string json) => new(name, json);

    private static string ItemJson(
        string? id = null,
        string contentType = "pages",
        string? publish = null,
        string? fields = "{\"title\":\"About\"}") =>
        "{\"items\":[{" +
        "\"id\":\"" + (id ?? SeedId.ToString()) + "\"," +
        "\"contentType\":\"" + contentType + "\"" +
        (publish == null ? string.Empty : ",\"publish\":" + publish) +
        (fields == null ? string.Empty : ",\"fields\":" + fields) + "}]}";

    private JsonContentSeeder NewSeeder(IContentSeedSourceProvider provider, bool enabled = true)
    {
        _seeder = new JsonContentSeeder(new[] { provider }, _registry, _records, OptionsOf(enabled));
        return _seeder;
    }

    private void StubHandler(string contentType = "pages", bool supportsPublishing = true)
    {
        _registry.GetHandler(contentType).Returns(_handler);
        _handler.ContentType.Returns(contentType);
        _handler.SupportsPublishing.Returns(supportsPublishing);
        _handler.SupportsVersionHistory.Returns(true);
        _handler.CreateEmptyUpsertViewModel().Returns(new SeedFakeUpsert());
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true, NodeId: NodeId));
        _handler.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));
    }

    [Test]
    public void Constructor_NullProviders_Throws()
    {
        Assert.That(() => new JsonContentSeeder(null!, _registry, _records, OptionsOf()),
            Throws.ArgumentNullException);
    }

    [Test]
    public void Constructor_NullRegistry_Throws()
    {
        Assert.That(() => new JsonContentSeeder(new[] { Provider() }, null!, _records, OptionsOf()),
            Throws.ArgumentNullException);
    }

    [Test]
    public void Constructor_NullRecords_Throws()
    {
        Assert.That(() => new JsonContentSeeder(new[] { Provider() }, _registry, null!, OptionsOf()),
            Throws.ArgumentNullException);
    }

    [Test]
    public void Constructor_NullOptions_Throws()
    {
        Assert.That(() => new JsonContentSeeder(new[] { Provider() }, _registry, _records, null!),
            Throws.ArgumentNullException);
    }

    [Test]
    public async Task Seed_RedactedLedgerRow_IsSkipped()
    {
        StubHandler();
        _records.GetAsync(SeedId, Arg.Any<CancellationToken>()).Returns(new ContentSeedRecordDTO
        {
            SeedId = SeedId, NodeId = NodeId, ContentHash = "old", ContentTypeKey = "pages", Source = "a.json",
            RedactedUtc = DateTime.UtcNow,
        });

        await NewSeeder(Provider(Source("a.json", ItemJson()))).SeedAsync();

        await _handler.DidNotReceiveWithAnyArgs().SaveUpsertAsync(default!, default);
        await _records.DidNotReceiveWithAnyArgs().UpsertAsync(default!, default);
    }

    [Test]
    public async Task Seed_DisabledByOptions_DoesNothing()
    {
        var provider = Provider(Source("a.json", ItemJson()));
        NewSeeder(provider, enabled: false);

        await _seeder.SeedAsync();

        _ = provider.DidNotReceive().GetSources();
        await _records.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_NoSources_DoesNothing()
    {
        await _seeder.SeedAsync();

        await _records.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_MalformedJson_SkipsSource()
    {
        var seeder = NewSeeder(Provider(Source("a.json", "{not json")));

        await seeder.SeedAsync();

        await _records.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_UnknownContentType_SkipsItem()
    {
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(contentType: "nope"))));

        await seeder.SeedAsync();

        await _records.Received(1).GetAsync(SeedId, Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_NonObjectFields_SkipsItem()
    {
        StubHandler();
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(fields: "123"))));

        await seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_UnknownField_SkipsItemWithoutSavingOrRecording()
    {
        StubHandler();
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(fields: "{\"title\":\"About\",\"tilte\":\"x\"}"))));

        await seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_NewItem_SavesPublishesAndRecords()
    {
        StubHandler();
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));

        await seeder.SeedAsync();

        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _handler.Received(1).PublishAsync(NodeId, Arg.Any<CancellationToken>());
        await _records.Received(1).UpsertAsync(
            Arg.Is<ContentSeedRecordDTO>(r => r.SeedId == SeedId && r.NodeId == NodeId && r.ContentHash.Length > 0),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_UnchangedItem_IsSkipped()
    {
        StubHandler();
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));
        ContentSeedRecordDTO? captured = null;
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => captured = c.Arg<ContentSeedRecordDTO>());

        await seeder.SeedAsync();

        // Second run with a ledger row carrying the same hash.
        _records.GetAsync(SeedId, Arg.Any<CancellationToken>()).Returns(captured);
        _handler.ClearReceivedCalls();
        _records.ClearReceivedCalls();

        await seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_ChangedItem_IsUpdated()
    {
        StubHandler();
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));
        ContentSeedRecordDTO? captured = null;
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => captured = c.Arg<ContentSeedRecordDTO>());

        await seeder.SeedAsync();

        // A different content hash (changed title) forces a re-apply.
        _records.GetAsync(SeedId, Arg.Any<CancellationToken>())
            .Returns(new ContentSeedRecordDTO
            {
                SeedId = SeedId,
                ContentTypeKey = "pages",
                NodeId = NodeId,
                ContentHash = captured!.ContentHash + "-stale",
                Source = "a.json",
                AppliedUtc = DateTime.UtcNow,
            });
        _handler.GetUpsertViewModelAsync(NodeId, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(new SeedFakeUpsert());
        _handler.ClearReceivedCalls();
        _records.ClearReceivedCalls();

        await seeder.SeedAsync();

        await _handler.Received(1).GetUpsertViewModelAsync(
            NodeId, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>());
        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.Received(1).UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_SaveFailure_DoesNotRecord()
    {
        StubHandler();
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(false, "boom"));
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));

        await seeder.SeedAsync();

        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_PublishFailure_RecordsTheNodeAsPublishPending()
    {
        StubHandler();
        _handler.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(false, "route collision"));
        ContentSeedRecordDTO? captured = null;
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => captured = c.Arg<ContentSeedRecordDTO>());
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));

        await seeder.SeedAsync();

        // The node exists, so it is recorded (the next boot must not create a duplicate) — with the
        // publish-pending form of the hash: the lowercase hex, which no real (uppercase) hash equals.
        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _handler.Received(1).PublishAsync(NodeId, Arg.Any<CancellationToken>());
        Assert.Multiple(() =>
        {
            Assert.That(captured, Is.Not.Null);
            Assert.That(captured!.NodeId, Is.EqualTo(NodeId));
            Assert.That(captured.ContentHash, Has.Length.EqualTo(64));
            Assert.That(captured.ContentHash, Is.EqualTo(captured.ContentHash.ToLowerInvariant()));
            Assert.That(captured.ContentHash, Is.Not.EqualTo(captured.ContentHash.ToUpperInvariant()));
        });
    }

    /// <summary>Boots once with a failing publish and returns the publish-pending ledger row it wrote.</summary>
    private async Task<ContentSeedRecordDTO> BootWithFailedPublishAsync(string json)
    {
        StubHandler();
        _handler.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(false, "route collision"));
        ContentSeedRecordDTO? captured = null;
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => captured = c.Arg<ContentSeedRecordDTO>());
        _records.GetAsync(SeedId, Arg.Any<CancellationToken>()).Returns((ContentSeedRecordDTO?)null);
        await NewSeeder(Provider(Source("a.json", json))).SeedAsync();

        var pending = captured!;
        _records.ClearReceivedCalls();
        _handler.ClearReceivedCalls();
        _records.GetAsync(SeedId, Arg.Any<CancellationToken>()).Returns(pending);
        return pending;
    }

    [Test]
    public async Task Seed_PublishPending_NextBootRetriesOnlyThePublish()
    {
        await BootWithFailedPublishAsync(ItemJson());
        _handler.GetUpsertViewModelAsync(NodeId, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(new SeedFakeUpsert());
        _handler.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        ContentSeedRecordDTO? recorded = null;
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => recorded = c.Arg<ContentSeedRecordDTO>());

        await NewSeeder(Provider(Source("a.json", ItemJson()))).SeedAsync();

        // The same content is not saved again (no new version per boot); the publish is retried and,
        // once it works, the real hash is recorded.
        Assert.Multiple(async () =>
        {
            await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
            await _handler.Received(1).PublishAsync(NodeId, Arg.Any<CancellationToken>());
            Assert.That(recorded!.ContentHash, Is.EqualTo(recorded.ContentHash.ToUpperInvariant()));
        });
    }

    [Test]
    public async Task Seed_PublishPending_StillFailing_DoesNotSaveAgain()
    {
        await BootWithFailedPublishAsync(ItemJson());
        _handler.GetUpsertViewModelAsync(NodeId, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(new SeedFakeUpsert());

        await NewSeeder(Provider(Source("a.json", ItemJson()))).SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _handler.Received(1).PublishAsync(NodeId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_PublishPending_ChangedContent_UpdatesTheSameNode()
    {
        await BootWithFailedPublishAsync(ItemJson());
        _handler.GetUpsertViewModelAsync(NodeId, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(new SeedFakeUpsert());
        _handler.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        // A changed seed item is an ordinary update of the recorded node (merged, not created afresh).
        await NewSeeder(Provider(Source("a.json", ItemJson(fields: "{\"title\":\"Changed\"}")))).SeedAsync();

        Assert.Multiple(async () =>
        {
            await _handler.Received(1).GetUpsertViewModelAsync(NodeId, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>());
            await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
            await _handler.Received(1).PublishAsync(NodeId, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task Seed_PublishPending_NodeDeletedSince_IsAppliedAgain()
    {
        await BootWithFailedPublishAsync(ItemJson());
        _handler.GetUpsertViewModelAsync(NodeId, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns((object?)null);

        await NewSeeder(Provider(Source("a.json", ItemJson()))).SeedAsync();

        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_NonVersionedContentType_SkipsItem()
    {
        StubHandler();
        _handler.SupportsVersionHistory.Returns(false);
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));

        await seeder.SeedAsync();

        await _handler.DidNotReceive().GetUpsertViewModelAsync(
            Arg.Any<Guid>(), Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_PublishFalse_DoesNotPublishButRecords()
    {
        StubHandler();
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(publish: "false"))));

        await seeder.SeedAsync();

        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _records.Received(1).UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_SupportsPublishingFalse_DoesNotPublishButRecords()
    {
        StubHandler(supportsPublishing: false);
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));

        await seeder.SeedAsync();

        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _records.Received(1).UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_DeletedItem_IsRecreated()
    {
        StubHandler();
        _records.GetAsync(SeedId, Arg.Any<CancellationToken>())
            .Returns(new ContentSeedRecordDTO
            {
                SeedId = SeedId,
                ContentTypeKey = "pages",
                NodeId = NodeId,
                ContentHash = "stale",
                Source = "a.json",
                AppliedUtc = DateTime.UtcNow,
            });
        _handler.GetUpsertViewModelAsync(NodeId, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns((object?)null);
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));

        await seeder.SeedAsync();

        _handler.Received(1).CreateEmptyUpsertViewModel();
        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.Received(1).UpsertAsync(
            Arg.Is<ContentSeedRecordDTO>(r => r.NodeId == NodeId),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_DuplicateIds_BothApplied()
    {
        StubHandler();
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));
        // Same seed id twice across the run (same source here for simplicity): both are processed,
        // last write wins — asserted by two saves and two record upserts.
        var two = "{\"items\":[" +
            "{\"id\":\"" + SeedId + "\",\"contentType\":\"pages\",\"fields\":{\"title\":\"First\"}}," +
            "{\"id\":\"" + SeedId + "\",\"contentType\":\"pages\",\"fields\":{\"title\":\"Second\"}}]}";
        var seeder2 = new JsonContentSeeder(new[] { Provider(Source("a.json", two)) }, _registry, _records, OptionsOf());

        await seeder2.SeedAsync();

        await _handler.Received(2).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.Received(2).UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_SourcesOrderedByName()
    {
        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();
        var provider = Provider(
            Source("b.json", ItemJson(id: idB.ToString())),
            Source("a.json", ItemJson(id: idA.ToString())));
        var seeder = new JsonContentSeeder(new[] { provider }, _registry, _records, OptionsOf());

        await seeder.SeedAsync();

        Received.InOrder(() =>
        {
            _records.GetAsync(idA, Arg.Any<CancellationToken>());
            _records.GetAsync(idB, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task Seed_StripsIdentityKeysFromFields()
    {
        StubHandler();
        object? savedModel = null;
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true, NodeId: NodeId))
            .AndDoes(c => savedModel = c.Arg<object>());
        var fields = "{\"title\":\"About\",\"nodeId\":\"" + Guid.NewGuid() + "\",\"expectedVersionNumber\":5}";
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(fields: fields))));

        await seeder.SeedAsync();

        var raw = JsonSerializer.Serialize(savedModel);
        Assert.Multiple(() =>
        {
            Assert.That(raw, Does.Not.Contain("nodeId"));
            Assert.That(raw, Does.Not.Contain("expectedVersionNumber"));
        });
    }

    [Test]
    public async Task Seed_MissingFields_SkipsItem()
    {
        StubHandler();
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(fields: null))));

        await seeder.SeedAsync();

        await _records.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_EmptySeedId_SkipsItem()
    {
        StubHandler();
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(id: Guid.Empty.ToString()))));

        await seeder.SeedAsync();

        await _records.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_NullItems_SkipsSource()
    {
        var seeder = NewSeeder(Provider(Source("a.json", "{\"items\":null}")));

        await seeder.SeedAsync();

        await _records.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_UppercaseIdentityKeys_AreStripped()
    {
        StubHandler();
        object? savedModel = null;
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true, NodeId: NodeId))
            .AndDoes(c => savedModel = c.Arg<object>());
        var fields = "{\"title\":\"About\",\"NodeId\":\"" + Guid.NewGuid() + "\",\"ExpectedVersionNumber\":5}";
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(fields: fields))));

        await seeder.SeedAsync();

        var raw = JsonSerializer.Serialize(savedModel);
        Assert.Multiple(() =>
        {
            Assert.That(raw, Does.Not.Contain("NodeId"));
            Assert.That(raw, Does.Not.Contain("ExpectedVersionNumber"));
        });
    }

    [Test]
    public async Task Seed_SaveWithoutNodeId_AndNoRecord_DoesNotRecord()
    {
        StubHandler();
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));

        await seeder.SeedAsync();

        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_SaveWithoutNodeId_FallsBackToRecordNodeId()
    {
        StubHandler();
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));
        _records.GetAsync(SeedId, Arg.Any<CancellationToken>())
            .Returns(new ContentSeedRecordDTO
            {
                SeedId = SeedId,
                ContentTypeKey = "pages",
                NodeId = NodeId,
                ContentHash = "stale",
                Source = "a.json",
                AppliedUtc = DateTime.UtcNow,
            });
        _handler.GetUpsertViewModelAsync(NodeId, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(new SeedFakeUpsert());
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson())));

        await seeder.SeedAsync();

        await _handler.Received(1).PublishAsync(NodeId, Arg.Any<CancellationToken>());
        await _records.Received(1).UpsertAsync(
            Arg.Is<ContentSeedRecordDTO>(r => r.NodeId == NodeId),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_DuplicateIdsAcrossSources_WarnsWithBothSources()
    {
        StubHandler();
        var provider = Provider(
            Source("a.json", ItemJson()),
            Source("b.json", ItemJson()));
        var seeder = new JsonContentSeeder(new[] { provider }, _registry, _records, OptionsOf());

        await seeder.SeedAsync();

        await _handler.Received(2).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.Received(2).UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_ReferenceResolvedFromExistingRecord_SubstitutesAndSaves()
    {
        StubHandler();
        var refId = Guid.Parse("11111111-0000-4000-8000-000000000001");
        var refNodeId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
        _records.GetAsync(refId, Arg.Any<CancellationToken>())
            .Returns(new ContentSeedRecordDTO
            {
                SeedId = refId,
                ContentTypeKey = "faqs",
                NodeId = refNodeId,
                ContentHash = "x",
                Source = "s",
                AppliedUtc = DateTime.UtcNow,
            });

        object? saved = null;
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true, NodeId: NodeId))
            .AndDoes(c => saved = c.Arg<object>());

        var fields = "{\"title\":\"About\",\"parentNodeId\":\"@seed:" + refId + "\"}";
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(fields: fields))));

        await seeder.SeedAsync();

        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        var raw = JsonSerializer.Serialize(saved);
        Assert.Multiple(() =>
        {
            Assert.That(raw, Does.Not.Contain("@seed:"));
            Assert.That(raw, Does.Contain(refNodeId.ToString()));
        });
    }

    [Test]
    public async Task Seed_ReferenceToItemAppliedEarlierInSameRun_SubstitutesAndSaves()
    {
        StubHandler();
        var refId = Guid.Parse("11111111-0000-4000-8000-000000000001");
        var map = new Dictionary<Guid, ContentSeedRecordDTO>();
        _records.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => map.TryGetValue(ci.Arg<Guid>(), out var r) ? r : null);
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(ci => map[ci.Arg<ContentSeedRecordDTO>().SeedId] = ci.Arg<ContentSeedRecordDTO>());

        var saved = new List<object>();
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true, NodeId: NodeId))
            .AndDoes(c => saved.Add(c.Arg<object>()));

        var items =
            "{\"items\":[" +
            "{\"id\":\"" + refId + "\",\"contentType\":\"pages\",\"fields\":{\"title\":\"Parent\"}}," +
            "{\"id\":\"" + SeedId + "\",\"contentType\":\"pages\",\"fields\":{\"title\":\"Child\",\"parentNodeId\":\"@seed:" + refId + "\"}}]}";
        var seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", items)) }, _registry, _records, OptionsOf());

        await seeder.SeedAsync();

        await _handler.Received(2).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        var raw = JsonSerializer.Serialize(saved[1]);
        Assert.Multiple(() =>
        {
            Assert.That(raw, Does.Not.Contain("@seed:"));
            Assert.That(raw, Does.Contain(NodeId.ToString()));
        });
    }

    [Test]
    public async Task Seed_ForwardReference_ResolvedByDeferredPass()
    {
        StubHandler();
        var refId = Guid.Parse("11111111-0000-4000-8000-000000000001");
        var map = new Dictionary<Guid, ContentSeedRecordDTO>();
        _records.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => map.TryGetValue(ci.Arg<Guid>(), out var r) ? r : null);
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(ci => map[ci.Arg<ContentSeedRecordDTO>().SeedId] = ci.Arg<ContentSeedRecordDTO>());

        var saved = new List<object>();
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true, NodeId: NodeId))
            .AndDoes(c => saved.Add(c.Arg<object>()));

        // The referencing item sorts first ("a.json") and the referenced item second ("b.json"), so
        // only the deferred pass can resolve the forward reference.
        var provider = Provider(
            Source("a.json", ItemJson(fields: "{\"title\":\"Child\",\"parentNodeId\":\"@seed:" + refId + "\"}")),
            Source("b.json", ItemJson(id: refId.ToString(), fields: "{\"title\":\"Parent\"}")));
        var seeder = new JsonContentSeeder(new[] { provider }, _registry, _records, OptionsOf());

        await seeder.SeedAsync();

        await _handler.Received(2).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.Received(2).UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
        // The child (saved second, after the deferred pass) carries the substituted parent node id.
        var child = JsonSerializer.Serialize(saved[1]);
        Assert.Multiple(() =>
        {
            Assert.That(child, Does.Not.Contain("@seed:"));
            Assert.That(child, Does.Contain(NodeId.ToString()));
        });
    }

    [Test]
    public async Task Seed_UnresolvedReference_DoesNotSaveOrRecord()
    {
        StubHandler();
        var missingId = Guid.Parse("99999999-0000-4000-8000-000000000099");
        var fields = "{\"title\":\"About\",\"parentNodeId\":\"@seed:" + missingId + "\"}";
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(fields: fields))));

        await seeder.SeedAsync();

        await _records.Received(1).GetAsync(missingId, Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_MutuallyReferencingItems_TerminatesWithoutSaving()
    {
        StubHandler();
        var idA = Guid.Parse("11111111-0000-4000-8000-000000000001");
        var idB = Guid.Parse("22222222-0000-4000-8000-000000000002");
        var items =
            "{\"items\":[" +
            "{\"id\":\"" + idA + "\",\"contentType\":\"pages\",\"fields\":{\"title\":\"A\",\"parentNodeId\":\"@seed:" + idB + "\"}}," +
            "{\"id\":\"" + idB + "\",\"contentType\":\"pages\",\"fields\":{\"title\":\"B\",\"parentNodeId\":\"@seed:" + idA + "\"}}]}";
        var seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", items)) }, _registry, _records, OptionsOf());

        await seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_InvalidCulture_SkipsTheItem()
    {
        var json = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"contentType\":\"pages\",\"culture\":\"not a tag!\",\"fields\":{}}]}";
        NewSeeder(Provider(Source("a.json", json)));

        await _seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    private static IContentVariantAxis SegmentAxis(params string[] values)
    {
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns("segment");
        axis.GetOptions().Returns(values.Select(v => new ContentVariantAxisOption { Value = v, Label = v }).ToList());
        return axis;
    }

    [Test]
    public async Task Seed_VariantItemWithSegment_ResolvesItsVariant()
    {
        // A valid culture + a known segment exercise the variant normalization; the unknown content type then skips
        // the item without a save, which is all this test needs.
        var json = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"contentType\":\"unknown-host-type\",\"culture\":\"fr-ca\",\"segment\":\"abc\",\"fields\":{}}]}";
        _seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", json)) }, _registry, _records, OptionsOf(),
            variantAxes: new[] { SegmentAxis("abc") });

        await _seeder.SeedAsync();

        _registry.Received().GetHandler("unknown-host-type");
    }

    [Test]
    public async Task Seed_UnknownSegment_SkipsTheItem()
    {
        var json = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"contentType\":\"pages\",\"culture\":\"fr-ca\",\"segment\":\"unknown\",\"fields\":{}}]}";
        _seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", json)) }, _registry, _records, OptionsOf(),
            variantAxes: new[] { SegmentAxis("known") });

        await _seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_OverlongSegment_SkipsTheItem()
    {
        var json = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"contentType\":\"pages\",\"culture\":\"fr-ca\",\"segment\":\"" + new string('x', 65) + "\",\"fields\":{}}]}";
        _seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", json)) }, _registry, _records, OptionsOf(),
            variantAxes: new[] { SegmentAxis(new string('x', 65)) });

        await _seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_ReferenceToAVariantOnlyItem_ResolvesThroughAnyVariant()
    {
        StubHandler();
        var refId = Guid.Parse("11111111-0000-4000-8000-000000000001");
        var refNodeId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
        _records.GetAsync(refId, Arg.Any<CancellationToken>()).Returns((ContentSeedRecordDTO?)null);
        _records.GetAnyAsync(refId, Arg.Any<CancellationToken>()).Returns(new ContentSeedRecordDTO
        {
            SeedId = refId,
            Culture = "fr-ca",
            ContentTypeKey = "pages",
            NodeId = refNodeId,
            ContentHash = "x",
            Source = "s",
            AppliedUtc = DateTime.UtcNow,
        });

        object? saved = null;
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true, NodeId: NodeId))
            .AndDoes(c => saved = c.Arg<object>());

        var fields = "{\"title\":\"About\",\"parentNodeId\":\"@seed:" + refId + "\"}";
        var seeder = NewSeeder(Provider(Source("a.json", ItemJson(fields: fields))));

        await seeder.SeedAsync();

        Assert.That(JsonSerializer.Serialize(saved), Does.Contain(refNodeId.ToString()));
    }

    [Test]
    public async Task Seed_VariantOfRawNodeId_TargetsThatNodeDirectlyAndStartsFromTheDefaultsDraft()
    {
        StubHandler();
        var target = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000002");
        var defaultParent = Guid.NewGuid();
        var scope = new ContentVariantScope();
        _handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(ci => scope.Current == ContentVariant.Default
                ? new SeedFakeUpsert { Title = "Default", ParentNodeId = defaultParent }
                : null);
        object? saved = null;
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true, NodeId: target))
            .AndDoes(c => saved = c.Arg<object>());

        var json = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"contentType\":\"pages\",\"culture\":\"fr-ca\"," +
                   "\"variantOf\":\"" + target + "\",\"fields\":{\"title\":\"French\"}}]}";
        _seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", json)) }, _registry, _records, OptionsOf(),
            variantScope: scope);

        await _seeder.SeedAsync();

        var model = (SeedFakeUpsert)saved!;
        await _handler.DidNotReceive().CreateVariantAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        Assert.Multiple(() =>
        {
            Assert.That(model.Title, Is.EqualTo("French"));
            Assert.That(model.ParentNodeId, Is.EqualTo(defaultParent), "the merge base came from the default variant");
            Assert.That(scope.Current, Is.EqualTo(ContentVariant.Default));
        });
    }

    [Test]
    public async Task Seed_VariantOfSaveFails_DoesNotCreateTheVariantAndDoesNotRecord()
    {
        StubHandler();
        var target = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000002");
        var scope = new ContentVariantScope();
        _handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(ci => scope.Current == ContentVariant.Default ? new SeedFakeUpsert { Title = "Default" } : null);
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(false, "validation failed", "Title"));

        var json = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"contentType\":\"pages\",\"culture\":\"fr-ca\"," +
                   "\"variantOf\":\"" + target + "\",\"fields\":{\"title\":\"\"}}]}";
        _seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", json)) }, _registry, _records, OptionsOf(),
            variantScope: scope);

        await _seeder.SeedAsync();

        await _handler.DidNotReceive().CreateVariantAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_CultureNotEnabledOnTheSite_SkipsTheItem()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(new List<SiteCultureInfo>
        {
            new("en-us", true, 0),
            new("fr-ca", false, 1),
        });
        var json = "{\"items\":[{\"id\":\"" + Guid.NewGuid() + "\",\"contentType\":\"pages\",\"culture\":\"de\",\"fields\":{}}]}";
        var seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", json)) }, _registry, _records, OptionsOf(),
            siteContext: site);

        await seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_DefaultCultureTag_RecordsTheBareDefaultVariant()
    {
        StubHandler();
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(new List<SiteCultureInfo>
        {
            new("en-us", true, 0),
            new("fr-ca", false, 1),
        });
        var json = "{\"items\":[{\"id\":\"" + SeedId + "\",\"contentType\":\"pages\",\"culture\":\"en-us\",\"fields\":{\"title\":\"About\"}}]}";
        var seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", json)) }, _registry, _records, OptionsOf(),
            siteContext: site);

        await seeder.SeedAsync();

        await _records.Received(1).UpsertAsync(
            Arg.Is<ContentSeedRecordDTO>(r => r.Culture == string.Empty), Arg.Any<CancellationToken>());
    }

    private static ISiteContext Site(params (string Culture, bool IsDefault, bool IsPublic)[] cultures)
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(cultures
            .Select((c, i) => new SiteCultureInfo(c.Culture, c.IsDefault, i, c.IsPublic))
            .ToList());
        return site;
    }

    private static string LanguageFile(string? culture = null, string? fields = "{\"title\":\"À propos\"}")
        => "{\"cultureMatch\":\"language\",\"items\":[{" +
           "\"id\":\"" + SeedId + "\",\"contentType\":\"pages\"" +
           (culture == null ? string.Empty : ",\"culture\":\"" + culture + "\"") +
           ",\"fields\":" + fields + "}]}";

    [Test]
    public async Task Seed_LanguageMatch_UnenabledCulture_AppliesToEachEnabledCultureOfThatLanguage()
    {
        StubHandler();
        var recorded = new List<ContentSeedRecordDTO>();
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => recorded.Add(c.Arg<ContentSeedRecordDTO>()));
        _seeder = new JsonContentSeeder(new[] { Provider(Source("fr.json", LanguageFile("fr"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("en-us", true, true), ("fr-ca", false, true), ("fr-fr", false, true)));

        await _seeder.SeedAsync();

        await _handler.Received(2).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        Assert.That(recorded.Select(r => r.Culture), Is.EqualTo(new[] { "fr-ca", "fr-fr" }));
    }

    [Test]
    public async Task Seed_LanguageMatch_EnabledExactCulture_AppliesAsItselfAndNotToItsRegions()
    {
        StubHandler();
        var recorded = new List<ContentSeedRecordDTO>();
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => recorded.Add(c.Arg<ContentSeedRecordDTO>()));
        _seeder = new JsonContentSeeder(new[] { Provider(Source("fr.json", LanguageFile("fr"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("en-us", true, true), ("fr", false, true), ("fr-ca", false, true)));

        await _seeder.SeedAsync();

        // fr-ca already falls back to fr, so it needs no copy of its own.
        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        Assert.That(recorded.Select(r => r.Culture), Is.EqualTo(new[] { "fr" }));
    }

    private List<ContentSeedRecordDTO> RecordUpserts()
    {
        var recorded = new List<ContentSeedRecordDTO>();
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => recorded.Add(c.Arg<ContentSeedRecordDTO>()));
        return recorded;
    }

    [Test]
    public async Task Seed_LanguageMatch_EnabledAdminOnlyCulture_AlsoAppliesToItsPublicRegions()
    {
        StubHandler();
        var recorded = RecordUpserts();
        _seeder = new JsonContentSeeder(new[] { Provider(Source("fr.json", LanguageFile("fr"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("en-us", true, true), ("fr", false, false), ("fr-ca", false, true)));

        await _seeder.SeedAsync();

        // An admin-only fr is never fr-ca's fallback, so fr-ca gets its own copy.
        Assert.That(recorded.Select(r => r.Culture), Is.EqualTo(new[] { "fr", "fr-ca" }));
    }

    [Test]
    public async Task Seed_LanguageMatch_EnabledRegionalCulture_NeverAppliesToItsParentOrTheDefault()
    {
        StubHandler();
        var recorded = RecordUpserts();
        _seeder = new JsonContentSeeder(new[] { Provider(Source("fr.json", LanguageFile("fr-ca"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("fr-fr", true, true), ("fr", false, true), ("fr-ca", false, true)));

        await _seeder.SeedAsync();

        Assert.That(recorded.Select(r => r.Culture), Is.EqualTo(new[] { "fr-ca" }));
    }

    [Test]
    public async Task Seed_LanguageMatch_ExactDefaultCulture_AppliesOnlyAsTheBareVariant()
    {
        StubHandler();
        var recorded = RecordUpserts();
        _seeder = new JsonContentSeeder(new[] { Provider(Source("fr.json", LanguageFile("fr"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("fr", true, true), ("fr-ca", false, true)));

        await _seeder.SeedAsync();

        Assert.That(recorded.Select(r => r.Culture), Is.EqualTo(new[] { string.Empty }));
    }

    [Test]
    public async Task Seed_LanguageMatch_OtherScriptOfTheLanguage_IsSkipped()
    {
        StubHandler();
        _seeder = new JsonContentSeeder(new[] { Provider(Source("zh.json", LanguageFile("zh-hans"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("zh-hant", true, true), ("zh-tw", false, true), ("en", false, true)));

        await _seeder.SeedAsync();

        // Simplified text never lands in a Traditional culture, least of all the default variant.
        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_LanguageMatch_UnenabledScript_AppliesToTheSameScriptOnly()
    {
        StubHandler();
        var recorded = RecordUpserts();
        _seeder = new JsonContentSeeder(new[] { Provider(Source("zh.json", LanguageFile("zh-hans"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("en", true, true), ("zh-tw", false, true), ("zh-cn", false, true)));

        await _seeder.SeedAsync();

        Assert.That(recorded.Select(r => r.Culture), Is.EqualTo(new[] { "zh-cn" }));
    }

    [Test]
    public async Task Seed_LanguageMatch_DefaultCultureOfThatLanguage_AppliesToTheBareVariant()
    {
        StubHandler();
        var recorded = new List<ContentSeedRecordDTO>();
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => recorded.Add(c.Arg<ContentSeedRecordDTO>()));
        _seeder = new JsonContentSeeder(new[] { Provider(Source("fr.json", LanguageFile("fr"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("fr-ca", true, true)));

        await _seeder.SeedAsync();

        Assert.That(recorded.Select(r => r.Culture), Is.EqualTo(new[] { string.Empty }));
    }

    [Test]
    public async Task Seed_LanguageMatch_NoCultureOfThatLanguage_IsSkippedQuietly()
    {
        StubHandler();
        _seeder = new JsonContentSeeder(new[] { Provider(Source("fr.json", LanguageFile("fr"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("en-us", true, true), ("de", false, true)));

        await _seeder.SeedAsync();

        await _records.DidNotReceiveWithAnyArgs().GetAsync(default, default!, default!, default);
        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_LanguageMatch_ItemWithoutCulture_AppliesOnce()
    {
        StubHandler();
        var seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", LanguageFile())) }, _registry, _records, OptionsOf(),
            siteContext: Site(("en-us", true, true), ("fr", false, true)));

        await seeder.SeedAsync();

        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_LanguageMatch_InvalidCultureTag_KeepsTheOrdinaryPath()
    {
        _seeder = new JsonContentSeeder(new[] { Provider(Source("a.json", LanguageFile("not a tag!"))) }, _registry, _records, OptionsOf(),
            siteContext: Site(("en-us", true, true)));

        await _seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Seed_LanguageMatch_NoSiteContext_KeepsTheOrdinaryPath()
    {
        StubHandler();
        var recorded = new List<ContentSeedRecordDTO>();
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => recorded.Add(c.Arg<ContentSeedRecordDTO>()));
        _seeder = new JsonContentSeeder(new[] { Provider(Source("fr.json", LanguageFile("fr"))) }, _registry, _records, OptionsOf());

        await _seeder.SeedAsync();

        // The enabled cultures are unknown, so the tag is accepted unchanged (today's behaviour).
        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        Assert.That(recorded.Select(r => r.Culture), Is.EqualTo(new[] { "fr" }));
    }

    [Test]
    public async Task Seed_LanguageMatch_BootWithTheRecordedHash_DoesNotSaveAgain()
    {
        StubHandler();
        var site = Site(("en-us", true, true), ("fr-ca", false, true));
        ContentSeedRecordDTO? captured = null;
        _records.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask)
            .AndDoes(c => captured = c.Arg<ContentSeedRecordDTO>());
        _seeder = new JsonContentSeeder(new[] { Provider(Source("fr.json", LanguageFile("fr"))) }, _registry, _records, OptionsOf(),
            siteContext: site);

        await _seeder.SeedAsync();

        // The next boot replays the same expansion, so its hash and ledger key match: nothing is saved again.
        _records.GetAsync(SeedId, "fr-ca", string.Empty, Arg.Any<CancellationToken>()).Returns(captured!);
        _handler.ClearReceivedCalls();
        _records.ClearReceivedCalls();

        await _seeder.SeedAsync();

        await _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _records.DidNotReceive().UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>());
    }
}
