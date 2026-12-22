using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class InvariantWriteGuardTests
{
    private static readonly ContentVariant Fr = new("fr", string.Empty);

    private IContentStore<FixtureInvariantDTO> _store = null!;
    private IMapper _mapper = null!;
    private ContentVariantScope _scope = null!;
    private IContentRelations _relations = null!;
    private readonly Guid _nodeId = Guid.NewGuid();
    private readonly Guid _parent = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _store = Substitute.For<IContentStore<FixtureInvariantDTO>>();
        _mapper = new MapperConfiguration(c => c.AddProfile(new FixtureInvariantProfile())).CreateMapper();
        _scope = new ContentVariantScope();
        _relations = Substitute.For<IContentRelations>();
        _relations.GetCurrentDraftTargetsAsync(_nodeId, nameof(FixtureInvariantUpsertViewModel.ParentId), Arg.Any<CancellationToken>())
            .Returns([_parent]);
        _store.SaveDraftAsync(Arg.Any<FixtureInvariantDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: _nodeId));
        _store.GetCurrentDraftAsync(_nodeId, Arg.Any<CancellationToken>()).Returns(DefaultDto());
    }

    private FixtureInvariantDTO DefaultDto()
        => new()
        {
            Code = "default",
            Body = "en",
            VersionId = Guid.NewGuid(),
            Version = new ContentVersion { NodeId = _nodeId, Node = new ContentNode { Id = _nodeId }, Title = "T" }
        };

    private FixtureInvariantModel Model(InvariantFieldMap? invariants = null, bool relations = true)
        => new(_store, _mapper, new ContentWriteServices(
            Substitute.For<IChangeSetScope>(),
            TestSupport.AcceptingBinder(),
            TestSupport.PassThroughDeletes(),
            variantScope: _scope,
            relations: relations ? _relations : null,
            invariants: invariants ?? new InvariantFieldMap([typeof(FixtureInvariantDTO)])));

    private FixtureInvariantUpsertViewModel View(string code = "changed", Guid? parent = null)
        => new()
        {
            NodeId = _nodeId,
            Title = "T",
            Slug = "t",
            Code = code,
            ParentId = parent ?? _parent,
            Body = "fr"
        };

    [Test]
    public async Task Save_InANonDefaultVariant_KeepsTheDefaultInvariantValue()
    {
        FixtureInvariantDTO? saved = null;
        _store.SaveDraftAsync(Arg.Do<FixtureInvariantDTO>(d => saved = d), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: _nodeId));

        using (_scope.Use(Fr))
        {
            var result = await Model().SaveUpsertAsync(View());
            Assert.That(result.Success, Is.True);
        }

        Assert.Multiple(() =>
        {
            Assert.That(saved!.Code, Is.EqualTo("default"));
            Assert.That(saved.Body, Is.EqualTo("fr"));
        });
    }

    [Test]
    public async Task Save_ChangingAnInvariantContainment_IsRefused()
    {
        using (_scope.Use(Fr))
        {
            var result = await Model().SaveUpsertAsync(View(parent: Guid.NewGuid()));

            Assert.Multiple(() =>
            {
                Assert.That(result.Success, Is.False);
                Assert.That(result.ErrorMessage, Is.EqualTo("Edit this in the default language."));
                Assert.That(result.ErrorField, Is.EqualTo(nameof(FixtureInvariantUpsertViewModel.ParentId)));
            });
        }

        await _store.DidNotReceive().SaveDraftAsync(Arg.Any<FixtureInvariantDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Save_AManyValuedContainmentInAnotherOrder_IsTheSameSet()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        _relations.GetCurrentDraftTargetsAsync(_nodeId, nameof(FixtureInvariantUpsertViewModel.GroupIds), Arg.Any<CancellationToken>())
            .Returns([first, second]);

        using (_scope.Use(Fr))
        {
            var view = new FixtureInvariantUpsertViewModel
            {
                NodeId = _nodeId, Title = "T", Slug = "t", Code = "c", ParentId = _parent,
                GroupIds = [second, first, first, Guid.Empty]
            };
            var result = await Model().SaveUpsertAsync(view);
            Assert.That(result.Success, Is.True);
        }
    }

    [Test]
    public async Task Save_AManyValuedContainmentWithAnotherTarget_IsRefused()
    {
        _relations.GetCurrentDraftTargetsAsync(_nodeId, nameof(FixtureInvariantUpsertViewModel.GroupIds), Arg.Any<CancellationToken>())
            .Returns([Guid.NewGuid()]);

        using (_scope.Use(Fr))
        {
            var view = new FixtureInvariantUpsertViewModel
            {
                NodeId = _nodeId, Title = "T", Slug = "t", Code = "c", ParentId = _parent, GroupIds = [Guid.NewGuid()]
            };
            var result = await Model().SaveUpsertAsync(view);
            Assert.That(result.ErrorField, Is.EqualTo(nameof(FixtureInvariantUpsertViewModel.GroupIds)));
        }
    }

    [Test]
    public async Task Save_VariantOnlyNode_KeepsItsOwnValues()
    {
        _store.GetCurrentDraftAsync(_nodeId, Arg.Any<CancellationToken>()).Returns((FixtureInvariantDTO?)null);

        using (_scope.Use(Fr))
        {
            var result = await Model().SaveUpsertAsync(View(code: "fr only"));
            Assert.That(result.Success, Is.True);
        }

        await _store.Received(1).SaveDraftAsync(
            Arg.Is<FixtureInvariantDTO>(d => d.Code == "fr only"), Arg.Any<int?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Save_WithoutARelationService_OnlyCopiesTheInvariantMembers()
    {
        using (_scope.Use(Fr))
        {
            var result = await Model(relations: false).SaveUpsertAsync(View(parent: Guid.NewGuid()));
            Assert.That(result.Success, Is.True);
        }
    }

    [Test]
    public async Task Save_InTheDefaultVariant_DoesNotLoadTheDefaultAgain()
    {
        var result = await Model().SaveUpsertAsync(View());
        Assert.That(result.Success, Is.True);
        await _store.DidNotReceive().GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Save_WithNoNodeId_SkipsTheGuard()
    {
        using (_scope.Use(Fr))
        {
            var view = new FixtureInvariantUpsertViewModel { NodeId = null, Title = "T", Slug = "t", Code = "new", ParentId = _parent };
            var result = await Model().SaveUpsertAsync(view);
            Assert.That(result.Success, Is.True);
        }
    }

    [Test]
    public async Task Save_WithAnEmptyNodeId_SkipsTheGuard()
    {
        using (_scope.Use(Fr))
        {
            var view = new FixtureInvariantUpsertViewModel { NodeId = Guid.Empty, Title = "T", Slug = "t", Code = "new", ParentId = _parent };
            var result = await Model().SaveUpsertAsync(view);
            Assert.That(result.Success, Is.True);
        }
    }

    [Test]
    public void Save_AModelThatIsNotAContentViewModel_SkipsTheGuardAndFailsInTheTypeCore()
    {
        using (_scope.Use(Fr))
        {
            Assert.That(async () => await Model().SaveUpsertAsync(new object()),
                Throws.TypeOf<InvalidCastException>());
        }
    }

    [Test]
    public async Task GetDefaultOwnedFieldsAsync_InATranslation_NamesTheInvariantsAndContainments()
    {
        IReadOnlyCollection<string> fields;
        using (_scope.Use(Fr))
            fields = await Model().GetDefaultOwnedFieldsAsync(_nodeId, typeof(FixtureInvariantUpsertViewModel));

        Assert.That(fields, Is.EquivalentTo(new[]
        {
            nameof(FixtureInvariantUpsertViewModel.Code),
            nameof(FixtureInvariantUpsertViewModel.ParentId),
            nameof(FixtureInvariantUpsertViewModel.GroupIds),
        }));
    }

    [Test]
    public async Task GetDefaultOwnedFieldsAsync_InvariantMissingFromTheView_IsLeftOut()
    {
        IReadOnlyCollection<string> fields;
        using (_scope.Use(Fr))
            fields = await Model().GetDefaultOwnedFieldsAsync(_nodeId, typeof(BaseContentViewModel));

        Assert.That(fields, Is.Empty);
    }

    [Test]
    public async Task GetDefaultOwnedFieldsAsync_DefaultVariantEmptyIdOrNoDefaultVersion_IsEmpty()
    {
        var model = Model();
        var inDefault = await model.GetDefaultOwnedFieldsAsync(_nodeId, typeof(FixtureInvariantUpsertViewModel));
        IReadOnlyCollection<string> emptyId;
        IReadOnlyCollection<string> variantOnly;
        using (_scope.Use(Fr))
        {
            emptyId = await model.GetDefaultOwnedFieldsAsync(Guid.Empty, typeof(FixtureInvariantUpsertViewModel));
            variantOnly = await model.GetDefaultOwnedFieldsAsync(Guid.NewGuid(), typeof(FixtureInvariantUpsertViewModel));
        }

        Assert.Multiple(() =>
        {
            Assert.That(inDefault, Is.Empty);
            Assert.That(emptyId, Is.Empty);
            Assert.That(variantOnly, Is.Empty);
            Assert.That(() => model.GetDefaultOwnedFieldsAsync(_nodeId, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task DeleteVariantAsync_ReportsTheStoresDistinctMessage()
    {
        // A default-variant version remains, so each delete is an ordinary variant delete; de's version is live.
        var defaultDto = DefaultDto();
        var frDto = DefaultDto();
        frDto.Version.Culture = "fr";
        frDto.Version.State = ContentVersionState.Draft;
        var deDto = DefaultDto();
        deDto.Version.Culture = "de";
        deDto.Version.State = ContentVersionState.Published;
        _store.GetAllVersionsAsync(_nodeId, Arg.Any<CancellationToken>()).Returns([defaultDto, frDto, deDto]);
        _store.DeleteVariantAsync(_nodeId, Fr, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));
        _store.DeleteVariantAsync(_nodeId, new ContentVariant("de", string.Empty), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(false, ContentStore<FixtureInvariantDTO>.LiveVariantDeleteMessage));
        _store.DeleteVariantAsync(_nodeId, new ContentVariant("es", string.Empty), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(false, ContentStore<FixtureInvariantDTO>.VariantNotFoundMessage));
        var model = Model();

        var deleted = await model.DeleteVariantAsync(_nodeId, "fr", string.Empty);
        var live = await model.DeleteVariantAsync(_nodeId, "de", string.Empty);
        var missing = await model.DeleteVariantAsync(_nodeId, "es", string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Success, Is.True);
            Assert.That(live.Success, Is.False);
            Assert.That(live.ErrorMessage, Does.Contain("live variant must be unpublished first"));
            Assert.That(missing.Success, Is.False);
            Assert.That(missing.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.VariantNotFoundMessage));
        });
    }

    [Test]
    public async Task DeleteVariantAsync_LastRemainingVariant_RunsTheNodeDeleteInstead()
    {
        // The item's only versions are fr drafts: deleting the fr variant deletes the item, through the normal
        // node delete (so the relation engine's checks and cascade apply, and it goes to the recycle bin), not the
        // variant-only store delete.
        var frDto = DefaultDto();
        frDto.Version.Culture = "fr";
        frDto.Version.State = ContentVersionState.Draft;
        _store.GetAllVersionsAsync(_nodeId, Arg.Any<CancellationToken>()).Returns([frDto]);
        var deletes = Substitute.For<IContentDeleteService>();
        deletes.MoveToBinAsync(_nodeId, Arg.Any<CancellationToken>()).Returns((true, (string?)null, 0));
        var model = new FixtureInvariantModel(_store, _mapper, new ContentWriteServices(
            Substitute.For<IChangeSetScope>(),
            TestSupport.AcceptingBinder(),
            deletes,
            variantScope: _scope,
            invariants: new InvariantFieldMap([typeof(FixtureInvariantDTO)])));

        var deleted = await model.DeleteVariantAsync(_nodeId, "fr", string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Success, Is.True);
            Assert.That(deleted.ErrorMessage, Does.Contain("no version in any other language"));
            Assert.That(() => deletes.Received(1).MoveToBinAsync(_nodeId, Arg.Any<CancellationToken>()), Throws.Nothing);
            Assert.That(() => _store.DidNotReceive().DeleteVariantAsync(Arg.Any<Guid>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>()), Throws.Nothing);
        });
    }

    [Test]
    public async Task DeleteVariantAsync_RefusedNodeDelete_LeavesTheItemIntact()
    {
        var frDto = DefaultDto();
        frDto.Version.Culture = "fr";
        frDto.Version.State = ContentVersionState.Draft;
        _store.GetAllVersionsAsync(_nodeId, Arg.Any<CancellationToken>()).Returns([frDto]);
        var deletes = Substitute.For<IContentDeleteService>();
        deletes.MoveToBinAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((false, "It is still referenced.", 0));
        var model = new FixtureInvariantModel(_store, _mapper, new ContentWriteServices(
            Substitute.For<IChangeSetScope>(),
            TestSupport.AcceptingBinder(),
            deletes,
            variantScope: _scope,
            invariants: new InvariantFieldMap([typeof(FixtureInvariantDTO)])));

        var deleted = await model.DeleteVariantAsync(_nodeId, "fr", string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Success, Is.False);
            Assert.That(deleted.ErrorMessage, Is.EqualTo("It is still referenced."));
            Assert.That(() => _store.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()), Throws.Nothing);
            Assert.That(() => _store.DidNotReceive().DeleteVariantAsync(Arg.Any<Guid>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>()), Throws.Nothing,
                "a refused node delete leaves even the last variant in place");
        });
    }

    [Test]
    public async Task DeleteVariantAsync_LiveOrMissingOrDefaultVariant_IsRefused()
    {
        var frDto = DefaultDto();
        frDto.Version.Culture = "fr";
        frDto.Version.State = ContentVersionState.Published;
        _store.GetAllVersionsAsync(_nodeId, Arg.Any<CancellationToken>()).Returns([frDto]);
        var model = Model();

        var live = await model.DeleteVariantAsync(_nodeId, "fr", string.Empty);
        var missing = await model.DeleteVariantAsync(_nodeId, "de", string.Empty);
        var defaultVariant = await model.DeleteVariantAsync(_nodeId, string.Empty, string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(live.Success, Is.False);
            Assert.That(live.ErrorMessage, Is.EqualTo(ContentStore<FixtureInvariantDTO>.LiveVariantDeleteMessage),
                "a live variant is never deleted, not even to remove the whole item");
            Assert.That(missing.Success, Is.False);
            Assert.That(missing.ErrorMessage, Is.EqualTo(ContentStore<FixtureInvariantDTO>.VariantNotFoundMessage));
            Assert.That(defaultVariant.Success, Is.False);
            Assert.That(defaultVariant.ErrorMessage, Is.EqualTo(ContentStore<FixtureInvariantDTO>.DefaultVariantDeleteMessage));
            Assert.That(() => _store.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()), Throws.Nothing);
        });
    }

    [Test]
    public async Task IAdminCrudHandler_GetDefaultOwnedFieldsAsync_DefaultsToNone()
    {
        IAdminCrudHandler handler = new MinimalHandler();

        Assert.That(await handler.GetDefaultOwnedFieldsAsync(Guid.NewGuid(), typeof(object)), Is.Empty);
    }
}
