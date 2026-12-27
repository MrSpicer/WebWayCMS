using System.Net;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.ContentDelivery.Models;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Pages;

namespace WebWayCMS.ContentDelivery.Tests;

[TestFixture]
public class ContentDeliveryHttpTests
{
    private static readonly Guid Id = Guid.NewGuid();

    private DeliveryHost _host = null!;

    [SetUp]
    public async Task SetUp() => _host = await DeliveryHost.StartAsync();

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    private static DeliveredItem Item(string title = "One") => new(
        Id, "articles", title, "one", "fr", null, new Dictionary<string, object?> { ["mode"] = DayOfWeek.Monday });

    private static async Task<JsonNode> Json(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    [Test]
    public async Task List_PassesThePageOn_AndAnswersItsItems()
    {
        _host.Content.ListAsync("articles", 5, 10, Arg.Any<CancellationToken>()).Returns(new DeliveredList([Item()], 5, 10, 6));

        var response = await _host.SendAsync("GET", "/content-api/items/articles?skip=5&take=10");
        var body = await Json(response);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((int)body["total"]!, Is.EqualTo(6));
            Assert.That((string)body["items"]![0]!["id"]!, Is.EqualTo(Id.ToString()));
            Assert.That((string)body["items"]![0]!["fields"]!["mode"]!, Is.EqualTo("Monday"));
        });
    }

    [Test]
    public async Task Get_AndBySlug_AndTypes_AnswerTheReaders()
    {
        _host.Content.GetAsync("articles", Id, Arg.Any<CancellationToken>()).Returns(Item("By id"));
        _host.Content.GetBySlugAsync("articles", "one", Arg.Any<CancellationToken>()).Returns(Item("By slug"));
        _host.Content.GetTypes().Returns([new DeliveredType("articles", "Article", [new DeliveredField("body", "Body", null, false)])]);

        var byId = await Json(await _host.SendAsync("GET", $"/content-api/items/articles/{Id}"));
        var bySlug = await Json(await _host.SendAsync("GET", "/content-api/items/articles/by-slug/one"));
        var types = await Json(await _host.SendAsync("GET", "/content-api/types"));

        Assert.Multiple(() =>
        {
            Assert.That((string)byId["title"]!, Is.EqualTo("By id"));
            Assert.That((string)bySlug["title"]!, Is.EqualTo("By slug"));
            Assert.That((string)types[0]!["fields"]![0]!["name"]!, Is.EqualTo("body"));
        });
    }

    [TestCase("/content-api/items/nope")]
    [TestCase("/content-api/items/articles/by-slug/nope")]
    [TestCase("/content-api/pages/by-url?path=/nope")]
    [TestCase("/content-api/items/articles/0b7a4a55-3f0c-4a53-9d3b-0b5d1a1f0f11")]
    public async Task WhatIsNotThere_IsAProblemDocument(string path)
    {
        var response = await _host.SendAsync("GET", path);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
        });
    }

    [TestCase("fr", "fr")]
    [TestCase("FR", "fr")]
    [TestCase("en", null)]
    [TestCase("", null)]
    public async Task Culture_MarksTheRequest(string culture, string? marked)
    {
        _host.Content.GetAsync("articles", Id, Arg.Any<CancellationToken>()).Returns(Item());

        var response = await _host.SendAsync("GET", $"/content-api/items/articles/{Id}?culture={culture}");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_host.Seen.Culture, Is.EqualTo(marked));
        });
    }

    [TestCase("it", "items/articles")]
    [TestCase("de", "items/articles")]
    [TestCase("!", "items/articles/by-slug/one")]
    [TestCase("de", "items/articles/0b7a4a55-3f0c-4a53-9d3b-0b5d1a1f0f11")]
    public async Task ALanguageTheSiteDoesNotShow_Is400_AndReadsNothing(string culture, string path)
    {
        var response = await _host.SendAsync("GET", $"/content-api/{path}?culture={culture}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(_host.Content.ReceivedCalls(), Is.Empty);
    }

    [Test]
    public async Task Page_IsAnsweredWithItsZones_AndNeedsAPath()
    {
        var zone = new DeliveredZone("Main", [new DeliveredWidget(Id, "RichText", "default", "single", new Dictionary<string, object?>(), [])]);
        _host.Pages.GetByUrlAsync(Arg.Any<HttpContext>(), "/fr/a", Arg.Any<CancellationToken>()).Returns(new DeliveredPage(
            Id, "pages", "A", "a", "fr", null, new Dictionary<string, object?>(), "GenericPage", new Dictionary<string, object?>(),
            new Dictionary<string, object?>(), new PageHead { Title = "A!" }, null, [zone]));

        var page = await Json(await _host.SendAsync("GET", "/content-api/pages/by-url?path=/fr/a"));
        var none = await _host.SendAsync("GET", "/content-api/pages/by-url");

        Assert.Multiple(() =>
        {
            Assert.That((string)page["zones"]![0]!["items"]![0]!["widget"]!, Is.EqualTo("RichText"));
            Assert.That((string)page["head"]!["title"]!, Is.EqualTo("A!"));
            Assert.That(none.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        });
    }

    [Test]
    public async Task ASignedInCaller_IsAnsweredAsAnonymous()
    {
        await _host.SendAsync("GET", "/content-api/types");

        Assert.That(_host.Seen.SignedIn, Is.False);
    }

    [TestCase(false, null)]
    [TestCase(false, "true")]
    [TestCase(true, "false")]
    public async Task SwitchedOff_ByTheHostOrTheSite_IsNotFound(bool host, string? site)
    {
        _host.Options.Enabled = host;
        _host.Settings.Get(ContentDeliveryOptions.EnabledKey).Returns(site);

        var response = await _host.SendAsync("GET", "/content-api/types");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(response.Headers.CacheControl!.NoStore, Is.True);
        });
    }

    [Test]
    public async Task ASiteThatSaysOn_ChangesNothing()
    {
        _host.Settings.Get(ContentDeliveryOptions.EnabledKey).Returns("true");

        Assert.That((await _host.SendAsync("GET", "/content-api/types")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("https://one.example", "https://one.example")]
    [TestCase("https://two.example", "https://two.example")]
    [TestCase("https://evil.example", null)]
    [TestCase(null, null)]
    public async Task Cors_NamesAListedOriginOnly_AndAlwaysVaries(string? origin, string? allowed)
    {
        var response = await _host.SendAsync("GET", "/content-api/types", origin == null ? [] : [("Origin", origin)]);

        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var value) ? value.Single() : null, Is.EqualTo(allowed));
            Assert.That(response.Headers.Contains("Access-Control-Allow-Credentials"), Is.False);
            Assert.That(response.Headers.Vary, Is.EqualTo(new[] { "Accept-Encoding", "Origin" }));
        });
    }

    [Test]
    public async Task Cors_APreflight_AllowsGetOnly()
    {
        var response = await _host.SendAsync("OPTIONS", "/content-api/types",
            ("Origin", "https://one.example"), ("Access-Control-Request-Method", "DELETE"));

        Assert.That(response.Headers.GetValues("Access-Control-Allow-Methods"), Is.EqualTo(new[] { "GET" }));
    }

    [Test]
    public void Options_AStarAllowsEveryOrigin()
        => Assert.That(new ContentDeliveryOptions { AllowedOrigins = ["*"] }.Allows("https://any.example"), Is.True);

    [Test]
    public async Task AFailure_IsAProblemWithoutItsCause()
    {
        _host.Content.GetTypes().Throws(new InvalidOperationException("secret"));

        var response = await _host.SendAsync("GET", "/content-api/types");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(body, Does.Contain(ContentDeliveryExceptionFilter.Failed).And.Not.Contain("secret"));
        });
    }

    [Test]
    public void AFailure_OfARequestThatIsGone_IsLeftAlone()
    {
        var http = new DefaultHttpContext { RequestAborted = new CancellationToken(canceled: true) };
        var context = new ExceptionContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []) { Exception = new OperationCanceledException() };

        new ContentDeliveryExceptionFilter().OnException(context);

        Assert.That(context.ExceptionHandled, Is.False);
    }

    [Test]
    public async Task TheDocument_ListsTheEndpoints()
    {
        var document = await Json(await _host.SendAsync("GET", "/content-api/openapi.json"));

        Assert.That(document["paths"]!.AsObject().Select(p => p.Key), Is.EquivalentTo(new[]
        {
            "/content-api/types", "/content-api/items/{type}", "/content-api/items/{type}/{id}",
            "/content-api/items/{type}/by-slug/{slug}", "/content-api/pages/by-url",
        }));
    }

    [Test]
    public void Constructors_RequireTheirServices()
    {
        var site = Substitute.For<ISiteContext>();
        var monitor = Substitute.For<IOptionsMonitor<ContentDeliveryOptions>>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentDeliveryController(null!, _host.Pages, site), Throws.ArgumentNullException);
            Assert.That(() => new ContentDeliveryController(_host.Content, null!, site), Throws.ArgumentNullException);
            Assert.That(() => new ContentDeliveryController(_host.Content, _host.Pages, null!), Throws.ArgumentNullException);
            Assert.That(() => new ContentDeliveryMiddleware(null!, monitor), Throws.ArgumentNullException);
            Assert.That(() => new ContentDeliveryMiddleware(_ => Task.CompletedTask, null!), Throws.ArgumentNullException);
        });
    }
}
