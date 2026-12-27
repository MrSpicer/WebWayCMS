using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.ContentBlock;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class InterfaceDefaultsTests
{
    [Test]
    public async Task IAdminCrudHandler_DefaultMembers()
    {
        IAdminCrudHandler handler = new MinimalHandler();
        var query = new MvcHarness().NewHttpContext(Array.Empty<string>()).Request.Query;

        Assert.Multiple(async () =>
        {
            Assert.That(await handler.GetIndexViewModelAsync(query), Is.EqualTo("index"));
            Assert.That(handler.SupportsVersionHistory, Is.False);
            Assert.That(handler.SupportsPreview, Is.False);
            Assert.That(handler.IsCultureNeutral, Is.False);
            Assert.That(handler.DeleteRemovesItem, Is.False);
            Assert.That(handler.SecondaryApiListKeys, Is.Empty);
            Assert.That(await handler.GetVersionHistoryViewModelAsync(Guid.NewGuid()), Is.Null);
            Assert.That(await handler.GetRestoreVersionViewModelAsync(Guid.NewGuid()), Is.Null);
            Assert.That(await handler.DeleteVersionAsync(Guid.NewGuid()), Is.False);
        });
    }

    [Test]
    public void IContentWriteHandler_CreateTargetOf_NamesNoParentOrComponent_ByDefault()
    {
        IContentWriteHandler handler = new MinimalHandler();

        Assert.That(handler.CreateTargetOf(new object()), Is.EqualTo(((Guid?)null, (string?)null)));
    }

    [Test]
    public async Task IAdminCrudHandler_VariantDefaults_AreUnsupported()
    {
        IAdminCrudHandler handler = new MinimalHandler();
        var nodeId = Guid.NewGuid();

        var created = await handler.CreateVariantAsync(nodeId, "fr-ca", string.Empty);
        var deleted = await handler.DeleteVariantAsync(nodeId, "fr-ca", string.Empty);
        var variants = await handler.GetVariantsAsync(nodeId);

        Assert.Multiple(() =>
        {
            Assert.That(created.Success, Is.False);
            Assert.That(created.ErrorMessage, Does.Contain("not supported"));
            Assert.That(deleted.Success, Is.False);
            Assert.That(variants, Is.Empty);
        });
    }

    [Test]
    public async Task IAdminCrudHandler_PublishingDefaults()
    {
        IAdminCrudHandler handler = new MinimalHandler();

        Assert.Multiple(async () =>
        {
            Assert.That(handler.SupportsPublishing, Is.True);
            Assert.That((await handler.PublishAsync(Guid.NewGuid())).Success, Is.False);
            Assert.That((await handler.PublishAsync(Guid.NewGuid())).ErrorMessage, Is.EqualTo("Publishing is not supported."));
            Assert.That((await handler.UnpublishAsync(Guid.NewGuid())).Success, Is.False);
            Assert.That((await handler.UnpublishAsync(Guid.NewGuid())).ErrorMessage, Is.EqualTo("Unpublishing is not supported."));
            Assert.That((await handler.RestoreVersionAsync(Guid.NewGuid())).Success, Is.False);
            Assert.That((await handler.RestoreVersionAsync(Guid.NewGuid())).ErrorMessage, Is.EqualTo("Restoring versions is not supported."));
        });
    }

    [Test]
    public async Task IAdminCrudHandler_ContainmentDefaults()
    {
        IAdminCrudHandler handler = new MinimalHandler();

        Assert.Multiple(async () =>
        {
            Assert.That(await handler.GetRelatedChildrenAsync("Parent", Guid.NewGuid()), Is.Empty);
            Assert.That(await handler.GetRelatedChildrenInChainAsync("Parent", Guid.NewGuid()), Is.Empty,
                "the chain twin defaults to the plain children read (MCP keeps the plain list)");
            Assert.That(await handler.ReorderRelatedAsync("Parent", Guid.NewGuid(), []),
                Is.EqualTo((false, IAdminCrudHandler.ReorderNotSupportedMessage)));
            Assert.That(await handler.MoveRelatedAsync("Parent", Guid.NewGuid(), Guid.NewGuid(), 0, 1),
                Is.EqualTo((false, IAdminCrudHandler.MoveNotSupportedMessage)));
        });
    }

    [Test]
    public async Task IAdminCrudHandler_ApiListExcludingSubtree_DefaultsToThePlainList()
    {
        IAdminCrudHandler handler = new MinimalHandler();

        Assert.That(await handler.GetApiListExcludingSubtreeAsync(Guid.NewGuid()), Is.Empty);
    }

    [Test]
    public async Task AdminCrudModel_ApiListExcludingSubtree_DefaultsToThePlainList()
    {
        var store = Substitute.For<IContentStore<ContentBlockDTO>>();
        var model = new MinimalAdminCrudModel(new MinimalCrudModel(store, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), store);

        Assert.That(await model.GetApiListExcludingSubtreeAsync(Guid.NewGuid()), Is.Empty);
    }

    [Test]
    public async Task AdminCrudModel_IndexWithQuery_DefaultsToTheParameterlessIndex()
    {
        var store = Substitute.For<IContentStore<ContentBlockDTO>>();
        var model = new MinimalAdminCrudModel(new MinimalCrudModel(store, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), store);

        Assert.That(await model.GetIndexViewModelAsync(new Microsoft.AspNetCore.Http.QueryCollection()), Is.EqualTo("index"));
    }

    [Test]
    public async Task AdminCrudModel_ApiListPage_PagesTheStore_TitledByPickerTitle()
    {
        var store = Substitute.For<IContentStore<ContentBlockDTO>>();
        var block = new ContentBlockDTO { Version = new ContentVersion { Title = null, Node = new ContentNode { Id = Guid.NewGuid() } } };
        store.GetCurrentDraftsPageAsync(3, 1, Arg.Any<CancellationToken>()).Returns(new ContentPage<ContentBlockDTO>([block], 4, 3, 1));
        var model = new MinimalAdminCrudModel(new MinimalCrudModel(store, new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), store);

        var page = await model.GetApiListPageAsync(3, 1);

        Assert.Multiple(() =>
        {
            Assert.That((page.Total, page.Skip, page.Take), Is.EqualTo((4, 3, 1)));
            Assert.That(System.Text.Json.JsonSerializer.Serialize(page.Items.Single()), Is.EqualTo($"{{\"id\":\"{block.Version.Node.Id}\",\"title\":\"\"}}"));
        });
    }

    [Test]
    public async Task IAdminCrudHandler_ApiListPage_DefaultsToPagingTheWholeList()
    {
        IAdminCrudHandler handler = new ListedMinimalHandler("a", "b", "c");

        var page = await handler.GetApiListPageAsync(1, 1);

        Assert.Multiple(() =>
        {
            Assert.That(page.Items, Is.EqualTo(new object[] { "b" }));
            Assert.That(page.Total, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task IAdminCrudHandler_RestoreWithExpectedVersion_DefaultsToThePlainRestore()
    {
        IAdminCrudHandler handler = new MinimalHandler();

        var result = await handler.RestoreVersionAsync(Guid.NewGuid(), 3);

        Assert.That(result.ErrorMessage, Is.EqualTo("Restoring versions is not supported."));
    }

    [Test]
    public void IAdminRegistryHandler_DefaultItemContentType_IsNone()
    {
        IAdminRegistryHandler handler = new MinimalRegistryHandler();

        Assert.That(handler.ItemContentType, Is.Null);
    }

    [Test]
    public async Task IAdminRegistryHandler_DefaultGetForm_ReturnsNotFound()
    {
        IAdminRegistryHandler handler = new MinimalRegistryHandler();
        var result = await handler.GetFormAsync("test", null);

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task IAdminRegistryHandler_DefaultDisplayModeGetForm_ReturnsNotFound()
    {
        IAdminRegistryHandler handler = new MinimalRegistryHandler();
        var result = await handler.GetFormAsync("test", null, WebWayCMS.Attributes.WidgetDisplayMode.List);

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task AdminCrudModel_DefaultRestoreVersionViewModel_ReturnsNull()
    {
        var store = Substitute.For<IContentStore<ContentBlockDTO>>();
        var changeSetScope = Substitute.For<IChangeSetScope>();
        var model = new MinimalAdminCrudModel(new MinimalCrudModel(store, new ContentWriteServices(changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), store);

        Assert.Multiple(async () =>
        {
            Assert.That(model.SupportsPreview, Is.False);
            Assert.That(model.IsCultureNeutral, Is.False);
            Assert.That(model.SecondaryApiListKeys, Is.Empty);
            Assert.That(await model.GetRestoreVersionViewModelAsync(Guid.NewGuid()), Is.Null);
        });
    }

    [Test]
    public async Task IAdminCrudHandler_TryDeleteVersionAsync_Default()
    {
        IAdminCrudHandler refusing = new MinimalHandler();
        IAdminCrudHandler deleting = new DeletingMinimalHandler();

        Assert.Multiple(async () =>
        {
            Assert.That(await refusing.TryDeleteVersionAsync(Guid.NewGuid()), Is.EqualTo((false, IAdminCrudHandler.VersionNotDeletedMessage)));
            Assert.That(await deleting.TryDeleteVersionAsync(Guid.NewGuid()), Is.EqualTo((true, (string?)null)));
        });
    }

    [Test]
    public async Task AdminCrudModel_TryDeleteVersionAsync_ReportsTheOutcome()
    {
        var model = new MinimalCrudModel(Substitute.For<IContentStore<ContentBlockDTO>>(), new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));

        var deleted = await model.TryDeleteVersionAsync(Guid.NewGuid());
        model.DeleteVersionResult = false;
        var refused = await model.TryDeleteVersionAsync(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(deleted, Is.EqualTo((true, (string?)null)));
            Assert.That(refused, Is.EqualTo((false, IAdminCrudHandler.VersionNotDeletedMessage)));
        });
    }

    [Test]
    public async Task AdminCrudModel_SaveUpsert_InvalidModel_ShortCircuitsBeforeCore()
    {
        var store = Substitute.For<IContentStore<ContentBlockDTO>>();
        var changeSetScope = Substitute.For<IChangeSetScope>();
        var model = new MinimalCrudModel(store, new ContentWriteServices(changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));

        var result = await model.SaveUpsertAsync(new ContentBlockUpsertViewModel { Title = "T", Content = "" });

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("Content"));
            Assert.That(model.SaveUpsertCoreCalled, Is.False);
        });
    }
}
