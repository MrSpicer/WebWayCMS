using NUnit.Framework;

using WebWayCMS.Data.Services.Redaction;

namespace WebWayCMS.Data.Tests.Redaction;

[TestFixture]
public class RedactionTextTests
{
    [Test]
    public void Replace_ReplacesEveryCaseInsensitiveOccurrence_AndCounts()
    {
        var count = 0;
        var result = RedactionText.Replace("John and JOHN and johnny", "john", "X", ref count);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo("X and X and Xny"));
            Assert.That(count, Is.EqualTo(3));
            Assert.That(RedactionText.Replace(null, "a", "b", ref count), Is.EqualTo(string.Empty));
            Assert.That(RedactionText.Replace("abc", "", "b", ref count), Is.EqualTo("abc"));
            Assert.That(RedactionText.Replace("abc", "zz", "b", ref count), Is.EqualTo("abc"));
        });
    }

    [Test]
    public void ReplaceJson_ReplacesStringValuesNotKeys_AndLeavesOtherTypes()
    {
        var count = 0;
        var result = RedactionText.ReplaceJson("{\"John\":\"John\",\"nested\":[\"john\",2,true,null,{\"x\":\"John\"}]}", "john", "X", ref count);
        var emptyCount = 0;

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo("{\"John\":\"X\",\"nested\":[\"X\",2,true,null,{\"x\":\"X\"}]}"));
            Assert.That(count, Is.EqualTo(3));
            Assert.That(RedactionText.ReplaceJson("plain John", "john", "X", ref emptyCount), Is.EqualTo("plain X"));
            Assert.That(RedactionText.ReplaceJson("[not json", "john", "X", ref emptyCount), Is.EqualTo("[not json"));
            Assert.That(RedactionText.ReplaceJson(null, "john", "X", ref emptyCount), Is.EqualTo(string.Empty));
            Assert.That(RedactionText.ReplaceJson("[\"John\"]", "john", "X", ref emptyCount), Is.EqualTo("[\"X\"]"));
            Assert.That(RedactionText.ReplaceJson("{\"a\":2}", "john", "X", ref emptyCount), Is.EqualTo("{\"a\":2}"));
            Assert.That(RedactionText.ReplaceJson("\"John\"", "john", "X", ref emptyCount), Is.EqualTo("\"X\""));
        });
    }

    [Test]
    public void ResultHelpers_KeepTheirValues()
    {
        var result = ContentRedactionResult.Ok(2, 3);
        var fail = ContentRedactionResult.Fail("no");
        Assert.Multiple(() =>
        {
            Assert.That((result.Success, result.VersionsChanged, result.OccurrencesReplaced), Is.EqualTo((true, 2, 3)));
            Assert.That((fail.Success, fail.ErrorMessage), Is.EqualTo((false, "no")));
        });
    }
}
