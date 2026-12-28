using System.Security.Claims;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Mcp;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class EditingToolsetTests
{
    private IEditingAwarenessModel _editing = null!;
    private IMcpCaller _caller = null!;
    private IPermissionService _permissions = null!;
    private EditingToolset _toolset = null!;

    [SetUp]
    public void SetUp()
    {
        _editing = Substitute.For<IEditingAwarenessModel>();
        _editing.Enabled.Returns(true);
        _caller = Substitute.For<IMcpCaller>();
        _caller.User.Returns(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Test")));
        _permissions = Substitute.For<IPermissionService>();
        Allow(true);
        _toolset = new EditingToolset(_editing, _caller, _permissions);
    }

    private void Allow(bool allowed)
        => _permissions.CheckAsync(Arg.Any<PermissionSubject>(), new PermissionRequest(KernelPermissions.UseAdmin), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(allowed, PermissionDecisionReason.Rule));

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new EditingToolset(null!, _caller, _permissions), Throws.ArgumentNullException);
            Assert.That(() => new EditingToolset(_editing, null!, _permissions), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ListActiveEditors_NeedsTheAdminPermission()
    {
        Allow(false);

        Assert.That(() => _toolset.ListActiveEditors(),
            Throws.TypeOf<McpException>().With.Message.Contain(KernelPermissions.UseAdmin));
        Assert.That(() => new EditingToolset(_editing, _caller).ListActiveEditors(), Throws.TypeOf<McpException>());
        await _editing.DidNotReceiveWithAnyArgs().ListActiveAsync(default);
    }

    [Test]
    public async Task ListActiveEditors_Disabled_Empty()
    {
        _editing.Enabled.Returns(false);

        Assert.That(await _toolset.ListActiveEditors(Guid.NewGuid()), Is.Empty);
        await _editing.DidNotReceiveWithAnyArgs().ListActiveAsync(default);
    }

    [Test]
    public async Task ListActiveEditors_PassesTheItem_EmptyIdMeansEvery()
    {
        var node = Guid.NewGuid();
        var session = new EditingSession("u", "Jane", "pages", node, null, "PageZones", DateTime.UtcNow, DateTime.UtcNow);
        _editing.ListActiveAsync(node, Arg.Any<CancellationToken>()).Returns(new[] { session });
        _editing.ListActiveAsync(null, Arg.Any<CancellationToken>()).Returns(Array.Empty<EditingSession>());

        var one = await _toolset.ListActiveEditors(node);
        var emptyId = await _toolset.ListActiveEditors(Guid.Empty);
        var every = await _toolset.ListActiveEditors();

        Assert.Multiple(() =>
        {
            Assert.That(one, Is.EqualTo(new[] { session }));
            Assert.That(emptyId, Is.Empty);
            Assert.That(every, Is.Empty);
        });
        await _editing.Received(2).ListActiveAsync(null, Arg.Any<CancellationToken>());
    }
}
