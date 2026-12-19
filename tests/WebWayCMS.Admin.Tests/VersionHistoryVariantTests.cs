using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class VersionHistoryVariantTests
{
    private static VersionItemViewModel Row(int version, string culture, string segment = "", string title = "T", bool latest = false)
        => new()
        {
            Id = Guid.NewGuid(),
            Version = version,
            Culture = culture,
            Segment = segment,
            Title = title,
            IsLatest = latest,
        };

    private static readonly ContentVariant French = new("fr-ca", string.Empty);

    [Test]
    public void RestrictToVariant_MixedHistory_KeepsTheVariantAndRecomputesLatestAndTitle()
    {
        var vm = new VersionHistoryViewModel
        {
            ItemTitle = "Default title",
            Versions =
            [
                Row(5, "", title: "Default newest", latest: true),
                Row(2, "fr-ca", title: "French newest"),
                Row(1, "fr-ca", title: "French older"),
            ],
        };

        vm.RestrictToVariant(French);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Versions.Select(v => v.Version), Is.EqualTo(new[] { 2, 1 }));
            Assert.That(vm.Versions.Single(v => v.Version == 2).IsLatest, Is.True);
            Assert.That(vm.Versions.Single(v => v.Version == 1).IsLatest, Is.False);
            Assert.That(vm.ItemTitle, Is.EqualTo("French newest"));
        });
    }

    [Test]
    public void RestrictToVariant_AlreadyFilteredHistory_LeavesLatestAndTitleAlone()
    {
        var vm = new VersionHistoryViewModel
        {
            ItemTitle = "Widget label",
            Versions = [Row(1, "fr-ca", title: "Widget", latest: false)],
        };

        vm.RestrictToVariant(French);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Versions.Single().IsLatest, Is.False);
            Assert.That(vm.ItemTitle, Is.EqualTo("Widget label"));
        });
    }

    [Test]
    public void RestrictToVariant_CombinedHistory_OnlyFilters()
    {
        var vm = new VersionHistoryViewModel
        {
            IsCombined = true,
            ItemTitle = "Container",
            Versions =
            [
                Row(5, "", latest: true),
                Row(3, "fr-ca", latest: true),
            ],
        };

        vm.RestrictToVariant(French);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Versions.Single().Version, Is.EqualTo(3));
            Assert.That(vm.Versions.Single().IsLatest, Is.True);
            Assert.That(vm.ItemTitle, Is.EqualTo("Container"));
        });
    }

    [Test]
    public void RestrictToVariant_NoRowsForTheVariant_LeavesAnEmptyHistory()
    {
        var vm = new VersionHistoryViewModel
        {
            ItemTitle = "Default",
            Versions = [Row(5, "", title: "Default", latest: true)],
        };

        vm.RestrictToVariant(French);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Versions, Is.Empty);
            Assert.That(vm.ItemTitle, Is.EqualTo("Default"));
        });
    }

    [Test]
    public void RestrictToVariant_MatchesTheSegmentToo()
    {
        var vm = new VersionHistoryViewModel
        {
            Versions =
            [
                Row(2, "", "a", title: "A"),
                Row(1, "", "b", title: "B"),
            ],
        };

        vm.RestrictToVariant(new ContentVariant(string.Empty, "a"));

        Assert.That(vm.Versions.Single().Title, Is.EqualTo("A"));
    }
}
