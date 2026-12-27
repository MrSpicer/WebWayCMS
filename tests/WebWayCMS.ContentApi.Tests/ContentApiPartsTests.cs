using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi.Tests;

/// <summary>What the endpoint tests cannot reach: missing arguments and an aborted request.</summary>
[TestFixture]
public class ContentApiPartsTests
{
    [Test]
    public void Constructors_NullArguments_Throw()
    {
        var options = Substitute.For<IOptionsMonitor<ContentApiOptions>>();
        var antiforgery = Substitute.For<IAntiforgery>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentTypesApiController(null!), Throws.ArgumentNullException);
            Assert.That(() => new ContentApiDocumentController(Substitute.For<IContentOperations>(), null!), Throws.ArgumentNullException);
            Assert.That(() => new ContentApiRequestFilter(null!, antiforgery, Substitute.For<ISiteSettings>()), Throws.ArgumentNullException);
            Assert.That(() => new ContentApiRequestFilter(options, null!, Substitute.For<ISiteSettings>()), Throws.ArgumentNullException);
            Assert.That(() => new ContentApiRequestFilter(options, antiforgery, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void ExceptionFilter_AnAbortedRequest_IsLeftAlone()
    {
        var context = new ExceptionContext(
            new ActionContext(new DefaultHttpContext { RequestAborted = new CancellationToken(true) }, new RouteData(), new ActionDescriptor()), [])
        {
            Exception = new OperationCanceledException(),
        };

        new ContentApiExceptionFilter().OnException(context);

        Assert.That((context.ExceptionHandled, context.Result), Is.EqualTo((false, (IActionResult?)null)));
    }

    [Test]
    public async Task WriteAsync_WritesTheProblemOfTheResponsesStatus()
    {
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        http.Response.StatusCode = 401;

        await ContentApiProblems.WriteAsync(http.Response, "Sign in.");

        http.Response.Body.Position = 0;
        var body = await new StreamReader(http.Response.Body).ReadToEndAsync();
        Assert.Multiple(() =>
        {
            Assert.That(http.Response.ContentType, Is.EqualTo("application/problem+json"));
            Assert.That(http.Response.Headers.CacheControl.ToString(), Is.EqualTo("no-store"));
            Assert.That(body, Does.Contain("\"title\":\"Unauthorized\"").And.Contain("\"detail\":\"Sign in.\""));
        });
    }
}
