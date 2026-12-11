using System.Text.Json;
using System.Text.Json.Nodes;

using NUnit.Framework;

using WebWayCMS.Content;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentFieldMergerTests
{
    private static JsonElement Json(string raw) => JsonSerializer.Deserialize<JsonElement>(raw);

    private static JsonElement JsonString(string content) => JsonSerializer.SerializeToElement(content);

    [Test]
    public void TryMerge_Object_OverlaysFieldsAndPreservesOthers()
    {
        var baseModel = new FakeModel { Title = "orig", Body = "keep" };

        var merged = (FakeModel)ContentFieldMerger.TryMerge(baseModel, Json("{\"title\":\"new\"}")).Model!;

        Assert.Multiple(() =>
        {
            Assert.That(merged.Title, Is.EqualTo("new"));
            Assert.That(merged.Body, Is.EqualTo("keep"));
        });
    }

    [Test]
    public void TryMerge_StringEncodedObject_OverlaysFields()
    {
        var baseModel = new FakeModel { Title = "orig", Body = "keep" };

        var merged = (FakeModel)ContentFieldMerger.TryMerge(baseModel, JsonString("{\"title\":\"new\"}")).Model!;

        Assert.Multiple(() =>
        {
            Assert.That(merged.Title, Is.EqualTo("new"));
            Assert.That(merged.Body, Is.EqualTo("keep"));
        });
    }

    [Test]
    public void TryMerge_NonObject_ReturnsNotAnObjectError()
    {
        Assert.That(ContentFieldMerger.TryMerge(new FakeModel(), Json("123")), Is.EqualTo(((object?)null, (string?)ContentFieldMerger.NotAnObjectMessage)));
    }

    [Test]
    public void TryMerge_BlankString_ReturnsNotAnObjectError()
    {
        Assert.That(ContentFieldMerger.TryMerge(new FakeModel(), JsonString("   ")), Is.EqualTo(((object?)null, (string?)ContentFieldMerger.NotAnObjectMessage)));
    }

    [Test]
    public void TryMerge_InvalidJsonString_ReturnsNotAnObjectError()
    {
        Assert.That(ContentFieldMerger.TryMerge(new FakeModel(), JsonString("{not json")), Is.EqualTo(((object?)null, (string?)ContentFieldMerger.NotAnObjectMessage)));
    }

    [Test]
    public void TryMerge_StringEncodedNonObject_ReturnsNotAnObjectError()
    {
        Assert.That(ContentFieldMerger.TryMerge(new FakeModel(), JsonString("[1,2]")), Is.EqualTo(((object?)null, (string?)ContentFieldMerger.NotAnObjectMessage)));
    }

    [Test]
    public void TryMerge_StringEncodedNumber_ReturnsNotAnObjectError()
    {
        Assert.That(ContentFieldMerger.TryMerge(new FakeModel(), JsonString("42")), Is.EqualTo(((object?)null, (string?)ContentFieldMerger.NotAnObjectMessage)));
    }

    [Test]
    public void TryMerge_NullFieldValue_OverwritesWithNull()
    {
        var baseModel = new FakeModel { Id = Guid.NewGuid() };

        var merged = (FakeModel)ContentFieldMerger.TryMerge(baseModel, Json("{\"id\":null}")).Model!;

        Assert.That(merged.Id, Is.Null);
    }

    [Test]
    public void TryMerge_JsonObjectOverload_OverlaysFields()
    {
        var baseModel = new FakeModel { Title = "orig" };
        var overlay = new JsonObject { ["title"] = "new" };

        var merged = (FakeModel)ContentFieldMerger.TryMerge(baseModel, overlay).Model!;

        Assert.That(merged.Title, Is.EqualTo("new"));
    }

    [Test]
    public void TryMerge_UnknownField_RejectsWithNameAndHint()
    {
        var (model, error) = ContentFieldMerger.TryMerge(new FakeModel { Title = "orig" }, Json("{\"tilte\":\"new\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(model, Is.Null);
            Assert.That(error, Is.EqualTo("Unknown field 'tilte' (did you mean 'title'?). describe_content_type lists the fields."));
        });
    }

    [Test]
    public void TryMerge_SeveralUnknownFields_ListsEachWithOrWithoutHint()
    {
        var (model, error) = ContentFieldMerger.TryMerge(new FakeModel(), Json("{\"bdy\":\"x\",\"somethingElse\":1,\"title\":\"ok\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(model, Is.Null);
            Assert.That(error, Is.EqualTo("Unknown fields: 'bdy' (did you mean 'body'?), 'somethingElse'. describe_content_type lists the fields."));
        });
    }

    [Test]
    public void TryMerge_FieldNameInOtherCase_IsAccepted()
    {
        var merged = (FakeModel)ContentFieldMerger.TryMerge(new FakeModel(), Json("{\"Title\":\"new\"}")).Model!;

        Assert.That(merged.Title, Is.EqualTo("new"));
    }

    [Test]
    public void TryMerge_JsonIgnoredProperty_IsUnknown()
    {
        var (model, error) = ContentFieldMerger.TryMerge(new FakeModel(), Json("{\"secret\":\"x\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(model, Is.Null);
            Assert.That(error, Does.StartWith("Unknown field 'secret'"));
        });
    }

    [Test]
    public void TryMerge_ConditionallyIgnoredProperty_IsKnownWhileNull()
    {
        var merged = (FakeModel)ContentFieldMerger.TryMerge(new FakeModel(), Json("{\"note\":\"x\"}")).Model!;

        Assert.That(merged.Note, Is.EqualTo("x"));
    }

    [Test]
    public void TryMerge_DictionaryModel_AcceptsAnyKey()
    {
        var merged = (Dictionary<string, object?>)ContentFieldMerger.TryMerge(new Dictionary<string, object?>(), Json("{\"anything\":1}")).Model!;

        Assert.That(merged.Keys, Is.EquivalentTo(new[] { "anything" }));
    }

    [Test]
    public void TryMerge_GetOnlyProperty_IsKnown()
    {
        // get_content returns it, so echoing it back must not be refused (it is not bound, as before).
        Assert.That(ContentFieldMerger.TryMerge(new FakeModel(), Json("{\"display\":\"x\"}")).ErrorMessage, Is.Null);
    }

    [Test]
    public void TryMerge_SetOnlyProperty_IsKnown()
    {
        var merged = (FakeModel)ContentFieldMerger.TryMerge(new FakeModel(), Json("{\"writeOnly\":\"x\"}")).Model!;

        Assert.That(merged.Body, Is.EqualTo("x"));
    }

    [Test]
    public void TryMerge_Success_HasNoError()
    {
        Assert.That(ContentFieldMerger.TryMerge(new FakeModel(), Json("{}")).ErrorMessage, Is.Null);
    }

    [Test]
    public void TryGetObject_Object_ReturnsJsonObject()
    {
        var result = ContentFieldMerger.TryGetObject(Json("{\"a\":1}"));

        Assert.That(result, Is.Not.Null);
        Assert.That(result!["a"]!.GetValue<int>(), Is.EqualTo(1));
    }

    [Test]
    public void TryGetObject_StringEncodedObject_ReturnsJsonObject()
    {
        var result = ContentFieldMerger.TryGetObject(JsonString("{\"a\":1}"));

        Assert.That(result, Is.Not.Null);
    }

    [Test]
    public void TryGetObject_BlankString_ReturnsNull()
    {
        Assert.That(ContentFieldMerger.TryGetObject(JsonString("   ")), Is.Null);
    }

    [Test]
    public void TryGetObject_InvalidJsonString_ReturnsNull()
    {
        Assert.That(ContentFieldMerger.TryGetObject(JsonString("{not json")), Is.Null);
    }

    [Test]
    public void TryGetObject_StringEncodedNonObject_ReturnsNull()
    {
        Assert.That(ContentFieldMerger.TryGetObject(JsonString("[1,2]")), Is.Null);
    }

    [Test]
    public void TryGetObject_StringEncodedNumber_ReturnsNull()
    {
        Assert.That(ContentFieldMerger.TryGetObject(JsonString("42")), Is.Null);
    }

    [Test]
    public void TryGetObject_NonObjectElement_ReturnsNull()
    {
        Assert.That(ContentFieldMerger.TryGetObject(Json("123")), Is.Null);
    }

    private sealed class FakeModel
    {
        public string Title { get; init; } = string.Empty;

        public string Body { get; set; } = string.Empty;

        public Guid? Id { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public string? Secret { get; set; }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? Note { get; set; }

        public string Display => Title;

        public string WriteOnly { set => Body = value; }
    }
}
