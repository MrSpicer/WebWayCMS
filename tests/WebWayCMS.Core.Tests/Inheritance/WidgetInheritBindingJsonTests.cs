using System.Text.Json.Nodes;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests.Inheritance;

[TestFixture]
public class WidgetInheritBindingJsonTests
{
    private IWidgetRegistry _widgets = null!;
    private IContentTypeRegistry _types = null!;
    private ContentRelationRegistry _relations = null!;

    [SetUp]
    public void SetUp()
    {
        _widgets = InheritanceTestSupport.Widgets();
        _types = InheritanceTestSupport.ContentTypes();
        _relations = InheritanceTestSupport.Relations();
    }

    private (string Json, IReadOnlyList<string> Errors, IReadOnlyCollection<string> Bound) Normalize(
        string? json, string component = "Topic", bool registries = true)
        => WidgetInheritBindingJson.NormalizeAsync(_widgets, registries ? _types : null, registries ? _relations : null, component, json)
            .GetAwaiter().GetResult();

    [Test]
    public void Normalize_NullRegistry_Throws()
        => Assert.That(async () => await WidgetInheritBindingJson.NormalizeAsync(null!, null, null, "Topic", "{}"), Throws.ArgumentNullException);

    [TestCase(null, "{}")]
    [TestCase("[]", "[]")]
    [TestCase("{bad", "{bad")]
    public void Normalize_NotAnObject_ReturnsInputWithoutErrors(string? json, string expected)
    {
        var (result, errors, bound) = Normalize(json);
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(expected));
            Assert.That(errors, Is.Empty);
            Assert.That(bound, Is.Empty);
        });
    }

    [Test]
    public void Normalize_NoBindings_ReturnsTheSameString()
    {
        const string json = "{\"TopicId\":\"x\"}";
        Assert.That(Normalize(json).Json, Is.SameAs(json));
    }

    [Test]
    public void Normalize_NullBinding_IsDropped_TheIdKept()
    {
        var id = Guid.NewGuid().ToString();
        var (json, errors, bound) = Normalize($"{{\"TopicId\":\"{id}\",\"TopicId@inherit\":null}}");

        var root = JsonNode.Parse(json)!.AsObject();
        Assert.Multiple(() =>
        {
            Assert.That(root.ContainsKey("TopicId@inherit"), Is.False);
            Assert.That((string?)root["TopicId"], Is.EqualTo(id));
            Assert.That(errors, Is.Empty);
            Assert.That(bound, Is.Empty);
        });
    }

    [Test]
    public void Normalize_ValidHop_RewritesBinding_DropsTheId_ReportsTheProperty()
    {
        var (json, errors, bound) = Normalize(
            "{\"topicid\":\"x\",\"TopicId@inherit\":{\"Type\":\"faq\",\"relation\":\"FaqTopicId\"},\"Heading\":\"h\"}");

        var root = JsonNode.Parse(json)!.AsObject();
        Assert.Multiple(() =>
        {
            Assert.That(errors, Is.Empty);
            Assert.That(bound, Is.EqualTo(new[] { "TopicId" }));
            Assert.That(root.ContainsKey("topicid"), Is.False);
            Assert.That(root["TopicId@inherit"]!.ToJsonString(), Is.EqualTo("{\"type\":\"faqs\",\"relation\":\"FaqTopicId\"}"));
            Assert.That((string?)root["Heading"], Is.EqualTo("h"));
        });
    }

    [Test]
    public void Normalize_PickedItem_KeptOnlyOnASingleFieldWithARelation()
    {
        var item = Guid.NewGuid();
        var (json, errors, _) = Normalize(
            $"{{\"TopicId@inherit\":{{\"type\":\"faqs\",\"relation\":\"TopicIds\",\"item\":\"{item}\"}}," +
            $"\"TopicIds@inherit\":{{\"type\":\"faqs\",\"relation\":\"TopicIds\",\"item\":\"{item}\"}}," +
            $"\"faq@inherit\":{{\"type\":\"faqs\",\"item\":\"{item}\"}}}}");

        var root = JsonNode.Parse(json)!.AsObject();
        Assert.Multiple(() =>
        {
            Assert.That(errors, Is.Empty);
            Assert.That((string?)root["TopicId@inherit"]!["item"], Is.EqualTo(item.ToString()));
            Assert.That(root["TopicIds@inherit"]!.AsObject().ContainsKey("item"), Is.False);
            Assert.That(root["faq@inherit"]!.AsObject().ContainsKey("item"), Is.False);
        });
    }

    [Test]
    public void Normalize_SelfBinding_OnJsonRenamedField()
    {
        var (json, errors, bound) = Normalize("{\"faq\":\"x\",\"faq@inherit\":{\"type\":\"faqs\"}}");

        var root = JsonNode.Parse(json)!.AsObject();
        Assert.Multiple(() =>
        {
            Assert.That(errors, Is.Empty);
            Assert.That(bound, Is.EqualTo(new[] { "FaqId" }));
            Assert.That(root.ContainsKey("faq"), Is.False);
            Assert.That(root["faq@inherit"]!.ToJsonString(), Is.EqualTo("{\"type\":\"faqs\",\"relation\":null}"));
        });
    }

    [TestCase("{\"Heading@inherit\":{\"type\":\"faqs\"}}", "Heading: only a content relation field")]
    [TestCase("{\"Missing@inherit\":{\"type\":\"faqs\"}}", "Missing: only a content relation field")]
    [TestCase("{\"TopicId@inherit\":\"faqs\"}", "Topic: an inherit binding is")]
    [TestCase("{\"TopicId@inherit\":{\"type\":\"widgets\",\"relation\":\"X\"}}", "Topic: 'widgets' is not a registered content type.")]
    [TestCase("{\"TopicId@inherit\":{\"type\":\"faqs\"}}", "Topic: a 'faqs' item can't fill this field (it takes 'faqtopics')")]
    [TestCase("{\"TopicId@inherit\":{\"type\":\"faqs\",\"relation\":\"Nope\"}}", "Topic: 'Nope' is not a relation of 'faqs' to 'faqtopics'.")]
    [TestCase("{\"TopicId@inherit\":{\"type\":\"faqs\",\"relation\":\"RelatedFaqId\"}}", "Topic: 'RelatedFaqId' is not a relation")]
    [TestCase("{\"faq@inherit\":{\"type\":\"pages\",\"relation\":\"config.FeaturedFaqId\"}}", "Faq Id: 'config.FeaturedFaqId' is not a relation")]
    [TestCase("{\"FaqId@inherit\":{\"type\":\"faqs\"}}", "FaqId: only a content relation field")]
    public void Normalize_BadBinding_IsAFieldNamedError(string json, string expected)
    {
        var (_, errors, bound) = Normalize(json);
        Assert.Multiple(() =>
        {
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors[0], Does.StartWith(expected));
            Assert.That(bound, Is.Empty);
        });
    }

    [Test]
    public void Normalize_WidgetWithoutConfigurationType_RefusesEveryBinding()
    {
        var (_, errors, _) = Normalize("{\"X@inherit\":{\"type\":\"faqs\"}}", component: "Plain");
        Assert.That(errors, Is.EqualTo(new[] { "X: only a content relation field can inherit from its parent." }));
    }

    [Test]
    public void Normalize_WithoutRegistries_ChecksOnlyTheShapeAndTheSelfType()
    {
        var hop = Normalize("{\"TopicId@inherit\":{\"type\":\"anything\",\"relation\":\"Whatever\"}}", registries: false);
        var self = Normalize("{\"TopicId@inherit\":{\"type\":\"faqs\"}}", registries: false);

        Assert.Multiple(() =>
        {
            Assert.That(hop.Errors, Is.Empty);
            Assert.That(JsonNode.Parse(hop.Json)!["TopicId@inherit"]!["type"]!.GetValue<string>(), Is.EqualTo("anything"));
            Assert.That(self.Errors, Has.Count.EqualTo(1));
        });
    }
}
