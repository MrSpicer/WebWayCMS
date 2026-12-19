using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Scheduling;

namespace WebWayCMS.Core.Tests.Scheduling;

[TestFixture]
public class ContentScheduleLookupTests
{
    [Test]
    public void Ctor_NullStore_Throws()
        => Assert.That(() => new ContentScheduleLookup(null!), Throws.ArgumentNullException);

    [Test]
    public async Task GetAsync_ReadsThePendingSchedulesOnce_AndAnswersPerNode()
    {
        var scheduled = Guid.NewGuid();
        var schedule = new ContentSchedule(DateTime.UtcNow.AddHours(1), null);
        var store = Substitute.For<IContentScheduleStore>();
        store.GetPendingAsync(Arg.Any<DateTime>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContentSchedule> { [scheduled] = schedule });
        var lookup = new ContentScheduleLookup(store);

        var found = await lookup.GetAsync(scheduled);
        var missing = await lookup.GetAsync(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.SameAs(schedule));
            Assert.That(missing, Is.Null);
        });
        await store.Received(1).GetPendingAsync(
            Arg.Any<DateTime>(), ContentVariant.Default, Arg.Any<CancellationToken>());
    }
}
