using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.RecycleBin;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests.RecycleBin;

/// <summary>The admin's and MCP's recycle bin: listing what the user may act on, and gated restores and purges.</summary>
[TestFixture]
public class RecycleBinServiceTests
{
    private IRecycleBinStore _bin = null!;
    private IContentDeleteService _deletes = null!;
    private IContentLifecycle _lifecycle = null!;
    private ICmsTransaction _transaction = null!;
    private IContentActorContext _actors = null!;
    private ContentRelationRegistry _relations = null!;
    private RecycleBinEntryDTO _entry = null!;
    private List<ContentOperation> _operations = null!;
    private string? _refusal;
    private bool _committed;

    [SetUp]
    public void SetUp()
    {
        _operations = [];
        _refusal = null;
        _committed = false;
        _bin = Substitute.For<IRecycleBinStore>();
        _entry = Entry("faqs");
        _bin.GetAsync(_entry.Id, Arg.Any<CancellationToken>()).Returns(_entry);
        _deletes = Substitute.For<IContentDeleteService>();
        _lifecycle = Substitute.For<IContentLifecycle>();
        Gate<RecycleBinRestoreResult>();
        Gate<(bool, string?)>();
        _transaction = Substitute.For<ICmsTransaction>();
        _transaction.RunAsync(Arg.Any<Func<CancellationToken, Task<bool>>>(), Arg.Any<CancellationToken>())
            .Returns(async call => _committed = await call.Arg<Func<CancellationToken, Task<bool>>>()(CancellationToken.None));
        _transaction.RunWithResultAsync(Arg.Any<Func<CancellationToken, Task<(bool, string?)>>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                var result = await call.Arg<Func<CancellationToken, Task<(bool, string?)>>>()(CancellationToken.None);
                _committed = result.Item1;
                return result;
            });
        _actors = Substitute.For<IContentActorContext>();
        _actors.Current.Returns(new ContentActor(Guid.NewGuid(), null, false));

        var faqs = Substitute.For<IAdminCrudHandler>();
        faqs.ContentType.Returns("faqs");
        faqs.CreateEmptyUpsertViewModel().Returns(new FixtureFaqUpsertViewModel());
        var pages = Substitute.For<IAdminCrudHandler>();
        pages.ContentType.Returns("folders");
        pages.CreateEmptyUpsertViewModel().Returns(new LooseFolder());
        var topics = Substitute.For<IAdminCrudHandler>();
        topics.ContentType.Returns("faqtopics");
        topics.CreateEmptyUpsertViewModel().Returns(new FixtureFaqTopicUpsertViewModel());
        _relations = new ContentRelationRegistry(new HandlerRegistryStub([faqs, pages, topics]));
    }

    /// <summary>The gate runs the work, or refuses with <see cref="_refusal"/>; it records each operation.</summary>
    private void Gate<T>()
        => _lifecycle.RunAsync(Arg.Any<ContentOperation>(), Arg.Any<Func<CancellationToken, Task<T>>>(), Arg.Any<Func<string, T>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _operations.Add(call.Arg<ContentOperation>());
                return _refusal is { } reason
                    ? Task.FromResult(call.Arg<Func<string, T>>()(reason))
                    : call.Arg<Func<CancellationToken, Task<T>>>()(CancellationToken.None);
            });

    private static RecycleBinEntryDTO Entry(string type)
    {
        var entry = new RecycleBinEntryDTO { Id = Guid.NewGuid(), NodeId = Guid.NewGuid(), ContentTypeKey = type, Title = "Item" };
        entry.Members.Add(new RecycleBinEntryNodeDTO { EntryId = entry.Id, NodeId = entry.NodeId });
        return entry;
    }

    private RecycleBinService Service(IContentPermissionFilters? filters = null)
        => new(_bin, _deletes, _lifecycle, _transaction, _relations, _actors, filters);

    // ─── Restore ─────────────────────────────────────────────────────────────

    [Test]
    public async Task RestoreAsync_RunsTheRestore_GatedAsRestoreDeleted_InATransaction()
    {
        _entry.Culture = "fr";
        _bin.RestoreAsync(_entry.Id, null, Arg.Any<CancellationToken>()).Returns(new RecycleBinRestoreResult(true, NodeId: _entry.NodeId));

        var result = await Service().RestoreAsync(_entry.Id);

        var operation = _operations.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(_committed, Is.True);
            Assert.That(operation.Action, Is.EqualTo(ContentLifecycleAction.RestoreDeleted));
            Assert.That((operation.ContentTypeKey, operation.NodeId, operation.RecycleBinEntryId), Is.EqualTo(("faqs", (Guid?)_entry.NodeId, (Guid?)_entry.Id)));
            Assert.That(operation.Variant, Is.EqualTo(new ContentVariant("fr", string.Empty)));
        });
    }

    [Test]
    public async Task RestoreAsync_Refused_OrNotInTheBin_ChangesNothing()
    {
        _refusal = "no";

        var refused = await Service().RestoreAsync(_entry.Id);
        var missing = await Service().RestoreAsync(Guid.NewGuid());

        Assert.Multiple(async () =>
        {
            Assert.That((refused.Success, refused.ErrorMessage), Is.EqualTo((false, (string?)"no")));
            Assert.That(_committed, Is.False);
            Assert.That((missing.Success, missing.ErrorMessage), Is.EqualTo((false, (string?)RecycleBinStore.NotInBinMessage)));
            await _bin.DidNotReceive().RestoreAsync(Arg.Any<Guid>(), Arg.Any<RestoredParent?>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task RestoreAsync_UnderAParentItMaySitUnder_Restores()
    {
        var topic = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "faqtopics" };
        _bin.GetNodeAsync(topic.Id, Arg.Any<CancellationToken>()).Returns(topic);
        var parent = new RestoredParent(topic.Id);
        _bin.RestoreAsync(_entry.Id, parent, Arg.Any<CancellationToken>()).Returns(new RecycleBinRestoreResult(true));

        Assert.That((await Service().RestoreAsync(_entry.Id, parent)).Success, Is.True);
    }

    [Test]
    public async Task RestoreAsync_UnderANewParent_NamesItToTheGate()
    {
        var parent = Guid.NewGuid();
        _refusal = "no";

        await Service().RestoreAsync(_entry.Id, new RestoredParent(parent));
        await Service().RestoreAsync(_entry.Id);

        Assert.That(_operations.Select(o => o.ParentNodeId), Is.EqualTo(new Guid?[] { parent, null }));
    }

    [Test]
    public async Task RestoreAsync_ANewParentThatCannotTakeIt_IsRefused()
    {
        var page = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "pages" };
        var binned = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "faqtopics", IsDeleted = true };
        _bin.GetNodeAsync(page.Id, Arg.Any<CancellationToken>()).Returns(page);
        _bin.GetNodeAsync(binned.Id, Arg.Any<CancellationToken>()).Returns(binned);
        var service = Service();

        Assert.Multiple(async () =>
        {
            Assert.That((await service.RestoreAsync(_entry.Id, new RestoredParent(null))).ErrorMessage, Is.EqualTo(RecycleBinService.NewParentRequiredMessage));
            Assert.That((await service.RestoreAsync(_entry.Id, new RestoredParent(_entry.NodeId))).ErrorMessage, Is.EqualTo(RecycleBinService.NewParentInsideMessage));
            Assert.That((await service.RestoreAsync(_entry.Id, new RestoredParent(Guid.NewGuid()))).ErrorMessage, Is.EqualTo(RecycleBinService.NewParentNotFoundMessage));
            Assert.That((await service.RestoreAsync(_entry.Id, new RestoredParent(binned.Id))).ErrorMessage, Is.EqualTo(RecycleBinService.NewParentNotFoundMessage));
            Assert.That((await service.RestoreAsync(_entry.Id, new RestoredParent(page.Id))).ErrorMessage, Is.EqualTo(RecycleBinService.NewParentTypeMessage));
            await _bin.DidNotReceive().RestoreAsync(Arg.Any<Guid>(), Arg.Any<RestoredParent?>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task RestoreAsync_ToTheRoot_WhenTheTypeNeedsNoParent_Restores()
    {
        var folder = Entry("folders");
        _bin.GetAsync(folder.Id, Arg.Any<CancellationToken>()).Returns(folder);
        var root = new RestoredParent(null);
        _bin.RestoreAsync(folder.Id, root, Arg.Any<CancellationToken>()).Returns(new RecycleBinRestoreResult(true));

        Assert.That((await Service().RestoreAsync(folder.Id, root)).Success, Is.True);
    }

    [Test]
    public async Task GetRestoreOptionsAsync_ParentGone_OffersItemsItMaySitUnder_ButItsOwn()
    {
        var gone = Guid.NewGuid();
        _bin.GetParentAsync(_entry, Arg.Any<CancellationToken>()).Returns(gone);
        var topic = new RecycleBinParentOption(Guid.NewGuid(), "Topic", "faqtopics");
        var own = new RecycleBinParentOption(_entry.NodeId, "Itself", "faqtopics");
        _bin.ListParentOptionsAsync(Arg.Is<IReadOnlyCollection<string>>(t => t.SequenceEqual(new[] { "faqtopics" })), 50, Arg.Any<CancellationToken>())
            .Returns([topic, own]);

        var options = await Service().GetRestoreOptionsAsync(_entry.Id, 50);

        Assert.Multiple(() =>
        {
            Assert.That(options.NeedsParent, Is.True);
            Assert.That(options.AllowsRoot, Is.False);
            Assert.That(options.Parents, Is.EqualTo(new[] { topic }));
        });
    }

    [Test]
    public async Task GetRestoreOptionsAsync_ATypeWithoutContainment_MayOnlyGoToTheTopLevel()
    {
        var page = Entry("pages");
        _bin.GetAsync(page.Id, Arg.Any<CancellationToken>()).Returns(page);
        _bin.GetParentAsync(page, Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());

        var options = await Service().GetRestoreOptionsAsync(page.Id);

        Assert.That((options.NeedsParent, options.AllowsRoot, options.Parents.Count), Is.EqualTo((true, true, 0)));
        await _bin.DidNotReceive().ListParentOptionsAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetRestoreOptionsAsync_NoChoiceToMake_IsNone()
    {
        var present = new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "faqtopics" };
        _bin.GetNodeAsync(present.Id, Arg.Any<CancellationToken>()).Returns(present);
        var withParent = Entry("faqs");
        _bin.GetAsync(withParent.Id, Arg.Any<CancellationToken>()).Returns(withParent);
        _bin.GetParentAsync(withParent, Arg.Any<CancellationToken>()).Returns(present.Id);

        Assert.Multiple(async () =>
        {
            Assert.That(await Service().GetRestoreOptionsAsync(Guid.NewGuid()), Is.SameAs(RecycleBinRestoreOptions.None), "not in the bin");
            Assert.That(await Service().GetRestoreOptionsAsync(_entry.Id), Is.SameAs(RecycleBinRestoreOptions.None), "no parent");
            Assert.That(await Service().GetRestoreOptionsAsync(withParent.Id), Is.SameAs(RecycleBinRestoreOptions.None), "parent still there");
        });
    }

    // ─── Purge and empty ─────────────────────────────────────────────────────

    [Test]
    public async Task PurgeAsync_RunsThePurge_GatedAsPurge()
    {
        _deletes.PurgeAsync(_entry.Id, Arg.Any<CancellationToken>()).Returns((true, (string?)null));

        var result = await Service().PurgeAsync(_entry.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((true, (string?)null)));
            Assert.That(_committed, Is.True);
            Assert.That(_operations.Single().Action, Is.EqualTo(ContentLifecycleAction.Purge));
            Assert.That(_operations.Single().RecycleBinEntryId, Is.EqualTo(_entry.Id));
        });
    }

    [Test]
    public async Task PurgeAsync_Refused_OrNotInTheBin()
    {
        _refusal = "no";

        Assert.Multiple(async () =>
        {
            Assert.That(await Service().PurgeAsync(_entry.Id), Is.EqualTo((false, (string?)"no")));
            Assert.That(await Service().PurgeAsync(Guid.NewGuid()), Is.EqualTo((false, (string?)RecycleBinStore.NotInBinMessage)));
            await _deletes.DidNotReceive().PurgeAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task EmptyAsync_PurgesEachEntry_KeepingThoseThatFail()
    {
        var other = Entry("faqs");
        _bin.GetAsync(other.Id, Arg.Any<CancellationToken>()).Returns(other);
        var before = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        _bin.ListIdsAsync(before, Arg.Any<CancellationToken>()).Returns([_entry.Id, other.Id]);
        _deletes.PurgeAsync(_entry.Id, Arg.Any<CancellationToken>()).Returns((true, (string?)null));
        _deletes.PurgeAsync(other.Id, Arg.Any<CancellationToken>()).Returns((false, (string?)"not installed"));

        Assert.That(await Service().EmptyAsync(before), Is.EqualTo((1, 1)));
    }

    // ─── List ────────────────────────────────────────────────────────────────

    [Test]
    public async Task ListAsync_Unfiltered_ListsEverything()
    {
        var page = new RecycleBinPage([_entry], 1);
        _bin.ListAsync(Arg.Is<RecycleBinListQuery>(q => q.Visible == null), Arg.Any<CancellationToken>()).Returns(page);
        var inactive = Substitute.For<IContentPermissionFilters>();

        Assert.Multiple(async () =>
        {
            Assert.That(await Service().ListAsync(new RecycleBinListQuery()), Is.SameAs(page));
            Assert.That(await Service(inactive).ListAsync(new RecycleBinListQuery()), Is.SameAs(page));
            Assert.That(() => Service().ListAsync(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ListAsync_Filtered_ListsWhatTheUserMayRestoreOrPurge_AndTheirOwn()
    {
        _bin.ListContentTypesAsync(Arg.Any<CancellationToken>()).Returns(["Faqs", "pages"]);
        var filters = Substitute.For<IContentPermissionFilters>();
        filters.IsActive.Returns(true);
        var decided = new ContentPermissionFilter(false, [], null, [], []);
        filters.ForAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(decided);
        filters.ForAsync("pages", ContentPermissions.Purge, Arg.Any<CancellationToken>()).Returns(ContentPermissionFilter.All);
        RecycleBinListQuery? asked = null;
        _bin.ListAsync(Arg.Do<RecycleBinListQuery>(q => asked = q), Arg.Any<CancellationToken>()).Returns(new RecycleBinPage([], 0));

        await Service(filters).ListAsync(new RecycleBinListQuery("pages"));

        var visible = asked!.Visible!.Compile();
        Assert.Multiple(async () =>
        {
            Assert.That(asked.ContentType, Is.EqualTo("pages"));
            Assert.That(asked.CreatedBy, Is.EqualTo(_actors.Current.UserId));
            Assert.That(visible(Version("pages")), Is.True);
            Assert.That(visible(Version("faqs")), Is.False);
            await filters.Received(1).ForAsync("Faqs", ContentPermissions.RestoreDeleted, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task ListAsync_WhoMayEmptyTheBin_SeesEveryEntry()
    {
        var filters = Substitute.For<IContentPermissionFilters>();
        filters.IsActive.Returns(true);
        var permissions = Substitute.For<IPermissionService>();
        permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Is<PermissionRequest>(r => r.Permission == KernelPermissions.EmptyRecycleBin), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));
        var page = new RecycleBinPage([_entry], 1);
        _bin.ListAsync(Arg.Is<RecycleBinListQuery>(q => q.Visible == null && q.CreatedBy == null), Arg.Any<CancellationToken>()).Returns(page);

        var listed = await new RecycleBinService(_bin, _deletes, _lifecycle, _transaction, _relations, _actors, filters, permissions)
            .ListAsync(new RecycleBinListQuery());

        Assert.That(listed, Is.SameAs(page));
        await filters.DidNotReceiveWithAnyArgs().ForAsync(default!, default!, default);
    }

    [Test]
    public async Task ListAsync_WhoMayNotEmptyTheBin_IsFiltered()
    {
        var filters = Substitute.For<IContentPermissionFilters>();
        filters.IsActive.Returns(true);
        var permissions = Substitute.For<IPermissionService>();
        permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.NoRule));
        RecycleBinListQuery? asked = null;
        _bin.ListContentTypesAsync(Arg.Any<CancellationToken>()).Returns([]);
        _bin.ListAsync(Arg.Do<RecycleBinListQuery>(q => asked = q), Arg.Any<CancellationToken>()).Returns(new RecycleBinPage([], 0));

        await new RecycleBinService(_bin, _deletes, _lifecycle, _transaction, _relations, _actors, filters, permissions)
            .ListAsync(new RecycleBinListQuery());

        Assert.That(asked!.Visible, Is.Not.Null);
    }

    [Test]
    public async Task ListAsync_Filtered_AnEmptyBin_ListsNothing()
    {
        _bin.ListContentTypesAsync(Arg.Any<CancellationToken>()).Returns([]);
        var filters = Substitute.For<IContentPermissionFilters>();
        filters.IsActive.Returns(true);
        RecycleBinListQuery? asked = null;
        _bin.ListAsync(Arg.Do<RecycleBinListQuery>(q => asked = q), Arg.Any<CancellationToken>()).Returns(new RecycleBinPage([], 0));

        await Service(filters).ListAsync(new RecycleBinListQuery());

        Assert.That(asked!.Visible!.Compile()(Version("pages")), Is.False);
    }

    [Test]
    public async Task ListContentTypesAsync_IsTheBins()
    {
        _bin.ListContentTypesAsync(Arg.Any<CancellationToken>()).Returns(["pages"]);
        Assert.That(await Service().ListContentTypesAsync(), Is.EqualTo(new[] { "pages" }));
    }

    [Test]
    public void Constructor_RejectsNulls()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new RecycleBinService(null!, _deletes, _lifecycle, _transaction, _relations, _actors), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinService(_bin, null!, _lifecycle, _transaction, _relations, _actors), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinService(_bin, _deletes, null!, _transaction, _relations, _actors), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinService(_bin, _deletes, _lifecycle, null!, _relations, _actors), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinService(_bin, _deletes, _lifecycle, _transaction, null!, _actors), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinService(_bin, _deletes, _lifecycle, _transaction, _relations, null!), Throws.ArgumentNullException);
        });
    }

    private static ContentVersion Version(string type) => new() { Node = new ContentNode { ContentTypeKey = type } };

    /// <summary>A type whose items may sit at the root or under a folder.</summary>
    private sealed class LooseFolder
    {
        [ContentRelation("folders", Kind = ContentRelationKind.Containment)]
        public Guid? FolderId { get; set; }
    }
}
