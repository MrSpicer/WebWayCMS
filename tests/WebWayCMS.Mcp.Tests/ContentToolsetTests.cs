using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Relations;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class ContentToolsetTests
{
    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _handler = null!;
    private ContentToolset _tools = null!;

    private static JsonElement Json(string raw) => JsonSerializer.Deserialize<JsonElement>(raw);

    private static T Prop<T>(object o, string name) => (T)o.GetType().GetProperty(name)!.GetValue(o)!;

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.ContentType.Returns("contentblocks");
        _handler.DisplayName.Returns("Content Block");
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _registry.GetHandler("contentblocks").Returns(_handler);
        _tools = Toolsets.Content(_registry, new[] { _handler }, TestCaller.Admin, lifecycle: new RoleGate(() => TestCaller.Admin.User));
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentToolset(null!, TestCaller.Admin), Throws.ArgumentNullException);
            Assert.That(() => new ContentToolset(Substitute.For<WebWayCMS.Services.ContentOperations.IContentOperations>(), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void ListContentTypes_ProjectsHandlerMetadata()
    {
        // A child type placed under contentblocks by a containment (twice: listed once).
        var child = Substitute.For<IAdminCrudHandler>();
        child.ContentType.Returns("notes");
        child.CreateEmptyUpsertViewModel().Returns(_ => new ContainedNote());
        _handler.CreateEmptyUpsertViewModel().Returns(_ => new FakeUpsertViewModel());
        _registry.All.Returns([_handler, child]);
        _tools = Toolsets.Content(_registry, new[] { _handler }, TestCaller.Admin, new ContentRelationRegistry(new WriteRegistryOver(_registry)), lifecycle: new RoleGate(() => TestCaller.Admin.User));
        _handler.RegistryHandler.Returns(Substitute.For<IAdminRegistryHandler>());
        _handler.SupportsVersionHistory.Returns(true);
        _handler.SupportsPublishing.Returns(true);
        _handler.SecondaryApiListKeys.Returns(new[] { "articlelists" });

        var info = _tools.ListContentTypes().Single();

        Assert.Multiple(() =>
        {
            Assert.That(info.ContentType, Is.EqualTo("contentblocks"));
            Assert.That(info.DisplayName, Is.EqualTo("Content Block"));
            Assert.That(info.SupportsVersionHistory, Is.True);
            Assert.That(info.SupportsPublishing, Is.True);
            Assert.That(info.ChildTypes, Is.EqualTo(new[] { "notes" }));
            Assert.That(info.HasRegistry, Is.True);
            Assert.That(info.SecondaryApiListKeys, Is.EqualTo(new[] { "articlelists" }));
        });
    }

    [Test]
    public void ListContentTypes_WithoutChildOrRegistry_FlagsAreFalse()
    {
        _handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);

        var info = _tools.ListContentTypes().Single();

        Assert.Multiple(() =>
        {
            Assert.That(info.SupportsVersionHistory, Is.False);
            Assert.That(info.SupportsPublishing, Is.False);
            Assert.That(info.ChildTypes, Is.Empty);
            Assert.That(info.HasRegistry, Is.False);
        });
    }

    [Test]
    public async Task DescribeContentType_ReturnsFieldContract()
    {
        _handler.CreateEmptyUpsertViewModel().Returns(new FakeUpsertViewModel());

        var description = await _tools.DescribeContentType("contentblocks");

        Assert.Multiple(() =>
        {
            Assert.That(description.ContentType, Is.EqualTo("contentblocks"));
            Assert.That(description.DisplayName, Is.EqualTo("Content Block"));
            Assert.That(description.Fields.Select(f => f.Name), Does.Contain("title"));
        });
    }

    [Test]
    public void DescribeContentType_UnknownType_Throws() =>
        Assert.That(() => _tools.DescribeContentType("nope"), Throws.TypeOf<McpException>());

    [Test]
    public async Task ListContent_ReturnsHandlerApiListPage()
    {
        var page = new ContentPage<object>([new { id = Guid.NewGuid(), title = "x" }], 7, 5, 1);
        _handler.GetApiListPageAsync(5, 1, Arg.Any<CancellationToken>()).Returns(page);

        Assert.That(await _tools.ListContent("contentblocks", skip: 5, take: 1), Is.SameAs(page));
    }

    [Test]
    public async Task ListContent_Defaults_AskForTheFirstPage()
    {
        var page = new ContentPage<object>([], 0, 0, ContentPaging.DefaultTake);
        _handler.GetApiListPageAsync(0, ContentPaging.DefaultTake, Arg.Any<CancellationToken>()).Returns(page);

        Assert.That(await _tools.ListContent("contentblocks"), Is.SameAs(page));
    }

    [Test]
    public async Task ListSecondaryContent_WhenValidKey_ReturnsOnePageOfTheSecondaryList()
    {
        _handler.SecondaryApiListKeys.Returns(new[] { "articlelists" });
        var items = new object[] { new { id = Guid.NewGuid(), title = "a" }, new { id = Guid.NewGuid(), title = "b" }, new { id = Guid.NewGuid(), title = "c" } };
        _handler.GetSecondaryApiListAsync("articlelists", Arg.Any<CancellationToken>()).Returns(items);

        var page = await _tools.ListSecondaryContent("contentblocks", "articlelists", skip: 1, take: 1);

        Assert.That(page.Items, Is.EqualTo(new[] { items[1] }));
        Assert.That(page.Total, Is.EqualTo(3));
        Assert.That(page.Skip, Is.EqualTo(1));
        Assert.That(page.Take, Is.EqualTo(1));
    }

    [Test]
    public void ListSecondaryContent_WhenUnknownKey_Throws()
    {
        _handler.SecondaryApiListKeys.Returns(new[] { "articlelists" });

        Assert.That(async () => await _tools.ListSecondaryContent("contentblocks", "other"),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public void ListSecondaryContent_WhenTypeHasNoSecondaryLists_ThrowsWithClearMessage()
    {
        _handler.SecondaryApiListKeys.Returns(Array.Empty<string>());

        Assert.That(async () => await _tools.ListSecondaryContent("contentblocks", "anything"),
            Throws.TypeOf<McpException>().With.Message.Contains("exposes no secondary lists"));
    }

    [Test]
    public async Task GetContent_WhenFound_ReturnsViewModel()
    {
        var vm = new FakeUpsertViewModel { Title = "hi" };
        _handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(vm);

        Assert.That(await _tools.GetContent("contentblocks", Guid.NewGuid()), Is.SameAs(vm));
    }

    [Test]
    public void GetContent_WhenMissing_Throws()
    {
        _handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns((object?)null);

        Assert.That(async () => await _tools.GetContent("contentblocks", Guid.NewGuid()),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public async Task CreateContent_MergesFieldsAndSaves()
    {
        _handler.CreateEmptyUpsertViewModel().Returns(new FakeUpsertViewModel());
        FakeUpsertViewModel? saved = null;
        _handler.SaveUpsertAsync(Arg.Do<object>(o => saved = (FakeUpsertViewModel)o), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));

        var result = await _tools.CreateContent("contentblocks", Json("{\"title\":\"New\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(saved!.Title, Is.EqualTo("New"));
        });
    }

    [Test]
    public void CreateContent_UnknownField_ThrowsAndDoesNotSave()
    {
        _handler.CreateEmptyUpsertViewModel().Returns(new FakeUpsertViewModel());

        Assert.That(async () => await _tools.CreateContent("contentblocks", Json("{\"tilte\":\"New\"}")),
            Throws.TypeOf<McpException>().With.Message.Contains("Unknown field 'tilte'"));
        _ = _handler.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UpdateContent_WhenFound_MergesOntoExistingAndSaves()
    {
        _handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(new FakeUpsertViewModel { Title = "old", Body = "keep" });
        FakeUpsertViewModel? saved = null;
        _handler.SaveUpsertAsync(Arg.Do<object>(o => saved = (FakeUpsertViewModel)o), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));

        await _tools.UpdateContent("contentblocks", Guid.NewGuid(), Json("{\"title\":\"changed\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(saved!.Title, Is.EqualTo("changed"));
            Assert.That(saved.Body, Is.EqualTo("keep"));
        });
    }

    [Test]
    public void UpdateContent_WhenMissing_Throws()
    {
        _handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns((object?)null);

        Assert.That(async () => await _tools.UpdateContent("contentblocks", Guid.NewGuid(), Json("{}")),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public async Task DeleteContent_ReturnsHandlerResult()
    {
        _handler.TryDeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((true, (string?)null, 0));

        Assert.That((await _tools.DeleteContent("contentblocks", Guid.NewGuid())).Deleted, Is.True);
    }

    [Test]
    public async Task PublishContent_WhenSupported_ReturnsResult()
    {
        _handler.SupportsPublishing.Returns(true);
        _handler.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        Assert.That((await _tools.PublishContent("contentblocks", Guid.NewGuid())).Success, Is.True);
    }

    [Test]
    public void PublishContent_WhenUnsupported_Throws()
    {
        _handler.SupportsPublishing.Returns(false);

        Assert.That(async () => await _tools.PublishContent("contentblocks", Guid.NewGuid()),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public async Task UnpublishContent_WhenSupported_ReturnsResult()
    {
        _handler.SupportsPublishing.Returns(true);
        _handler.UnpublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        Assert.That((await _tools.UnpublishContent("contentblocks", Guid.NewGuid())).Success, Is.True);
    }

    [Test]
    public void UnpublishContent_WhenUnsupported_Throws()
    {
        _handler.SupportsPublishing.Returns(false);

        Assert.That(async () => await _tools.UnpublishContent("contentblocks", Guid.NewGuid()),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public void GetContentState_WhenMissing_Throws()
    {
        _handler.GetVersionHistoryViewModelAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((VersionHistoryViewModel?)null);

        Assert.That(async () => await _tools.GetContentState("contentblocks", Guid.NewGuid()),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public async Task GetContentState_ReturnsDraftAndPublishedSummary()
    {
        var nodeId = Guid.NewGuid();
        _handler.GetVersionHistoryViewModelAsync(nodeId, Arg.Any<CancellationToken>()).Returns(
            new VersionHistoryViewModel
            {
                Versions = new List<VersionItemViewModel>
                {
                    new VersionItemViewModel { State = ContentVersionState.Published, IsPublished = true, IsLatest = false, Version = 3 },
                    new VersionItemViewModel { State = ContentVersionState.Draft, IsPublished = false, IsLatest = true, Version = 4 }
                }
            },
            new VersionHistoryViewModel
            {
                Versions = new List<VersionItemViewModel>
                {
                    new VersionItemViewModel { State = ContentVersionState.Draft, IsPublished = false, IsLatest = false, Version = 2 }
                }
            });

        var published = await _tools.GetContentState("contentblocks", nodeId);
        Assert.Multiple(() =>
        {
            Assert.That(Prop<bool>(published, "isPublished"), Is.True);
            Assert.That(Prop<bool>(published, "hasDraft"), Is.True);
            Assert.That(Prop<int?>(published, "currentVersionNumber"), Is.EqualTo(4));
        });

        var draftOnly = await _tools.GetContentState("contentblocks", nodeId);
        Assert.Multiple(() =>
        {
            Assert.That(Prop<bool>(draftOnly, "isPublished"), Is.False);
            Assert.That(Prop<bool>(draftOnly, "hasDraft"), Is.False);
            Assert.That(Prop<int?>(draftOnly, "currentVersionNumber"), Is.Null);
        });
    }

    [Test]
    public async Task ListRegistry_WhenPresent_ReturnsUnwrappedValue()
    {
        var registryHandler = Substitute.For<IAdminRegistryHandler>();
        registryHandler.GetAllAsync(Arg.Any<CancellationToken>()).Returns(new JsonResult(new[] { "controller" }));
        _handler.RegistryHandler.Returns(registryHandler);

        Assert.That(await _tools.ListRegistry("contentblocks"), Is.EqualTo(new[] { "controller" }));
    }

    [Test]
    public void ListRegistry_WhenAbsent_Throws()
    {
        _handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);

        Assert.That(async () => await _tools.ListRegistry("contentblocks"), Throws.TypeOf<McpException>());
    }

    [Test]
    public async Task GetRegistryProperties_WhenPresent_ReturnsUnwrappedValue()
    {
        var registryHandler = Substitute.For<IAdminRegistryHandler>();
        registryHandler.GetPropertiesAsync("Home", Arg.Any<CancellationToken>()).Returns(new JsonResult("props"));
        _handler.RegistryHandler.Returns(registryHandler);

        Assert.That(await _tools.GetRegistryProperties("contentblocks", "Home"), Is.EqualTo("props"));
    }

    [Test]
    public void GetRegistryProperties_WhenAbsent_Throws()
    {
        _handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);

        Assert.That(async () => await _tools.GetRegistryProperties("contentblocks", "Home"), Throws.TypeOf<McpException>());
    }

    [Test]
    public async Task UpdateContent_InANewVariant_StartsFromTheDefaultDraft()
    {
        var scope = new ContentVariantScope();
        _handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current == ContentVariant.Default
                ? new FakeUpsertViewModel { Title = "default", Body = "keep" }
                : null);
        FakeUpsertViewModel? saved = null;
        _handler.SaveUpsertAsync(Arg.Do<object>(o => saved = (FakeUpsertViewModel)o), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));
        var tools = Toolsets.Content(_registry, new[] { _handler }, TestCaller.Admin, variantScope: scope, lifecycle: new RoleGate(() => TestCaller.Admin.User));

        await tools.UpdateContent("contentblocks", Guid.NewGuid(), Json("{\"title\":\"traduit\"}"), culture: "fr-ca");

        Assert.Multiple(() =>
        {
            Assert.That(saved!.Title, Is.EqualTo("traduit"));
            Assert.That(saved.Body, Is.EqualTo("keep"));
        });
    }

    [Test]
    public async Task DeleteContent_WithACulture_DeletesOnlyThatVariant()
    {
        var id = Guid.NewGuid();
        _handler.DeleteVariantAsync(id, "fr-ca", string.Empty, Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));

        var result = await _tools.DeleteContent("contentblocks", id, culture: "fr-ca");

        Assert.Multiple(async () =>
        {
            Assert.That(result.Deleted, Is.True);
            await _handler.Received(1).DeleteVariantAsync(id, "fr-ca", string.Empty, Arg.Any<CancellationToken>());
            await _handler.DidNotReceive().TryDeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task DeleteContent_WithACulture_OnAHandlerThatRemoves_RemovesTheItemInThatVariant()
    {
        var id = Guid.NewGuid();
        _handler.DeleteRemovesItem.Returns(true);
        _handler.TryDeleteAsync(id, Arg.Any<CancellationToken>()).Returns((true, (string?)null, 0));

        var result = await _tools.DeleteContent("contentblocks", id, culture: "fr-ca");

        Assert.Multiple(async () =>
        {
            Assert.That(result.Deleted, Is.True);
            await _handler.Received(1).TryDeleteAsync(id, Arg.Any<CancellationToken>());
            await _handler.DidNotReceiveWithAnyArgs().DeleteVariantAsync(default, default!, default!, default);
        });
    }
}
