using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Models.PageHistory;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class PageHistoryToolsetRoleTests
{
    private static void AssertDenied(Func<Task> call, string expectedFragment) =>
        Assert.That(call, Throws.TypeOf<McpException>().With.Message.Contains(expectedFragment));

    [Test]
    public void PageHistoryTools_RequireRestoreOnThePage()
    {
        var model = Substitute.For<IPageHistoryModel>();
        var page = Guid.NewGuid();
        var items = Substitute.For<IItemPermissions>();
        items.AllowsAsync(TestCaller.Editor.User, ContentPermissions.Restore, page, null, Arg.Any<CancellationToken>()).Returns(false);
        var tools = new PageHistoryToolset(model, TestCaller.Editor, items: items);
        var withoutRules = new PageHistoryToolset(model, TestCaller.Admin);

        Assert.Multiple(() =>
        {
            AssertDenied(() => tools.ListPageHistory(page), "'content.restore' permission");
            AssertDenied(() => tools.GetPageHistoryEntry(page, Guid.NewGuid()), "'content.restore' permission");
            AssertDenied(() => tools.RevertPageToEntry(page, Guid.NewGuid(), "token"), "'content.restore' permission");
            AssertDenied(() => tools.DeletePageHistoryEntry(page, Guid.NewGuid()), "'content.restore' permission");
            AssertDenied(() => withoutRules.ListPageHistory(page), "'content.restore' permission");
        });
        model.DidNotReceiveWithAnyArgs().GetIndexAsync(default, default, default, default);
        model.DidNotReceiveWithAnyArgs().GetEntryAsync(default, default, default);
        model.DidNotReceiveWithAnyArgs().RevertAsync(default, default, default!, default);
        model.DidNotReceiveWithAnyArgs().DeleteAsync(default, default, default);
    }

    [Test]
    public void Constructor_NullCaller_Throws()
        => Assert.That(() => new PageHistoryToolset(Substitute.For<IPageHistoryModel>(), null!), Throws.ArgumentNullException);
}
