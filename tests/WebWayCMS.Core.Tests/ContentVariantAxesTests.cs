using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentVariantAxesTests
{
    private static IContentVariantAxis Axis(string name, params string[] values)
    {
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns(name);
        axis.GetOptions().Returns(values.Select(v => new ContentVariantAxisOption { Value = v, Label = v }).ToList());
        return axis;
    }

    [Test]
    public void IsKnownSegment_DefaultOrListed_IsTrue()
    {
        var axes = new[] { Axis("other", "x"), Axis("segment", "a", "b") };

        Assert.Multiple(() =>
        {
            Assert.That(ContentVariantAxes.IsKnownSegment(string.Empty, axes), Is.True);
            Assert.That(ContentVariantAxes.IsKnownSegment("b", axes), Is.True);
        });
    }

    [Test]
    public void IsKnownSegment_UnlistedOrNoSegmentAxis_IsFalse()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ContentVariantAxes.IsKnownSegment("c", new[] { Axis("segment", "a", "b") }), Is.False);
            Assert.That(ContentVariantAxes.IsKnownSegment("a", new[] { Axis("other", "a") }), Is.False);
            Assert.That(ContentVariantAxes.IsKnownSegment("a", null), Is.False);
        });
    }

    [Test]
    public void GetOptions_NullAxis_Throws()
        => Assert.That(() => ContentVariantAxes.GetOptions(null!), Throws.ArgumentNullException);

    [Test]
    public void GetOptions_NullScope_ReadsTheAxisDirectly()
    {
        var options = ContentVariantAxes.GetOptions(Axis("segment", "a"));

        Assert.That(options.Select(o => o.Value), Is.EqualTo(new[] { "a" }));
    }

    [Test]
    public void GetOptions_SelectedVariant_ReadsTheAxisInTheDefaultVariant()
    {
        var scope = new ContentVariantScope();
        var seen = new List<ContentVariant>();
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns("segment");
        axis.GetOptions().Returns(_ =>
        {
            seen.Add(scope.Current);
            return [new ContentVariantAxisOption { Value = "a", Label = "a" }];
        });

        using (scope.Use(new ContentVariant("fr", "seg")))
            ContentVariantAxes.GetOptions(axis, scope);

        Assert.That(seen, Is.EqualTo(new[] { ContentVariant.Default }));
    }

    [Test]
    public void IsKnownSegment_SelectedVariant_ReadsTheOptionsInTheDefaultVariant()
    {
        var scope = new ContentVariantScope();
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns("segment");
        axis.GetOptions().Returns(_ => scope.Current == ContentVariant.Default
            ? [new ContentVariantAxisOption { Value = "seg", Label = "seg" }]
            : []);

        using (scope.Use(new ContentVariant("fr", "other")))
            Assert.That(ContentVariantAxes.IsKnownSegment("seg", [axis], scope), Is.True);
    }
}
