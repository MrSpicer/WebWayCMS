using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Models.PageHistory;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class PageHistoryToolsetRoleTests
{
    private static void AssertDenied(Func<Task> call, string expectedFragment) =>
        Assert.That(call, Throws.TypeOf<McpException>().With.Message.Contains(expectedFragment));

    [Test]
    public void PageHistoryWrites_RequireAdmin()
    {
        var model = Substitute.For<IPageHistoryModel>();
        var tools = new PageHistoryToolset(model, TestCaller.Editor);

        Assert.Multiple(() =>
        {
            AssertDenied(() => tools.RevertPageToEntry(Guid.NewGuid(), Guid.NewGuid(), "token"), "requires the Admin role");
            AssertDenied(() => tools.DeletePageHistoryEntry(Guid.NewGuid(), Guid.NewGuid()), "requires the Admin role");
        });
        model.DidNotReceiveWithAnyArgs().RevertAsync(default, default, default!, default);
        model.DidNotReceiveWithAnyArgs().DeleteAsync(default, default, default);
    }

    [Test]
    public void Constructor_NullCaller_Throws()
        => Assert.That(() => new PageHistoryToolset(Substitute.For<IPageHistoryModel>(), null!), Throws.ArgumentNullException);
}
