using System.Text.Json;
using System.Text.Json.Nodes;

using NUnit.Framework;

using WebWayCMS.Forms;

namespace WebWayCMS.ContentZones.Tests;

[TestFixture]
public class InheritBindingJsonTests
{
    [Test]
    public void KeyFor_AppendsSuffix()
    {
        Assert.That(InheritBindingJson.KeyFor("FaqId"), Is.EqualTo("FaqId@inherit"));
    }

    [TestCase("FaqId@inherit", true, "FaqId")]
    [TestCase("FaqId@INHERIT", true, "FaqId")]
    [TestCase("@inherit", false, "")]
    [TestCase("FaqId", false, "")]
    public void IsBindingKey_RecognizesSuffix(string key, bool expected, string field)
    {
        Assert.Multiple(() =>
        {
            Assert.That(InheritBindingJson.IsBindingKey(key, out var name), Is.EqualTo(expected));
            Assert.That(name, Is.EqualTo(field));
        });
    }

    [Test]
    public void TryParse_TypeAndRelation_ReadsBoth()
    {
        Assert.Multiple(() =>
        {
            Assert.That(InheritBindingJson.TryParse(JsonNode.Parse("{\"type\":\" faqs \",\"relation\":\"FaqTopicId\"}"), out var binding), Is.True);
            Assert.That(binding, Is.EqualTo(new InheritBinding("faqs", "FaqTopicId")));
        });
    }

    [TestCase("{\"Type\":\"faqs\"}")]
    [TestCase("{\"type\":\"faqs\",\"relation\":null}")]
    [TestCase("{\"type\":\"faqs\",\"relation\":\"  \"}")]
    public void TryParse_NoRelation_IsSubjectItself(string json)
    {
        Assert.Multiple(() =>
        {
            Assert.That(InheritBindingJson.TryParse(JsonNode.Parse(json), out var binding), Is.True);
            Assert.That(binding, Is.EqualTo(new InheritBinding("faqs", null)));
        });
    }

    [Test]
    public void TryParse_Item_ReadsAGuid_EmptyMeansNone()
    {
        var item = Guid.NewGuid();
        Assert.Multiple(() =>
        {
            Assert.That(InheritBindingJson.TryParse(JsonNode.Parse($"{{\"type\":\"faqs\",\"relation\":\"TopicIds\",\"item\":\"{item}\"}}"), out var picked), Is.True);
            Assert.That(picked!.Item, Is.EqualTo(item));
            Assert.That(InheritBindingJson.TryParse(JsonNode.Parse($"{{\"type\":\"faqs\",\"item\":\"{Guid.Empty}\"}}"), out var empty), Is.True);
            Assert.That(empty!.Item, Is.Null);
            Assert.That(InheritBindingJson.TryParse(JsonNode.Parse("{\"type\":\"faqs\",\"item\":null}"), out var none), Is.True);
            Assert.That(none!.Item, Is.Null);
        });
    }

    [TestCase("{\"type\":\"faqs\",\"item\":\"not-a-guid\"}")]
    [TestCase("{\"type\":\"faqs\",\"item\":5}")]
    public void TryParse_BadItem_ReturnsFalse(string json)
        => Assert.That(InheritBindingJson.TryParse(JsonNode.Parse(json), out _), Is.False);

    [TestCase("null")]
    [TestCase("\"faqs\"")]
    [TestCase("{}")]
    [TestCase("{\"type\":1}")]
    [TestCase("{\"type\":\"\"}")]
    [TestCase("{\"type\":\"faqs\",\"relation\":1}")]
    [TestCase("{\"type\":\"faqs\",\"relation\":{}}")]
    public void TryParse_Malformed_ReturnsFalse(string json)
    {
        Assert.Multiple(() =>
        {
            Assert.That(InheritBindingJson.TryParse(JsonNode.Parse(json), out var binding), Is.False);
            Assert.That(binding, Is.Null);
        });
    }

    [Test]
    public void Read_ReturnsWellFormedBindingsByField_CaseInsensitive()
    {
        var bindings = InheritBindingJson.Read(
            "{\"PageSize\":10,\"TopicId@inherit\":{\"type\":\"faqs\",\"relation\":\"FaqTopicId\"},\"Other@inherit\":null,\"Bad@inherit\":{}}");

        Assert.Multiple(() =>
        {
            Assert.That(bindings, Has.Count.EqualTo(1));
            Assert.That(bindings["topicid"], Is.EqualTo(new InheritBinding("faqs", "FaqTopicId")));
        });
    }

    [TestCase(null)]
    [TestCase("  ")]
    [TestCase("[]")]
    [TestCase("{not json")]
    [TestCase("{\"a\":1,\"a\":2}")]
    public void Read_UnreadableJson_ReturnsNone(string? json)
    {
        Assert.That(InheritBindingJson.Read(json), Is.Empty);
    }

    [Test]
    public void Strip_RemovesOnlyNullBindingKeys()
    {
        var stripped = InheritBindingJson.Strip("{\"A@inherit\":null,\"B@inherit\":{\"type\":\"faqs\"},\"C\":null}");
        var root = JsonNode.Parse(stripped)!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That(root.ContainsKey("A@inherit"), Is.False);
            Assert.That(root.ContainsKey("B@inherit"), Is.True);
            Assert.That(root.ContainsKey("C"), Is.True);
        });
    }

    [Test]
    public void Strip_NothingToStrip_ReturnsVerbatim()
    {
        const string json = "{ \"A\" : 1 }";
        Assert.That(InheritBindingJson.Strip(json), Is.SameAs(json));
    }

    [TestCase(null, "{}")]
    [TestCase("[]", "[]")]
    public void Strip_NotAnObject_ReturnsInput(string? json, string expected)
    {
        Assert.That(InheritBindingJson.Strip(json), Is.EqualTo(expected));
    }

    [Test]
    public void Deserialize_IgnoresBindingKeys()
    {
        var config = JsonSerializer.Deserialize<InheritConfig>(
            "{\"Code\":\"ab\",\"FaqId@inherit\":{\"type\":\"faqs\"}}", CmsJson.CaseInsensitive)!;

        Assert.Multiple(() =>
        {
            Assert.That(config.Code, Is.EqualTo("ab"));
            Assert.That(config.FaqId, Is.Null);
            Assert.That(config.InheritBindings, Is.Empty);
        });
    }

    [Test]
    public void InheritBinding_Matches_TypeCaseInsensitive_RelationOrdinal()
    {
        var binding = new InheritBinding("faqs", "FaqTopicId");
        Assert.Multiple(() =>
        {
            Assert.That(binding.Matches(new InheritBinding("FAQS", "FaqTopicId")), Is.True);
            Assert.That(binding.Matches(new InheritBinding("faqs", "faqtopicid")), Is.False);
            Assert.That(binding.Matches(new InheritBinding("articles", "FaqTopicId")), Is.False);
            Assert.That(binding.Matches(null!), Is.False);
        });
    }
}
