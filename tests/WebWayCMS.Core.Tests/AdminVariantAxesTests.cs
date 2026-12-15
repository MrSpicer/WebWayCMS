using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminVariantAxesTests
{
    private static IAdminVariantAxis Axis(string name, params string[] values)
    {
        var axis = Substitute.For<IAdminVariantAxis>();
        axis.Name.Returns(name);
        axis.GetOptions().Returns(values.Select(v => new AdminVariantAxisOption { Value = v, Label = v }).ToList());
        return axis;
    }

    [Test]
    public void IsKnownSegment_DefaultOrListed_IsTrue()
    {
        var axes = new[] { Axis("other", "x"), Axis("segment", "a", "b") };

        Assert.Multiple(() =>
        {
            Assert.That(AdminVariantAxes.IsKnownSegment(string.Empty, axes), Is.True);
            Assert.That(AdminVariantAxes.IsKnownSegment("b", axes), Is.True);
        });
    }

    [Test]
    public void IsKnownSegment_UnlistedOrNoSegmentAxis_IsFalse()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminVariantAxes.IsKnownSegment("c", new[] { Axis("segment", "a", "b") }), Is.False);
            Assert.That(AdminVariantAxes.IsKnownSegment("a", new[] { Axis("other", "a") }), Is.False);
            Assert.That(AdminVariantAxes.IsKnownSegment("a", null), Is.False);
        });
    }
}
