using System.Net;
using System.Text.Json;

using Microsoft.AspNetCore.Http;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Content;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi.Tests;

/// <summary>Each endpoint: which operation it asks for, with what, and what it answers.</summary>
[TestFixture]
public class ContentApiTests
{
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Other = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private const string Items = "/api/content/items/articles";

    private ApiHost _host = null!;
    private IContentOperations _content = null!;

    [SetUp]
    public async Task SetUp()
    {
        _host = await ApiHost.StartAsync();
        _content = _host.Operations;
        _content.GetVersionNumberAsync(Arg.Any<ContentOperationCaller>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(8);
    }

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    private static ContentOperationCaller French => Arg.Is<ContentOperationCaller>(c => c.Culture == "fr" && c.Segment == "vip" && c.User!.Identity!.IsAuthenticated);

    private static ContentOperationCaller Default => Arg.Is<ContentOperationCaller>(c => c.Culture == null && c.Segment == null);

    private static AdminSaveResult Saved => new(true, NodeId: Id);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
        => JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

    private static async Task AssertProblemAsync(HttpResponseMessage response, int status, string detail)
    {
        var body = await BodyAsync(response);
        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(status));
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(response.Headers.CacheControl!.NoStore, Is.True);
            Assert.That(body.GetProperty("status").GetInt32(), Is.EqualTo(status));
            Assert.That(body.GetProperty("detail").GetString(), Does.Contain(detail));
        });
    }

    private static async Task AssertSavedAsync(HttpResponseMessage response, int status = 200)
    {
        var body = await BodyAsync(response);
        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(status));
            Assert.That(response.Headers.ETag!.Tag, Is.EqualTo("\"8\""));
            Assert.That(body.GetProperty("id").GetGuid(), Is.EqualTo(Id));
            Assert.That(body.GetProperty("versionNumber").GetInt32(), Is.EqualTo(8));
        });
    }

    // ─── types ──────────────────────────────────────────────────────────────

    [Test]
    public async Task Types_ListsAndDescribes()
    {
        _content.ListTypes().Returns([new ContentTypeInfo("articles", "Articles", true, true, [], false, [])]);
        _content.DescribeTypeAsync(Default, "articles", Arg.Any<CancellationToken>())
            .Returns(new ContentTypeDescription("articles", "Articles", [new ContentFieldInfo("title", "Title", "Text", true, null, 0)]));
        _content.ListRegistryAsync(Default, "pages", Arg.Any<CancellationToken>()).Returns(new ContentOperationResult<object> { Value = new[] { new { name = "Home" } } });
        _content.GetRegistryEntryAsync(Default, "pages", "Home", Arg.Any<CancellationToken>()).Returns(new ContentOperationResult<object> { Value = new { fields = 1 } });
        _content.ListSecondaryAsync(French, "articles", "lists", 5, 10, Arg.Any<CancellationToken>()).Returns(new ContentPage<object>([], 3, 5, 10));

        var types = await BodyAsync(await _host.SendAsync("GET", "/api/content/types"));
        var type = await BodyAsync(await _host.SendAsync("GET", "/api/content/types/articles"));
        var registry = await BodyAsync(await _host.SendAsync("GET", "/api/content/types/pages/registry"));
        var entry = await BodyAsync(await _host.SendAsync("GET", "/api/content/types/pages/registry/Home"));
        var secondary = await BodyAsync(await _host.SendAsync("GET", "/api/content/types/articles/lists/lists?skip=5&take=10&culture=fr&segment=vip"));

        Assert.Multiple(() =>
        {
            Assert.That(types[0].GetProperty("contentType").GetString(), Is.EqualTo("articles"));
            Assert.That(type.GetProperty("fields")[0].GetProperty("name").GetString(), Is.EqualTo("title"));
            Assert.That(registry[0].GetProperty("name").GetString(), Is.EqualTo("Home"));
            Assert.That(entry.GetProperty("fields").GetInt32(), Is.EqualTo(1));
            Assert.That(secondary.GetProperty("total").GetInt32(), Is.EqualTo(3));
        });
    }

    // ─── items ──────────────────────────────────────────────────────────────

    [Test]
    public async Task List_PagesInTheAskedVariant_AndIsNeverStored()
    {
        _content.ListAsync(French, "articles", 0, ContentPaging.DefaultTake, Arg.Any<CancellationToken>()).Returns(new ContentPage<object>([new { id = Id, title = "A" }], 1, 0, 50));

        var response = await _host.SendAsync("GET", Items + "?culture=fr&segment=vip");
        var body = await BodyAsync(response);

        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.CacheControl!.NoStore, Is.True);
            Assert.That(body.GetProperty("items")[0].GetProperty("title").GetString(), Is.EqualTo("A"));
        });
    }

    [Test]
    public async Task Get_SendsTheTagAndTheHiddenFields_WithEnumNames()
    {
        _content.GetAsync(French, "articles", Id, Arg.Any<CancellationToken>())
            .Returns(new ContentOperationResult<object> { Value = new { Title = "A", State = ContentVersionState.Draft }, VersionNumber = 7, HiddenFields = ["slug", "body"] });

        var response = await _host.SendAsync("GET", $"{Items}/{Id}?culture=fr&segment=vip");
        var body = await BodyAsync(response);

        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.ETag!.Tag, Is.EqualTo("\"7\""));
            Assert.That(response.Headers.GetValues(ContentApiController.HiddenFieldsHeader).Single(), Is.EqualTo("slug, body"));
            Assert.That(body.GetProperty("title").GetString(), Is.EqualTo("A"));
            Assert.That(body.GetProperty("state").GetString(), Is.EqualTo("Draft"));
        });
    }

    [Test]
    public async Task Get_WithoutVersionOrHiddenFields_SendsNeitherHeader()
    {
        _content.GetAsync(Default, "cmsroutes", Id, Arg.Any<CancellationToken>()).Returns(new ContentOperationResult<object> { Value = new { } });

        var response = await _host.SendAsync("GET", $"/api/content/items/cmsroutes/{Id}");

        Assert.That((response.Headers.ETag, response.Headers.Contains(ContentApiController.HiddenFieldsHeader)), Is.EqualTo(((System.Net.Http.Headers.EntityTagHeaderValue?)null, false)));
    }

    [Test]
    public async Task Get_AMissingItem_Is404()
    {
        _content.GetAsync(Default, "articles", Id, Arg.Any<CancellationToken>()).Returns(new ContentOperationError(ContentFailureKind.NotFound, "No such item."));

        await AssertProblemAsync(await _host.SendAsync("GET", $"{Items}/{Id}"), 404, "No such item.");
    }

    [Test]
    public async Task Create_Answers201_WithTheItemsPathInItsVariant()
    {
        _content.CreateAsync(French, "articles", Arg.Is<JsonElement>(f => f.GetProperty("title").GetString() == "A"), null, Arg.Any<CancellationToken>()).Returns(Saved);
        _content.CreateAsync(Default, "articles", Arg.Any<JsonElement>(), null, Arg.Any<CancellationToken>()).Returns(Saved);

        var french = await _host.SendAsync("POST", "/cms" + Items + "?culture=fr&segment=vip", """{"title":"A"}""");
        var plain = await _host.SendAsync("POST", Items, """{"title":"A"}""");

        await AssertSavedAsync(french, 201);
        Assert.Multiple(() =>
        {
            Assert.That(french.Headers.Location!.OriginalString, Is.EqualTo($"/cms{Items}/{Id}?culture=fr&segment=vip"));
            Assert.That(plain.Headers.Location!.OriginalString, Is.EqualTo($"{Items}/{Id}"));
        });
    }

    [Test]
    public async Task Create_OfATypeThatReportsNoId_AnswersWithoutOne()
    {
        _content.CreateAsync(Default, "cmsroutes", Arg.Any<JsonElement>(), null, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        var response = await _host.SendAsync("POST", "/api/content/items/cmsroutes", "{}");
        var body = await BodyAsync(response);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(response.Headers.Location, Is.Null);
            Assert.That(body.GetProperty("id").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [TestCase("{}", null, null)]
    [TestCase("{}", "\"7\"", 7)]
    [TestCase("{}", "W/\"7\"", 7)]
    [TestCase("{}", "*", null)]
    [TestCase("""{"ExpectedVersionNumber":7}""", null, 7)]
    [TestCase("""{"expectedVersionNumber":7}""", "\"7\"", 7)]
    [TestCase("""{"expectedVersionNumber":"x"}""", null, null)]
    [TestCase("""{"expectedVersionNumber":1.5}""", null, null)]
    [TestCase("[]", null, null)]
    public async Task Update_ExpectsTheVersionOfIfMatchOrTheBody(string json, string? ifMatch, int? expected)
    {
        _content.UpdateAsync(Default, "articles", Id, Arg.Any<JsonElement>(), expected, Arg.Any<CancellationToken>()).Returns(Saved);

        var response = await _host.SendAsync("PATCH", $"{Items}/{Id}", json, ifMatch == null ? [] : [("If-Match", ifMatch)]);

        await AssertSavedAsync(response);
    }

    [TestCase("nonsense", "{}", "must be the ETag")]
    [TestCase("\"a\"", "{}", "must be the ETag")]
    [TestCase("\"-1\"", "{}", "must be the ETag")]
    [TestCase("\"1\", \"2\"", "{}", "must be the ETag")]
    [TestCase("\"7\"", """{"expectedVersionNumber":6}""", "different versions")]
    public async Task Update_AnIfMatchItCannotHonour_Is400(string ifMatch, string json, string detail)
    {
        await AssertProblemAsync(await _host.SendAsync("PATCH", $"{Items}/{Id}", json, ("If-Match", ifMatch)), 400, detail);
        await _content.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default!, default, default, default, default);
    }

    [TestCase(ContentFailureKind.NotFound, null, 404)]
    [TestCase(ContentFailureKind.Forbidden, null, 403)]
    [TestCase(ContentFailureKind.Invalid, null, 400)]
    [TestCase(ContentFailureKind.NotSupported, null, 400)]
    [TestCase(ContentFailureKind.Refused, null, 409)]
    [TestCase(ContentFailureKind.Stale, null, 409)]
    [TestCase(ContentFailureKind.Stale, "\"7\"", 412)]
    public async Task AFailure_HasTheStatusOfItsKind(ContentFailureKind kind, string? ifMatch, int status)
    {
        _content.UpdateAsync(Arg.Any<ContentOperationCaller>(), "articles", Id, Arg.Any<JsonElement>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentOperationError(kind, "Because."));

        await AssertProblemAsync(await _host.SendAsync("PATCH", $"{Items}/{Id}", "{}", ifMatch == null ? [] : [("If-Match", ifMatch)]), status, "Because.");
    }

    [Test]
    public async Task AnUnknownField_NamesTheFieldAndTheEndpointThatListsThem()
    {
        _content.CreateAsync(Default, "articles", Arg.Any<JsonElement>(), null, Arg.Any<CancellationToken>())
            .Returns(new ContentOperationError(ContentFailureKind.Invalid, "Unknown field 'x'. " + ContentFieldMerger.FieldsHint, "SeoTitle"));
        _content.CreateAsync(Default, "articles", Arg.Any<JsonElement>(), Arg.Any<ContentParent>(), Arg.Any<CancellationToken>())
            .Returns(new ContentOperationError(ContentFailureKind.Invalid, "Unknown field 'x'. " + ContentFieldMerger.FieldsHint, "SeoTitle"));

        var top = await BodyAsync(await _host.SendAsync("POST", Items, "{}"));
        var child = await BodyAsync(await _host.SendAsync("POST", $"/api/content/items/articlelists/{Id}/children/articles", "{}"));

        Assert.Multiple(() =>
        {
            Assert.That(top.GetProperty("detail").GetString(), Is.EqualTo("Unknown field 'x'. GET /api/content/types/articles lists the fields."));
            Assert.That(top.GetProperty("errors").GetProperty("seoTitle")[0].GetString(), Does.StartWith("Unknown field"));
            Assert.That(child.GetProperty("detail").GetString(), Does.EndWith("/types/articles lists the fields."));
        });
    }

    [Test]
    public async Task Delete_AnswersWhatWentWithIt()
    {
        _content.DeleteAsync(French, "articles", Id, Arg.Any<CancellationToken>()).Returns(new ContentDeletion(true, 3));

        var body = await BodyAsync(await _host.SendAsync("DELETE", $"{Items}/{Id}?culture=fr&segment=vip"));

        Assert.That((body.GetProperty("deleted").GetBoolean(), body.GetProperty("deletedDescendants").GetInt32()), Is.EqualTo((true, 3)));
    }

    [Test]
    public async Task State_AnswersTheItemsState()
    {
        _content.GetStateAsync(French, "articles", Id, Arg.Any<CancellationToken>()).Returns(new ContentItemState(true, false, 4, []));

        var body = await BodyAsync(await _host.SendAsync("GET", $"{Items}/{Id}/state?culture=fr&segment=vip"));

        Assert.That((body.GetProperty("isPublished").GetBoolean(), body.GetProperty("currentVersionNumber").GetInt32()), Is.EqualTo((true, 4)));
    }

    [Test]
    public async Task PublishUnpublishAndReview_AnswerTheItem()
    {
        _content.PublishAsync(French, "articles", Id, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _content.UnpublishAsync(French, "articles", Id, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _content.ReviewAsync(French, "articles", Id, "reject", "Typos", Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        await AssertSavedAsync(await _host.SendAsync("POST", $"{Items}/{Id}/publish?culture=fr&segment=vip"));
        await AssertSavedAsync(await _host.SendAsync("POST", $"{Items}/{Id}/unpublish?culture=fr&segment=vip"));
        await AssertSavedAsync(await _host.SendAsync("POST", $"{Items}/{Id}/review?culture=fr&segment=vip", """{"action":"reject","reason":"Typos"}"""));
    }

    [Test]
    public async Task Variants_AreNamedInTheBodyToStart_AndInTheUrlToDelete()
    {
        _content.CreateVariantAsync(French, "articles", Id, Other, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _content.DeleteVariantAsync(French, "articles", Id, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        var json = $$"""{"culture":"fr","segment":"vip","sourceVersionId":"{{Other}}"}""";

        var created = await _host.SendAsync("POST", $"{Items}/{Id}/variants", json);
        var deleted = await BodyAsync(await _host.SendAsync("DELETE", $"{Items}/{Id}/variants?culture=fr&segment=vip"));

        await AssertSavedAsync(created, 201);
        Assert.That(created.Headers.Location!.OriginalString, Is.EqualTo($"{Items}/{Id}?culture=fr&segment=vip"));
        Assert.That(deleted.GetProperty("deleted").GetBoolean(), Is.True);
        await AssertProblemAsync(await _host.SendAsync("POST", $"{Items}/{Id}/variants?culture=de", json), 400, "in the body");
        await AssertProblemAsync(await _host.SendAsync("POST", $"{Items}/{Id}/variants?segment=x", json), 400, "in the body");
    }

    // ─── children ───────────────────────────────────────────────────────────

    [Test]
    public async Task Children_AreListedCreatedAndReordered()
    {
        var parent = new ContentParent("articlelists", Id, "ArticleListId");
        var path = $"/api/content/items/articlelists/{Id}/children/articles";
        const string query = "?relation=ArticleListId&culture=fr&segment=vip";
        _content.ListChildrenAsync(French, parent, "articles", Arg.Any<CancellationToken>())
            .Returns(new ContentOperationResult<IReadOnlyList<RelatedChild>> { Value = [new RelatedChild(Other, "Child", ContentVersionState.Published, 2)] });
        _content.CreateAsync(French, "articles", Arg.Any<JsonElement>(), parent, Arg.Any<CancellationToken>()).Returns(Saved);
        _content.ReorderChildrenAsync(French, parent, "articles", Arg.Is<IReadOnlyList<Guid>>(o => o.SequenceEqual(new[] { Other, Id })), Arg.Any<CancellationToken>()).Returns(true);
        _content.ReorderChildrenAsync(Default, Arg.Any<ContentParent>(), "articles", Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new ContentOperationError(ContentFailureKind.Invalid, "Not every child."));

        var listed = await BodyAsync(await _host.SendAsync("GET", path + query));
        var created = await _host.SendAsync("POST", path + query, "{}");
        var ordered = await _host.SendAsync("PUT", $"{path}/order{query}", $$"""{"orderedIds":["{{Other}}","{{Id}}"]}""");

        Assert.Multiple(() =>
        {
            Assert.That(listed[0].GetProperty("state").GetString(), Is.EqualTo("Published"));
            Assert.That(created.Headers.Location!.OriginalString, Is.EqualTo($"{Items}/{Id}?culture=fr&segment=vip"));
            Assert.That(ordered.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        });
        await AssertProblemAsync(await _host.SendAsync("PUT", path + "/order", """{"orderedIds":[]}"""), 400, "Not every child.");
    }

    [Test]
    public async Task Move_PlacesTheItem_AndChecksTheVersion()
    {
        _content.MoveAsync(French, new ContentParent("articlelists", Other, "R"), "articles", Id, 2, 7, Arg.Any<CancellationToken>()).Returns(true);
        var json = $$"""{"parentType":"articlelists","parentId":"{{Other}}","position":2,"relation":"R"}""";

        await AssertSavedAsync(await _host.SendAsync("POST", $"{Items}/{Id}/move?culture=fr&segment=vip", json, ("If-Match", "\"7\"")));
        await AssertProblemAsync(await _host.SendAsync("POST", $"{Items}/{Id}/move", json, ("If-Match", "x")), 400, "must be the ETag");
    }

    [TestCase("POST", "/move", """{"parentId":"11111111-1111-1111-1111-111111111111"}""")]
    [TestCase("POST", "/move", """{"parentType":"articlelists"}""")]
    [TestCase("POST", "/move", """{"parentType":"a","parentId":"11111111-1111-1111-1111-111111111111","psition":1}""")]
    [TestCase("POST", "/review", "{}")]
    [TestCase("POST", "/variants", "{}")]
    [TestCase("PUT", "/children/articles/order", "{}")]
    [TestCase("PATCH", "", "{ not json")]
    public async Task ABodyThatIsIncompleteOrMisspelled_Is400(string method, string path, string json)
    {
        var response = await _host.SendAsync(method, $"{Items}/{Id}{path}", json);

        Assert.That((response.StatusCode, response.Content.Headers.ContentType!.MediaType), Is.EqualTo((HttpStatusCode.BadRequest, "application/problem+json")));
    }

    // ─── versions ───────────────────────────────────────────────────────────

    [Test]
    public async Task Versions_AreListedReadAndDeleted()
    {
        _content.ListVersionsAsync(French, "articles", Id, Arg.Any<CancellationToken>()).Returns(new VersionHistoryViewModel
        {
            NodeId = Id,
            ItemTitle = "A",
            CurrentVersionNumber = 3,
            BackUrl = "/wadmin/articles",
            Versions = [new VersionItemViewModel { Id = Other, NodeId = Id, Version = 3, Title = "A", State = ContentVersionState.Draft, IsLatest = true, Culture = "fr", Segment = "vip" }],
        });
        _content.GetVersionAsync(French, "articles", Other, Arg.Any<CancellationToken>()).Returns(new ContentOperationResult<object> { Value = new { title = "Old" }, VersionNumber = 3 });
        _content.DeleteVersionAsync(French, "articles", Other, Arg.Any<CancellationToken>()).Returns(new ContentDeletion(true));

        var listed = await BodyAsync(await _host.SendAsync("GET", $"{Items}/{Id}/versions?culture=fr&segment=vip"));
        var read = await _host.SendAsync("GET", $"{Items}/versions/{Other}?culture=fr&segment=vip");
        var deleted = await BodyAsync(await _host.SendAsync("DELETE", $"{Items}/versions/{Other}?culture=fr&segment=vip"));

        Assert.Multiple(() =>
        {
            Assert.That(listed.GetProperty("currentVersionNumber").GetInt32(), Is.EqualTo(3));
            Assert.That(listed.GetProperty("versions")[0].GetProperty("versionId").GetGuid(), Is.EqualTo(Other));
            Assert.That(listed.TryGetProperty("backUrl", out _), Is.False);
            Assert.That(read.Headers.ETag, Is.Null, "the number is the item's, not this version's");
            Assert.That(deleted.GetProperty("deleted").GetBoolean(), Is.True);
        });
    }

    [Test]
    public async Task RestoreVersion_TakesNoBodyOrAnExpectedVersion()
    {
        var restored = new ContentOperationResult<AdminSaveResult> { Value = new AdminSaveResult(true), NodeId = Id };
        _content.RestoreVersionAsync(French, "articles", Other, null, Arg.Any<CancellationToken>()).Returns(restored);
        _content.RestoreVersionAsync(Default, "articles", Other, 7, Arg.Any<CancellationToken>()).Returns(restored);

        await AssertSavedAsync(await _host.SendAsync("POST", $"{Items}/versions/{Other}/restore?culture=fr&segment=vip"));
        await AssertSavedAsync(await _host.SendAsync("POST", $"{Items}/versions/{Other}/restore", """{"expectedVersionNumber":7}"""));
        await AssertProblemAsync(await _host.SendAsync("POST", $"{Items}/versions/{Other}/restore", null, ("If-Match", "x")), 400, "must be the ETag");
    }

    [Test]
    public async Task RestoreVersion_AnswersTheRestoredVariantsNumber_NotTheCallers()
    {
        _content.RestoreVersionAsync(Default, "articles", Other, null, Arg.Any<CancellationToken>())
            .Returns(new ContentOperationResult<AdminSaveResult> { Value = new AdminSaveResult(true), NodeId = Id, VersionNumber = 12 });

        var response = await _host.SendAsync("POST", $"{Items}/versions/{Other}/restore");

        Assert.That((response.Headers.ETag!.Tag, (await BodyAsync(response)).GetProperty("versionNumber").GetInt32()), Is.EqualTo(("\"12\"", 12)));
    }

    // ─── recycle bin ────────────────────────────────────────────────────────

    [Test]
    public async Task RecycleBin_ListsRestoresAndPurges()
    {
        _content.ListDeletedAsync(Default, "articles", 1, 2, Arg.Any<CancellationToken>()).Returns(new DeletedContentPage([], 9, 1, 2));
        _content.RestoreDeletedAsync(Default, Id, null, false, Arg.Any<CancellationToken>()).Returns(new RestoredContent(Id, "plain"));
        _content.RestoreDeletedAsync(Default, Id, Other, true, Arg.Any<CancellationToken>()).Returns(new RestoredContent(Id, "placed"));
        _content.PurgeDeletedAsync(Default, Id, Arg.Any<CancellationToken>()).Returns(new ContentDeletion(true));
        _content.EmptyRecycleBinAsync(Default, Arg.Any<CancellationToken>()).Returns(new RecycleBinPurge(4, 1));
        const string bin = "/api/content/recycle-bin";

        var listed = await BodyAsync(await _host.SendAsync("GET", bin + "?type=articles&skip=1&take=2"));
        var plain = await BodyAsync(await _host.SendAsync("POST", $"{bin}/{Id}/restore"));
        var placed = await BodyAsync(await _host.SendAsync("POST", $"{bin}/{Id}/restore", $$"""{"newParentId":"{{Other}}","toTopLevel":true}"""));
        var purged = await BodyAsync(await _host.SendAsync("DELETE", $"{bin}/{Id}"));
        var emptied = await BodyAsync(await _host.SendAsync("DELETE", bin));

        Assert.Multiple(() =>
        {
            Assert.That(listed.GetProperty("total").GetInt32(), Is.EqualTo(9));
            Assert.That(plain.GetProperty("notice").GetString(), Is.EqualTo("plain"));
            Assert.That(placed.GetProperty("notice").GetString(), Is.EqualTo("placed"));
            Assert.That(purged.GetProperty("deleted").GetBoolean(), Is.True);
            Assert.That(emptied.GetProperty("kept").GetInt32(), Is.EqualTo(1));
        });
    }

    // ─── every call ─────────────────────────────────────────────────────────

    [TestCase(false, null, false)]
    [TestCase(true, "false", false)]
    [TestCase(true, "true", true)]
    [TestCase(true, null, true)]
    [TestCase(false, "true", false)]
    public async Task ATokenCall_NeedsTheSwitch_ACookieCallDoesNot(bool host, string? site, bool allowed)
    {
        _host.Options.Enabled = host;
        _host.Settings.Get(ContentApiOptions.EnabledKey).Returns(site);
        _content.ListTypes().Returns([]);

        var token = await _host.SendAsync("GET", "/api/content/types", null, ("X-Test-Token", "1"));
        var cookie = await _host.SendAsync("GET", "/api/content/types");

        Assert.That(cookie.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        if (allowed)
            Assert.That(token.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        else
            await AssertProblemAsync(token, 403, "'ContentApi:Enabled' is off");
    }

    [Test]
    public async Task AWriteByCookie_NeedsTheAntiforgeryToken_ATokenCallAndAReadDoNot()
    {
        _host.Antiforgery.IsRequestValidAsync(Arg.Any<HttpContext>()).Returns(false);
        _content.PublishAsync(Arg.Any<ContentOperationCaller>(), "articles", Id, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _content.ListTypes().Returns([]);

        await AssertProblemAsync(await _host.SendAsync("POST", $"{Items}/{Id}/publish"), 400, "antiforgery");
        await _content.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default, default);
        await AssertSavedAsync(await _host.SendAsync("POST", $"{Items}/{Id}/publish", null, ("X-Test-Token", "1")));
        Assert.That((await _host.SendAsync("GET", "/api/content/types")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("POST", Items)]
    [TestCase("DELETE", Items + "/11111111-1111-1111-1111-111111111111")]
    [TestCase("POST", Items + "/11111111-1111-1111-1111-111111111111/publish")]
    [TestCase("DELETE", "/api/content/recycle-bin")]
    public async Task IfMatch_OnAWriteThatDoesNotCheckIt_Is400(string method, string path)
        => await AssertProblemAsync(await _host.SendAsync(method, path, method == "POST" ? "{}" : null, ("If-Match", "\"7\"")), 400, "not supported here");

    [Test]
    public async Task AnUnexpectedFailure_Is500WithoutItsDetails()
    {
        _content.ListAsync(Arg.Any<ContentOperationCaller>(), "articles", 0, 50, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("secret"));

        var response = await _host.SendAsync("GET", Items);

        await AssertProblemAsync(response, 500, "failed unexpectedly");
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("secret"));
    }

    [Test]
    public async Task TheOpenApiDocument_ListsTheEndpointsWithTheirDescriptions()
    {
        var document = await BodyAsync(await _host.SendAsync("GET", "/api/content/openapi.json"));
        var paths = document.GetProperty("paths");

        Assert.Multiple(() =>
        {
            Assert.That(paths.GetProperty("/api/content/items/{type}/{id}").GetProperty("patch").GetProperty("summary").GetString(), Does.StartWith("Changes the fields sent"));
            Assert.That(paths.TryGetProperty("/api/content/openapi.json", out _), Is.False);
            Assert.That(document.GetProperty("components").GetProperty("securitySchemes").GetProperty("apiToken").GetProperty("scheme").GetString(), Is.EqualTo("bearer"));
        });
    }
}
