using System.Security.Claims;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;
using NUnit.Framework.Constraints;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Mcp.Tests;

/// <summary>The read tools answer only for items the caller may view, and leave out the fields they may not.</summary>
[TestFixture]
public class McpReadPermissionTests
{
    private static readonly Guid Visible = Guid.NewGuid();
    private static readonly Guid Unseen = Guid.NewGuid();
    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _handler = null!;
    private IItemPermissions _items = null!;
    private IContentFieldAccess _fields = null!;
    private IPermissionService _permissions = null!;

    [SetUp]
    public void SetUp()
    {
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.ContentType.Returns("contentblocks");
        _handler.IsContentType.Returns(true);
        _handler.SupportsVersionHistory.Returns(true);
        _handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(_ => new FakeUpsertViewModel { Title = "T", Body = "secret" });
        _handler.GetRestoreVersionViewModelAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(_ => new FakeUpsertViewModel { Title = "T", Body = "secret" });
        _handler.GetVersionHistoryViewModelAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => new VersionHistoryViewModel());
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _registry.GetHandler("contentblocks").Returns(_handler);
        _registry.All.Returns([_handler]);
        _items = Substitute.For<IItemPermissions>();
        _items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Visible, null, Arg.Any<CancellationToken>()).Returns(true);
        _items.AllowsVersionAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Visible, Arg.Any<CancellationToken>()).Returns(true);
        _items.NodeOfVersionAsync(Visible, Arg.Any<CancellationToken>()).Returns(Visible);
        _fields = Substitute.For<IContentFieldAccess>();
        _fields.ForFormAsync("contentblocks", Visible, typeof(FakeUpsertViewModel), Arg.Any<CancellationToken>())
            .Returns(new ContentFormFieldAccess(["Body"], []));
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.NoRule));
    }

    private ContentToolset Content() => new(_registry, [_handler], TestCaller.Editor, items: _items, fields: _fields, permissions: _permissions);

    private VersionToolset Versions() => new(_registry, TestCaller.Editor, items: _items, fields: _fields);

    private ChildContentToolset Children()
        => new(_registry, new ContentRelationRegistry(new WriteRegistryOver(_registry)), TestCaller.Editor, items: _items, fields: _fields);

    private static IResolveConstraint NotFound => Throws.TypeOf<McpException>();

    [Test]
    public async Task ItemReads_HideTheFieldsTheCallerMayNotView()
    {
        var content = (FakeUpsertViewModel)await Content().GetContent("contentblocks", Visible);
        var version = (FakeUpsertViewModel)await Versions().GetVersion("contentblocks", Visible);
        var child = (FakeUpsertViewModel)await Children().GetChild("contentblocks", Visible);
        var childVersion = (FakeUpsertViewModel)await Children().GetChildVersion("contentblocks", Visible);

        Assert.Multiple(() =>
        {
            foreach (var form in new[] { content, version, child, childVersion })
                Assert.That((form.Title, form.Body), Is.EqualTo(("T", (string)null!)));
        });
    }

    [Test]
    public void ItemReads_OfAnItemTheCallerMayNotView_AreNotFound()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => Content().GetContent("contentblocks", Unseen), NotFound);
            Assert.That(() => Content().GetContentState("contentblocks", Unseen), NotFound);
            Assert.That(() => Versions().ListVersions("contentblocks", Unseen), NotFound);
            Assert.That(() => Versions().GetVersion("contentblocks", Unseen), NotFound);
            Assert.That(() => Children().GetChild("contentblocks", Unseen), NotFound);
            Assert.That(() => Children().GetChildVersion("contentblocks", Unseen), NotFound);
            Assert.That(() => Children().ListChildVersions("contentblocks", Unseen), NotFound);
        });
        _handler.DidNotReceiveWithAnyArgs().GetUpsertViewModelAsync(default, default!, default);
        _handler.DidNotReceiveWithAnyArgs().GetRestoreVersionViewModelAsync(default, default);
        _handler.DidNotReceiveWithAnyArgs().GetVersionHistoryViewModelAsync(default, default);
    }

    [Test]
    public void ATypeThatIsNotContent_NeedsViewOnTheType()
    {
        _handler.IsContentType.Returns(false);

        Assert.Multiple(() =>
        {
            Assert.That(() => Content().ListContent("contentblocks"),
                Throws.TypeOf<McpException>().With.Message.EqualTo("This action requires the 'content.view' permission on 'contentblocks'."));
            Assert.That(() => Content().GetContent("contentblocks", Visible), Throws.TypeOf<McpException>());
        });
        _handler.DidNotReceiveWithAnyArgs().GetApiListPageAsync(default, default, default);
    }

    [Test]
    public async Task ATypeThatIsNotContent_ViewAllowed_IsReadWhole()
    {
        _handler.IsContentType.Returns(false);
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));

        var form = (FakeUpsertViewModel)await Content().GetContent("contentblocks", Unseen);

        Assert.That(form.Body, Is.EqualTo("secret"));
        await _items.DidNotReceiveWithAnyArgs().AllowsAsync(default, default!, default, default, default);
    }
}
