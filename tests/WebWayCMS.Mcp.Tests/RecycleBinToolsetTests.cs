using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class RecycleBinToolsetTests
{
    private IRecycleBinService _bin = null!;
    private IPermissionService _permissions = null!;
    private RecycleBinToolset _tools = null!;
    private readonly Guid _entry = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _bin = Substitute.For<IRecycleBinService>();
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));
        _tools = new RecycleBinToolset(_bin, TestCaller.Admin, _permissions);
    }

    [Test]
    public void Constructor_Nulls_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new RecycleBinToolset(null!, TestCaller.Admin), Throws.ArgumentNullException);
            Assert.That(() => new RecycleBinToolset(_bin, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ListDeletedContent_PagesTheBin_ClampingSkipAndTake()
    {
        var entry = new RecycleBinEntryDTO { Id = _entry, NodeId = Guid.NewGuid(), ContentTypeKey = "pages", Title = "About", Culture = "fr", DeletedUtc = DateTime.UnixEpoch };
        entry.Members.Add(new RecycleBinEntryNodeDTO { EntryId = _entry, NodeId = entry.NodeId });
        entry.Members.Add(new RecycleBinEntryNodeDTO { EntryId = _entry, NodeId = Guid.NewGuid() });
        var bare = new RecycleBinEntryDTO { Id = Guid.NewGuid(), ContentTypeKey = "faqs", Title = "Q" };
        _bin.ListAsync(Arg.Any<RecycleBinListQuery>(), Arg.Any<CancellationToken>()).Returns(new RecycleBinPage([entry, bare], 7));

        var page = await _tools.ListDeletedContent("pages", -4, 900);
        await _tools.ListDeletedContent(" ", 3, 0);

        Assert.Multiple(async () =>
        {
            Assert.That((page.Total, page.Skip, page.Take), Is.EqualTo((7, 0, RecycleBinToolset.MaxTake)));
            Assert.That(page.Items[0], Is.EqualTo(new McpRecycleBinEntry(_entry, entry.NodeId, "pages", "About", "fr", null, DateTime.UnixEpoch, null, 2)));
            Assert.That(page.Items[1].ItemCount, Is.EqualTo(1));
            await _bin.Received(1).ListAsync(new RecycleBinListQuery("pages", 0, RecycleBinToolset.MaxTake), Arg.Any<CancellationToken>());
            await _bin.Received(1).ListAsync(new RecycleBinListQuery(null, 3, 1), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task RestoreDeletedContent_Restores_UnderTheChosenParentOrTheTopLevel()
    {
        var node = Guid.NewGuid();
        var parent = Guid.NewGuid();
        _bin.RestoreAsync(Arg.Any<Guid>(), Arg.Any<RestoredParent?>(), Arg.Any<CancellationToken>())
            .Returns(new RecycleBinRestoreResult(true, Notice: "renamed", NodeId: node), new RecycleBinRestoreResult(true));

        var first = await _tools.RestoreDeletedContent(_entry, parent);
        var second = await _tools.RestoreDeletedContent(_entry, toTopLevel: true);
        await _tools.RestoreDeletedContent(_entry);

        Assert.Multiple(async () =>
        {
            Assert.That(first, Is.EqualTo(new McpRestoreDeletedResult(node, "renamed")));
            Assert.That(second, Is.EqualTo(new McpRestoreDeletedResult(Guid.Empty, null)));
            await _bin.Received(1).RestoreAsync(_entry, new RestoredParent(parent), Arg.Any<CancellationToken>());
            await _bin.Received(1).RestoreAsync(_entry, new RestoredParent(null), Arg.Any<CancellationToken>());
            await _bin.Received(1).RestoreAsync(_entry, null, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public void RestoreDeletedContent_Refused_OrNeedingAParent_Throws()
    {
        _bin.RestoreAsync(Arg.Any<Guid>(), Arg.Any<RestoredParent?>(), Arg.Any<CancellationToken>()).Returns(
            new RecycleBinRestoreResult(false, RecycleBinStore.ParentGoneMessage, NeedsParent: true),
            new RecycleBinRestoreResult(false, "no"),
            new RecycleBinRestoreResult(false));

        Assert.Multiple(() =>
        {
            Assert.That(() => _tools.RestoreDeletedContent(_entry), Throws.InstanceOf<McpException>().With.Message.Contains("newParentId"));
            Assert.That(() => _tools.RestoreDeletedContent(_entry), Throws.InstanceOf<McpException>().With.Message.EqualTo("no"));
            Assert.That(() => _tools.RestoreDeletedContent(_entry), Throws.InstanceOf<McpException>().With.Message.EqualTo("It could not be restored."));
        });
    }

    [Test]
    public async Task PurgeDeletedContent_DeletesForGood_OrSaysWhyNot()
    {
        _bin.PurgeAsync(_entry, Arg.Any<CancellationToken>()).Returns((true, (string?)null), (false, "not allowed"), (false, (string?)null));

        Assert.Multiple(async () =>
        {
            Assert.That(await _tools.PurgeDeletedContent(_entry), Is.EqualTo(new McpDeleteResult(true)));
            Assert.That(() => _tools.PurgeDeletedContent(_entry), Throws.InstanceOf<McpException>().With.Message.EqualTo("not allowed"));
            Assert.That(() => _tools.PurgeDeletedContent(_entry), Throws.InstanceOf<McpException>().With.Message.EqualTo(RecycleBinStore.PurgeFailedMessage));
        });
    }

    [Test]
    public async Task EmptyRecycleBin_NeedsThePermission()
    {
        _bin.EmptyAsync(null, Arg.Any<CancellationToken>()).Returns((3, 1));

        var result = await _tools.EmptyRecycleBin();
        var refused = new RecycleBinToolset(_bin, TestCaller.Admin);

        Assert.Multiple(async () =>
        {
            Assert.That(result, Is.EqualTo(new McpEmptyRecycleBinResult(3, 1)));
            await _permissions.Received(1).CheckAsync(Arg.Any<PermissionSubject>(),
                Arg.Is<PermissionRequest>(r => r.Permission == KernelPermissions.EmptyRecycleBin), Arg.Any<CancellationToken>());
            Assert.That(() => refused.EmptyRecycleBin(), Throws.InstanceOf<McpException>());
        });
    }
}
