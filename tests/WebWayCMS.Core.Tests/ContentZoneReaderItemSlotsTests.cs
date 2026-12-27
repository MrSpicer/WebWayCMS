using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.ContentZone;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentZoneReaderItemSlotsTests
{
    [Test]
    public async Task GetItemZoneSlotsAsync_GroupsTheZonesByWidget_OrderedByName()
    {
        var (first, second, a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var service = Substitute.For<IContentZoneService>();
        service.GetOwnedZonesForItemsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new OwnedZone { ParentItemNodeId = first, SlotName = "right", ZoneNodeId = b },
            new OwnedZone { ParentItemNodeId = second, SlotName = "Main", ZoneNodeId = c },
            new OwnedZone { ParentItemNodeId = first, SlotName = "Left", ZoneNodeId = a },
        ]);

        var slots = await new ContentZoneReader(service, Substitute.For<IWidgetRegistry>()).GetItemZoneSlotsAsync([first, second]);

        Assert.Multiple(() =>
        {
            Assert.That(slots, Has.Count.EqualTo(2));
            Assert.That(slots[first], Is.EqualTo(new PageZoneSlot[] { new("Left", a), new("right", b) }));
            Assert.That(slots[second], Is.EqualTo(new PageZoneSlot[] { new("Main", c) }));
        });
    }
}
