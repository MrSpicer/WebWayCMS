using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests.Lifecycle;

/// <summary>A save names the parent it puts the item under to the gate, so that the parent's rules count.</summary>
[TestFixture]
public class ContainmentParentGateTests
{
    private readonly Guid _node = Guid.NewGuid();
    private readonly Guid _parent = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private CapturingContentLifecycle _lifecycle = null!;
    private ContentVariantScope _scope = null!;
    private IContentStore<FixtureInvariantDTO> _store = null!;
    private IContentRelations _relations = null!;

    [SetUp]
    public void SetUp()
    {
        _lifecycle = new CapturingContentLifecycle();
        _scope = new ContentVariantScope();
        _store = Substitute.For<IContentStore<FixtureInvariantDTO>>();
        _store.SaveDraftAsync(Arg.Any<FixtureInvariantDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: _node));
        _relations = Substitute.For<IContentRelations>();
        _relations.GetCurrentDraftTargetsAsync(_node, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([]);
        _relations.GetCurrentDraftTargetsAsync(_node, nameof(FixtureInvariantUpsertViewModel.ParentId), Arg.Any<CancellationToken>())
            .Returns([_parent]);
    }

    private FixtureInvariantModel Model(bool relations = true) => new(
        _store,
        new MapperConfiguration(c => c.AddProfile(new FixtureInvariantProfile())).CreateMapper(),
        new ContentWriteServices(
            Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), _lifecycle,
            variantScope: _scope, relations: relations ? _relations : null, invariants: new InvariantFieldMap([typeof(FixtureInvariantDTO)])));

    private static FixtureInvariantUpsertViewModel View(Guid? node, Guid parent, params Guid[] groups)
        => new() { NodeId = node, Title = "T", Slug = "t", ParentId = parent, GroupIds = groups };

    private Guid?[] SavedUnder() => _lifecycle.Runs.Where(r => r.Action == ContentLifecycleAction.Save).Select(r => r.ParentNodeId).ToArray();

    [Test]
    public async Task ACreate_IsUnderItsParent_AsCreateTargetOfSays()
    {
        var view = View(null, _parent);
        await Model().SaveUpsertAsync(view);

        Assert.That(SavedUnder(), Is.EqualTo(new Guid?[] { _parent }));
        Assert.That(Model().CreateTargetOf(view).ParentNodeId, Is.EqualTo(_parent));
        Assert.That(Model().CreateTargetOf(View(null, Guid.Empty)).ParentNodeId, Is.Null);
    }

    [Test]
    public async Task AnEdit_NamesAParentOnlyWhenItChanges()
    {
        await Model().SaveUpsertAsync(View(_node, _parent));
        await Model().SaveUpsertAsync(View(_node, _other));

        Assert.That(SavedUnder(), Is.EqualTo(new Guid?[] { null, _other }));
    }

    [Test]
    public async Task ATranslation_OrAHandlerWithoutRelations_NamesNone()
    {
        await Model(relations: false).SaveUpsertAsync(View(_node, _other));
        using (_scope.Use(new ContentVariant("fr", string.Empty)))
            await Model().SaveUpsertAsync(View(_node, _parent));

        Assert.That(SavedUnder(), Is.EqualTo(new Guid?[] { null, null }));
    }

    [Test]
    public async Task EveryFurtherParent_IsAskedToo_AndARefusalSavesNothing()
    {
        var allowed = await Model().SaveUpsertAsync(View(null, _parent, _other, _parent));
        var asked = _lifecycle.Authorized.Select(o => o.ParentNodeId).ToArray();
        var refusing = Substitute.For<IContentLifecycle>();
        refusing.RunAsync(Arg.Any<ContentOperation>(), Arg.Any<Func<CancellationToken, Task<Controllers.Admin.Handlers.AdminSaveResult>>>(),
                Arg.Any<Func<string, Controllers.Admin.Handlers.AdminSaveResult>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<Func<CancellationToken, Task<Controllers.Admin.Handlers.AdminSaveResult>>>()(default));
        refusing.AuthorizeAsync(Arg.Any<ContentOperation>(), Arg.Any<CancellationToken>()).Returns(ContentGuardDecision.Deny("Not there."));
        _store.ClearReceivedCalls();
        var model = new FixtureInvariantModel(_store, new MapperConfiguration(c => c.AddProfile(new FixtureInvariantProfile())).CreateMapper(),
            new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), refusing,
                variantScope: _scope, relations: _relations));

        var refused = await model.SaveUpsertAsync(View(null, _parent, _other));

        Assert.That((allowed.Success, refused.Success, refused.ErrorMessage), Is.EqualTo((true, false, (string?)"Not there.")));
        Assert.That(asked, Is.EqualTo(new Guid?[] { _other }));
        await _store.DidNotReceiveWithAnyArgs().SaveDraftAsync(default!, default, default);
    }

    [Test]
    public void ContainmentParents_NullForm_Throws()
        => Assert.That(() => ContainmentParents.Of(null!), Throws.ArgumentNullException);
}
