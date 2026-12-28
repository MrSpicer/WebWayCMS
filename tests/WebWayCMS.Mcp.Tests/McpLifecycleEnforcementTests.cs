using System.Text.Json;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Mcp.Tests;

/// <summary>With a lifecycle gate, every MCP content write asks the gate's guards, not the role rule directly.</summary>
[TestFixture]
public class McpLifecycleEnforcementTests
{
    private static readonly JsonElement Fields = JsonSerializer.Deserialize<JsonElement>("{}");

    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _blocks = null!;
    private IAdminCrudHandler _items = null!;
    private IContentLifecycle _lifecycle = null!;
    private List<ContentOperation> _asked = null!;

    private static IAdminCrudHandler Handler(string contentType, Func<object> emptyModel)
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns(contentType);
        handler.SupportsVersionHistory.Returns(true);
        handler.SupportsPublishing.Returns(true);
        handler.CreateEmptyUpsertViewModel().Returns(_ => emptyModel());
        return handler;
    }

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _blocks = Handler("contentblocks", () => new FakeUpsertViewModel());
        var lists = Handler("lists", () => new FakeUpsertViewModel());
        _items = Handler("items", () => new ListedItem());
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        foreach (var handler in new[] { _blocks, lists, _items })
            _registry.GetHandler(handler.ContentType).Returns(handler);
        _registry.All.Returns([_blocks, lists, _items]);

        _asked = [];
        _lifecycle = Substitute.For<IContentLifecycle>();
        _lifecycle.AuthorizeAsync(Arg.Do<ContentOperation>(_asked.Add), Arg.Any<CancellationToken>())
            .Returns(ContentGuardDecision.Deny("No."));
    }

    // An Admin caller: the handlers' role rule would allow every call, so a refusal is the gate's.
    private ContentToolset Content() => Toolsets.Content(_registry, [_blocks], TestCaller.Admin, lifecycle: _lifecycle);

    private VersionToolset Versions() => Toolsets.Versions(_registry, TestCaller.Admin, _lifecycle);

    private ChildContentToolset Children() => Toolsets.Children(_registry, new ContentRelationRegistry(new WriteRegistryOver(_registry)), TestCaller.Admin, _lifecycle);

    private static void AssertDenied(Func<Task> call, string fragment)
        => Assert.That(call, Throws.TypeOf<McpException>().With.Message.Contains(fragment));

    [Test]
    public void ContentTools_Denied_AreRefused_ForTheirAction()
    {
        var id = Guid.NewGuid();

        AssertDenied(() => Content().CreateContent("contentblocks", Fields), "permission to change");
        AssertDenied(() => Content().UpdateContent("contentblocks", id, Fields), "permission to change");
        AssertDenied(() => Content().DeleteContent("contentblocks", id), "permission to change");
        AssertDenied(() => Content().PublishContent("contentblocks", id), "permission to publish");
        AssertDenied(() => Content().UnpublishContent("contentblocks", id), "permission to publish");

        Assert.That(_asked, Is.EqualTo(new[]
        {
            new ContentOperation(ContentLifecycleAction.Save, "contentblocks"),
            new ContentOperation(ContentLifecycleAction.Save, "contentblocks", id),
            new ContentOperation(ContentLifecycleAction.Delete, "contentblocks", id),
            new ContentOperation(ContentLifecycleAction.Publish, "contentblocks", id),
            new ContentOperation(ContentLifecycleAction.Unpublish, "contentblocks", id)
        }));
    }

    [Test]
    public void VersionTools_Denied_AreRefused()
    {
        AssertDenied(() => Versions().RestoreVersion("contentblocks", Guid.NewGuid()), "permission to change");
        AssertDenied(() => Versions().DeleteVersion("contentblocks", Guid.NewGuid()), "permission to change");

        Assert.That(_asked.Select(o => o.Action), Is.EqualTo(new[]
        {
            ContentLifecycleAction.Restore, ContentLifecycleAction.DeleteVersion
        }));
    }

    [Test]
    public void ChildTools_Denied_AreRefused_ForTheChildType()
    {
        var parent = Guid.NewGuid();
        var child = Guid.NewGuid();

        AssertDenied(() => Children().CreateChild("lists", parent, "items", Fields), "permission to change");
        AssertDenied(() => Children().UpdateChild("items", child, Fields), "permission to change");
        AssertDenied(() => Children().DeleteChild("items", child), "permission to change");
        AssertDenied(() => Children().ReorderChildren("lists", parent, "items", [child]), "permission to change");
        AssertDenied(() => Children().MoveChild("lists", parent, "items", child), "permission to change");
        AssertDenied(() => Children().RestoreChildVersion("items", Guid.NewGuid()), "permission to change");
        AssertDenied(() => Children().DeleteChildVersion("items", Guid.NewGuid()), "permission to change");

        Assert.That(_asked, Is.EqualTo(new[]
        {
            new ContentOperation(ContentLifecycleAction.Save, "items"),
            new ContentOperation(ContentLifecycleAction.Save, "items", child),
            new ContentOperation(ContentLifecycleAction.Delete, "items", child),
            new ContentOperation(ContentLifecycleAction.Reorder, "items", parent),
            new ContentOperation(ContentLifecycleAction.Move, "items", child),
            new ContentOperation(ContentLifecycleAction.Restore, "items"),
            new ContentOperation(ContentLifecycleAction.DeleteVersion, "items")
        }));
    }

    [Test]
    public async Task Allowed_TheToolRuns()
    {
        _lifecycle.AuthorizeAsync(Arg.Any<ContentOperation>(), Arg.Any<CancellationToken>()).Returns(ContentGuardDecision.Allow);
        _blocks.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        var result = await Content().PublishContent("contentblocks", Guid.NewGuid());

        Assert.That(result.Success, Is.True);
    }
}
