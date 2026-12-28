using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Primitives;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class HttpEditorSessionContextTests
{
    private static HttpEditorSessionContext For(HttpContext? context) =>
        new(new HttpContextAccessor { HttpContext = context });

    [Test]
    public void Constructor_NullAccessor_Throws() =>
        Assert.That(() => new HttpEditorSessionContext(null!), Throws.ArgumentNullException);

    [Test]
    public void NoRequest_NoSessionAndOther()
    {
        var context = For(null);
        Assert.Multiple(() =>
        {
            Assert.That(context.EditorSessionId, Is.Null);
            Assert.That(context.Via, Is.EqualTo(ContentActivitySource.Other));
        });
    }

    [Test]
    public void EditorSessionId_FromTheHeader()
    {
        var id = Guid.NewGuid();
        var http = new DefaultHttpContext();
        http.Request.Headers[HttpEditorSessionContext.HeaderName] = id.ToString();
        Assert.That(For(http).EditorSessionId, Is.EqualTo(id));
    }

    [TestCase("not-a-guid")]
    [TestCase("00000000-0000-0000-0000-000000000000")]
    public void EditorSessionId_UnusableHeader_Null(string value)
    {
        var http = new DefaultHttpContext();
        http.Request.Headers[HttpEditorSessionContext.HeaderName] = value;
        Assert.That(For(http).EditorSessionId, Is.Null);
    }

    [Test]
    public void EditorSessionId_FromAFormTheRequestAlreadyRead()
    {
        var id = Guid.NewGuid();
        var read = new DefaultHttpContext();
        read.Features.Set<IFormFeature>(new FormFeature(new FormCollection(new Dictionary<string, StringValues>
        {
            [HttpEditorSessionContext.FormFieldName] = id.ToString()
        })));
        var unread = new DefaultHttpContext();
        unread.Request.ContentType = "application/x-www-form-urlencoded";
        unread.Features.Set<IFormFeature>(new FormFeature(unread.Request));

        Assert.Multiple(() =>
        {
            Assert.That(For(read).EditorSessionId, Is.EqualTo(id));
            Assert.That(For(unread).EditorSessionId, Is.Null);
            Assert.That(For(new DefaultHttpContext()).EditorSessionId, Is.Null);
        });
    }

    [Test]
    public void Via_ACallByApiToken_IsTheApi()
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([], "ApiToken")) };

        Assert.That(For(http).Via, Is.EqualTo(ContentActivitySource.Api));
    }

    [Test]
    public void Via_ByHowTheUserSignedIn()
    {
        static HttpContext Signed(ClaimsPrincipal user) => new DefaultHttpContext { User = user };

        Assert.Multiple(() =>
        {
            Assert.That(For(Signed(new ClaimsPrincipal())).Via, Is.EqualTo(ContentActivitySource.Other));
            Assert.That(For(Signed(new ClaimsPrincipal(new ClaimsIdentity()))).Via, Is.EqualTo(ContentActivitySource.Other));
            Assert.That(For(Signed(new ClaimsPrincipal(new ClaimsIdentity([], "McpToken")))).Via, Is.EqualTo(ContentActivitySource.Mcp));
            Assert.That(For(Signed(new ClaimsPrincipal(new ClaimsIdentity([], "Identity.Application")))).Via, Is.EqualTo(ContentActivitySource.Admin));
        });
    }
}
