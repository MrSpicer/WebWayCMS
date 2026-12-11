using NUnit.Framework;

using WebWayCMS.Content;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentFieldSuggesterTests
{
    [Test]
    public void Suggest_NearMatch_ReturnsClosestCandidate()
    {
        Assert.That(ContentFieldSuggester.Suggest("metaDescripton", new[] { "title", "metaDescription", "keywords" }),
            Is.EqualTo("metaDescription"));
    }

    [Test]
    public void Suggest_IgnoresCase()
    {
        Assert.That(ContentFieldSuggester.Suggest("SEOTITLE", new[] { "seoTitle" }), Is.EqualTo("seoTitle"));
    }

    [Test]
    public void Suggest_NothingWithinThreshold_ReturnsNull()
    {
        Assert.That(ContentFieldSuggester.Suggest("color", new[] { "title", "body" }), Is.Null);
    }

    [Test]
    public void Suggest_LongNameAllowsMoreEdits()
    {
        // 16 characters → threshold 4; three edits away still suggests.
        Assert.That(ContentFieldSuggester.Suggest("socialDescriptXX", new[] { "socialDescription" }), Is.EqualTo("socialDescription"));
    }

    [Test]
    public void Suggest_Tie_PicksAlphabeticallyFirst()
    {
        Assert.That(ContentFieldSuggester.Suggest("cat", new[] { "cbt", "bat" }), Is.EqualTo("bat"));
    }

    [Test]
    public void Suggest_CloserCandidateWinsOverAlphabeticalOrder()
    {
        Assert.That(ContentFieldSuggester.Suggest("title", new[] { "atitlex", "titl" }), Is.EqualTo("titl"));
    }

    [Test]
    public void Suggest_NoCandidates_ReturnsNull()
    {
        Assert.That(ContentFieldSuggester.Suggest("title", Array.Empty<string>()), Is.Null);
    }

    [TestCase("", "", 0)]
    [TestCase("abc", "", 3)]
    [TestCase("", "abc", 3)]
    [TestCase("kitten", "sitting", 3)]
    [TestCase("same", "same", 0)]
    public void Distance_ComputesLevenshtein(string a, string b, int expected)
    {
        Assert.That(ContentFieldSuggester.Distance(a, b), Is.EqualTo(expected));
    }
}
