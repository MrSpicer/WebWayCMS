using System.Text.Json;

using NUnit.Framework;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class ContentNodeJsonTests
{
    [Test]
    public void SerializingAVersionWithItsNode_DoesNotLoopThroughTheVersionsNavigation()
    {
        var node = new ContentNode { Id = Guid.NewGuid() };
        var version = new ContentVersion { Id = Guid.NewGuid(), NodeId = node.Id, Node = node };
        node.Versions.Add(version);

        var json = JsonSerializer.Serialize(version);

        Assert.That(json, Does.Not.Contain("\"Versions\""));
    }
}
