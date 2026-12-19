using NUnit.Framework;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Core.Tests;

/// <summary>The admin list tags' models: the fallback-row marker, the cultures tag, the segments tag.</summary>
[TestFixture]
public class VariantTagModelTests
{
    [Test]
    public void RowVariant_DraftInTheSelectedVariant_IsNull()
        => Assert.That(RowVariantModel.From(new ContentVariant("fr", ""), new ContentVariant("fr", "")), Is.Null);

    [Test]
    public void RowVariant_DefaultDraftInATranslation_SaysNotTranslated()
        => Assert.That(RowVariantModel.From(ContentVariant.Default, new ContentVariant("fr", ""))!.Label,
            Is.EqualTo("Not translated"));

    [Test]
    public void RowVariant_AnotherCulturesDraft_SaysShowingIt()
        => Assert.That(RowVariantModel.From(new ContentVariant("fr", ""), new ContentVariant("fr-ca", ""))!.Label,
            Is.EqualTo("Showing fr"));

    [Test]
    public void TranslationsTag_ListsTheDistinctCulturesOnly()
    {
        var tag = TranslationsTagModel.From(
        [
            ContentVariant.Default,
            new ContentVariant("fr", ""),
            new ContentVariant("FR", "seg"),
            new ContentVariant("fr-ca", ""),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(tag!.Cultures, Is.EqualTo(new[] { "fr", "fr-ca" }),
                "distinct cultures, no raw segment ids, sorted");
            Assert.That(TranslationsTagModel.From([ContentVariant.Default]), Is.Null);
            Assert.That(TranslationsTagModel.From([new ContentVariant("", "seg")]), Is.Null,
                "a segment-only variant is the segments tag's, not this one's");
        });
    }

    [Test]
    public void SegmentsTag_NamesEachSegmentByItsAxisLabel()
    {
        var options = new[]
        {
            new ContentVariantAxisOption { Value = "vip", Label = "VIP" },
            new ContentVariantAxisOption { Value = "", Label = "Default" },
        };

        var tag = SegmentsTagModel.From(
        [
            new ContentVariant("fr", "vip"),
            new ContentVariant("", "gone"),
            ContentVariant.Default,
        ], options);

        Assert.Multiple(() =>
        {
            Assert.That(tag!.Segments, Is.EqualTo(new[] { "gone", "VIP" }),
                "the axis names the known segment; an unknown one shows its raw value");
            Assert.That(SegmentsTagModel.From([new ContentVariant("fr", "")], options), Is.Null);
            Assert.That(SegmentsTagModel.From([new ContentVariant("", "vip")], null)!.Segments,
                Is.EqualTo(new[] { "vip" }), "no axis options: the raw value");
        });
    }

    [Test]
    public void CultureTag_CarriesTheSelectedCulture()
        => Assert.That(new CultureTagModel { Culture = "fr-ca" }.Culture, Is.EqualTo("fr-ca"));
}
