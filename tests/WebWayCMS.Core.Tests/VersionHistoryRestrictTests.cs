using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class VersionHistoryRestrictTests
{
    private static readonly ContentVariant French = new("fr", string.Empty);

    private static VersionItemViewModel Row(int version, string culture = "", string segment = "", bool latest = false)
        => new() { Version = version, Title = $"v{version}", Culture = culture, Segment = segment, IsLatest = latest };

    private static VersionHistoryViewModel History(bool combined, params VersionItemViewModel[] rows)
        => new() { ItemTitle = "Item", IsCombined = combined, Versions = [.. rows] };

    [Test]
    public void MixedHistory_KeepsTheVariant_AndRecomputesTheLatest()
    {
        var history = History(false, Row(3, latest: true), Row(2, "fr"), Row(1, "fr"), Row(4, "fr", "seg"));

        history.RestrictToVariant(French);

        Assert.Multiple(() =>
        {
            Assert.That(history.Versions.Select(v => (v.Version, v.IsLatest)), Is.EqualTo(new[] { (2, true), (1, false) }));
            Assert.That(history.ItemTitle, Is.EqualTo("v2"));
        });
    }

    [Test]
    public void OwnVariantOnly_CombinedOrEmpty_KeepsWhatTheHandlerComputed()
    {
        var own = History(false, Row(2, "fr"), Row(1, "fr", latest: true));
        var combined = History(true, Row(2, "fr"), Row(3));
        var empty = History(false, Row(3));

        foreach (var history in new[] { own, combined, empty })
            history.RestrictToVariant(French);

        Assert.Multiple(() =>
        {
            Assert.That(own.Versions[1].IsLatest, Is.True);
            Assert.That(combined.Versions, Has.Count.EqualTo(1));
            Assert.That(new[] { own, combined, empty }.Select(h => h.ItemTitle), Is.All.EqualTo("Item"));
        });
    }
}
