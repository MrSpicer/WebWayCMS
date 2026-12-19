using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Core.Tests.Editing;

[TestFixture]
public class EditingBeatRequestTests
{
    private static EditingBeatRequest Valid() => new()
    {
        SessionId = Guid.NewGuid(),
        ContentType = "pages",
        NodeId = Guid.NewGuid(),
        Screen = EditorScreen.PageZones,
        Cursor = 0
    };

    [Test]
    public void IsValid_Complete_True() => Assert.That(Valid().IsValid(), Is.True);

    private static IEnumerable<TestCaseData> InvalidCases()
    {
        yield return new TestCaseData(Valid() with { SessionId = Guid.Empty }).SetName("No session");
        yield return new TestCaseData(Valid() with { NodeId = Guid.Empty }).SetName("No node");
        yield return new TestCaseData(Valid() with { ContentType = " " }).SetName("Blank type");
        yield return new TestCaseData(Valid() with { ContentType = new string('x', 65) }).SetName("Long type");
        yield return new TestCaseData(Valid() with { Screen = (EditorScreen)42 }).SetName("Unknown screen");
        yield return new TestCaseData(Valid() with { Cursor = -1 }).SetName("Negative cursor");
    }

    [TestCaseSource(nameof(InvalidCases))]
    public void IsValid_Incomplete_False(EditingBeatRequest request) => Assert.That(request.IsValid(), Is.False);

    [Test]
    public void Screen_DeserializesFromName()
    {
        var request = System.Text.Json.JsonSerializer.Deserialize<EditingBeatRequest>(
            "{\"Screen\":\"Zone\"}");
        Assert.That(request!.Screen, Is.EqualTo(EditorScreen.Zone));
    }
}
