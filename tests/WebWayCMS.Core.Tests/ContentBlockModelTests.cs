using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.ContentBlock;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentBlockModelTests
{
    private IContentStore<ContentBlockDTO> _store = null!;
    private IChangeSetScope _changeSetScope = null!;
    private IMapper _mapper = null!;
    private ContentBlockModel _model = null!;
    private ContentBlockReader _reader = null!;
    private ContentBlockAdminHandler _admin = null!;

    [SetUp]
    public void SetUp()
    {
        _store = Substitute.For<IContentStore<ContentBlockDTO>>();
        _changeSetScope = Substitute.For<IChangeSetScope>();
        _mapper = TestSupport.CreateMapper();
        _model = new ContentBlockModel(_store, _mapper, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));
        _reader = new ContentBlockReader(_store, _mapper);
        _admin = new ContentBlockAdminHandler(_model, _store, _mapper);
    }

    private static ContentBlockDTO Dto(Guid? nodeId = null, int version = 0, string title = "T", string culture = "")
    {
        var nid = nodeId ?? Guid.NewGuid();
        return new ContentBlockDTO
        {
            VersionId = Guid.NewGuid(),
            Content = "c",
            Version = new ContentVersion
            {
                NodeId = nid,
                Node = new ContentNode { Id = nid, CreatedUtc = DateTime.UtcNow },
                Title = title,
                Slug = "s",
                VersionNumber = version,
                State = ContentVersionState.Draft,
                Culture = culture
            }
        };
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentBlockModel(null!, _mapper, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
            Assert.That(() => new ContentBlockModel(_store, null!, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
            Assert.That(() => new ContentBlockModel(_store, _mapper, new ContentWriteServices(null!, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Metadata_HasExpectedValues()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_model.ContentType, Is.EqualTo("contentblocks"));
            Assert.That(_model.DisplayName, Is.EqualTo("Content Block"));
            Assert.That(_admin.IndexViewPath, Does.Contain("ContentBlocks.cshtml"));
            Assert.That(_admin.UpsertViewPath, Does.Contain("ContentBlockUpsert.cshtml"));
            Assert.That(_model.SupportsVersionHistory, Is.True);
            Assert.That(_model.SupportsPublishing, Is.True);
            Assert.That(_admin.WriteRoles, Is.Null);
            Assert.That(_admin.PublishRoles, Is.Null);
            Assert.That(_admin.HasSecondaryApiList, Is.False);
            Assert.That(_admin.RegistryHandler, Is.Null);
        });
    }

    [Test]
    public async Task GetViewModelByNodeIdAsync_FoundAndNotFound()
    {
        var dto = Dto();
        _store.GetAsync(dto.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(dto, (ContentBlockDTO?)null);

        Assert.Multiple(async () =>
        {
            Assert.That(await _reader.GetViewModelByNodeIdAsync(dto.Version.Node.Id), Is.Not.Null);
            Assert.That(await _reader.GetViewModelByNodeIdAsync(dto.Version.Node.Id), Is.Null);
        });
    }

    [Test]
    public async Task GetContentBlockIndexAsync_MapsAll()
    {
        _store.StubCurrentDrafts(Dto(), Dto());

        var vm = await _admin.GetContentBlockIndexAsync();

        Assert.That(vm.ContentBlocks, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task GetUpsertModelAsync_NullId_ReturnsEmpty()
    {
        Assert.That(await _model.GetUpsertModelAsync(null), Is.Not.Null);
        Assert.That(await _model.GetUpsertModelAsync(Guid.Empty), Is.Not.Null);
    }

    [Test]
    public async Task GetUpsertModelAsync_FoundAndNotFound()
    {
        var dto = Dto();
        _store.GetCurrentDraftAsync(dto.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(dto);
        _store.GetCurrentDraftAsync(Arg.Is<Guid>(g => g != dto.Version.Node.Id), Arg.Any<CancellationToken>()).Returns((ContentBlockDTO?)null);

        Assert.Multiple(async () =>
        {
            Assert.That(await _model.GetUpsertModelAsync(dto.Version.Node.Id), Is.Not.Null);
            Assert.That(await _model.GetUpsertModelAsync(Guid.NewGuid()), Is.Null);
        });
    }

    [Test]
    public async Task SaveUpsertAsync_SuccessAndFailure()
    {
        _store.SaveDraftAsync(Arg.Any<ContentBlockDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true), new ContentWriteResult(false, "err"));

        Assert.Multiple(async () =>
        {
            Assert.That((await _model.SaveUpsertAsync(new ContentBlockUpsertViewModel { Title = "T", Content = "c" })).Success, Is.True);
            Assert.That((await _model.SaveUpsertAsync(new ContentBlockUpsertViewModel { Title = "T", Content = "c" })).Success, Is.False);
        });
    }

    [Test]
    public async Task SaveUpsertAsync_ObjectOverload_WrapsResult()
    {
        _store.SaveDraftAsync(Arg.Any<ContentBlockDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true), new ContentWriteResult(false, "err"));

        var ok = await _model.SaveUpsertAsync((object)new ContentBlockUpsertViewModel { Title = "T", Content = "c" });
        var fail = await _model.SaveUpsertAsync((object)new ContentBlockUpsertViewModel { Title = "T", Content = "c" });

        Assert.Multiple(() =>
        {
            Assert.That(ok.Success, Is.True);
            Assert.That(fail.Success, Is.False);
        });
    }

    [Test]
    public async Task DeleteAsync_DelegatesToStore()
    {
        _store.DeleteAsync(Arg.Any<Guid>(), false, Arg.Any<CancellationToken>()).Returns(true);

        Assert.That(await _model.DeleteAsync(Guid.NewGuid()), Is.True);
    }

    [Test]
    public async Task VersionHistory_BuildsWhenVersionsExistAndNullWhenNot()
    {
        var nodeId = Guid.NewGuid();
        _store.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>())
            .Returns(new List<ContentBlockDTO> { Dto(nodeId: nodeId, version: 1), Dto(nodeId: nodeId, version: 0) },
                new List<ContentBlockDTO>());

        Assert.Multiple(async () =>
        {
            Assert.That(await _model.GetVersionHistoryAsync(nodeId), Is.Not.Null);
            Assert.That(await _model.GetVersionHistoryViewModelAsync(nodeId), Is.Null);
        });
    }

    [Test]
    public async Task DeleteVersionAsync_DelegatesToStore()
    {
        _store.DeleteVersionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);

        Assert.That(await _model.DeleteVersionAsync(Guid.NewGuid()), Is.True);
    }

    [Test]
    public async Task PublishAsync_SuccessAndFailure()
    {
        _store.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true), new ContentWriteResult(false, "err"));

        Assert.Multiple(async () =>
        {
            Assert.That((await _model.PublishAsync(Guid.NewGuid())).Success, Is.True);
            Assert.That((await _model.PublishAsync(Guid.NewGuid())).Success, Is.False);
        });
    }

    [Test]
    public async Task UnpublishAsync_SuccessAndFailure()
    {
        _store.UnpublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true), new ContentWriteResult(false, "err"));

        Assert.Multiple(async () =>
        {
            Assert.That((await _model.UnpublishAsync(Guid.NewGuid())).Success, Is.True);
            Assert.That((await _model.UnpublishAsync(Guid.NewGuid())).Success, Is.False);
        });
    }

    [Test]
    public async Task RestoreVersionAsync_SuccessAndFailure()
    {
        _store.RestoreAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true), new ContentWriteResult(false, "err"));

        Assert.Multiple(async () =>
        {
            Assert.That((await _model.RestoreVersionAsync(Guid.NewGuid())).Success, Is.True);
            Assert.That((await _model.RestoreVersionAsync(Guid.NewGuid())).Success, Is.False);
        });
    }

    [Test]
    public async Task RestoreVersionAsync_StaleCheckComparesWithinTheRestoredVersionsVariant()
    {
        var scope = new ContentVariantScope();
        var model = new ContentBlockModel(_store, _mapper, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), variantScope: scope));
        var nodeId = Guid.NewGuid();
        var frHistorical = Dto(nodeId: nodeId, version: 1, culture: "fr");
        var frCurrent = Dto(nodeId: nodeId, version: 2, culture: "fr");
        var defaultCurrent = Dto(nodeId: nodeId, version: 7);
        _store.GetVersionAsync(frHistorical.VersionId, Arg.Any<CancellationToken>()).Returns(frHistorical);
        _store.GetCurrentDraftAsync(nodeId, Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current.Culture == "fr" ? frCurrent : defaultCurrent);
        _store.RestoreAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));

        // The ambient scope is the default language, whose draft moved far past; the check must compare the FR
        // draft (the restored version's own variant): 2 is fresh, 3 is stale.
        var valid = await model.RestoreVersionAsync(frHistorical.VersionId, 2);
        var stale = await model.RestoreVersionAsync(frHistorical.VersionId, 3);

        Assert.Multiple(() =>
        {
            Assert.That(valid.Success, Is.True, "the default draft's newer number must not refuse an fr restore");
            Assert.That(stale.Success, Is.False);
            Assert.That(stale.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.StaleVersionMessage));
        });
    }

    [Test]
    public async Task BaseHandlerDefaults_SecondaryApiListIsEmpty()
    {
        Assert.That(await _admin.GetSecondaryApiListAsync("anything"), Is.Empty);
    }

    [Test]
    public async Task AdminHandler_IndexUpsertCreateApiAndRestore()
    {
        _store.StubCurrentDrafts(Dto());
        var dto = Dto(version: 5);
        var historical = Dto(nodeId: dto.Version.Node.Id, version: 2);
        _store.GetCurrentDraftAsync(dto.Version.Node.Id, Arg.Any<CancellationToken>()).Returns(dto);
        _store.GetVersionAsync(historical.VersionId, Arg.Any<CancellationToken>()).Returns(historical);

        var emptyQuery = new MvcHarness().NewHttpContext(Array.Empty<string>()).Request.Query;

        Assert.Multiple(async () =>
        {
            Assert.That(await _admin.GetIndexViewModelAsync(), Is.InstanceOf<ContentBlockIndexViewModel>());
            Assert.That(await _model.GetUpsertViewModelAsync(dto.Version.Node.Id, emptyQuery), Is.Not.Null);
            Assert.That(_model.CreateEmptyUpsertViewModel(), Is.InstanceOf<ContentBlockUpsertViewModel>());
            Assert.That(await _admin.GetApiListAsync(), Is.Not.Null);
            var restore = (ContentBlockUpsertViewModel)(await _model.GetRestoreVersionViewModelAsync(historical.VersionId))!;
            Assert.That(restore.ExpectedVersionNumber, Is.EqualTo(dto.Version.VersionNumber));
        });
    }

    [Test]
    public async Task GetIndexViewModelAsync_Query_PagesTheBlocks()
    {
        _store.StubCurrentDrafts(Dto(), Dto(), Dto());

        var index = (ContentBlockIndexViewModel)await _admin.GetIndexViewModelAsync(PagingQuery.For(1, 1));

        Assert.That((index.ContentBlocks.Count, index.Paging.Total, index.Paging.Skip, index.Paging.Take), Is.EqualTo((1, 3, 1, 1)));
    }

    [Test]
    public async Task GetApiList_InATranslation_MarksTheFallbackDrafts()
    {
        var scope = new ContentVariantScope();
        var model = new ContentBlockModel(_store, _mapper, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), variantScope: scope));
        var admin = new ContentBlockAdminHandler(model, _store, _mapper, variantScope: scope);
        var untranslated = Dto(title: "English");
        var viaFrench = Dto(title: "Via fr", culture: "fr");
        _store.GetAllCurrentDraftsInChainAsync(Arg.Any<CancellationToken>())
            .Returns(new List<ContentBlockDTO> { untranslated, viaFrench });

        List<string> titles;
        using (scope.Use(new ContentVariant("fr-ca", string.Empty)))
        {
            titles = (await admin.GetApiListAsync())
                .Select(i => (string)i.GetType().GetProperty("title")!.GetValue(i)!)
                .ToList();
        }

        Assert.That(titles, Is.EqualTo(new[] { "English — Not translated", "Via fr — Showing fr" }),
            "a picker entry names the variant its shown draft came from");
    }

    [Test]
    public async Task GetApiList_InATranslation_UsesTheFallbackChainReads()
    {
        var scope = new ContentVariantScope();
        var model = new ContentBlockModel(_store, _mapper, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), variantScope: scope));
        var admin = new ContentBlockAdminHandler(model, _store, _mapper, variantScope: scope);
        var defaultBlock = Dto(title: "Default");
        // The chain read's result is the fr draft itself, so the picker's title carries no fallback suffix.
        var frBlock = Dto(title: "Français", culture: "fr");
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(new List<ContentBlockDTO> { defaultBlock });
        _store.GetAllCurrentDraftsInChainAsync(Arg.Any<CancellationToken>()).Returns(new List<ContentBlockDTO> { frBlock });

        var defaultList = (await admin.GetApiListAsync()).ToList();
        List<string> translatedList;
        using (scope.Use(new ContentVariant("fr", string.Empty)))
        {
            translatedList = (await admin.GetApiListAsync())
                .Select(i => (string)i.GetType().GetProperty("title")!.GetValue(i)!)
                .ToList();
        }

        Assert.Multiple(() =>
        {
            Assert.That(defaultList, Has.Count.EqualTo(1));
            Assert.That(translatedList, Is.EqualTo(new[] { "Français" }));
        });
    }
}
