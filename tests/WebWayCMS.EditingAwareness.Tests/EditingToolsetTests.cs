using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Mcp;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class EditingToolsetTests
{
    private IEditingAwarenessModel _editing = null!;
    private EditingToolset _toolset = null!;

    [SetUp]
    public void SetUp()
    {
        _editing = Substitute.For<IEditingAwarenessModel>();
        _editing.Enabled.Returns(true);
        _toolset = new EditingToolset(_editing);
    }

    [Test]
    public void Constructor_NullModel_Throws() =>
        Assert.That(() => new EditingToolset(null!), Throws.ArgumentNullException);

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
