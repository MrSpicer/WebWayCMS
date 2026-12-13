using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;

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
        => new(_store, _mapper, new AdminCrudServices(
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
}
