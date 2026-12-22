using System.Security.Claims;

using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Host.Tests;

/// <summary>A signed-in user's GET or HEAD reads only what they may view; writes and anonymous requests are not filtered.</summary>
[TestFixture]
public class ContentReadFilterMiddlewareTests
{
    private static async Task<(bool Filtered, bool NextCalled)> RunAsync(string method, bool signedIn)
    {
        var filters = Substitute.For<IContentPermissionFilters>();
        var scope = Substitute.For<IDisposable>();
        var active = false;
        filters.Use().Returns(_ =>
        {
            active = true;
            return scope;
        });
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        if (signedIn)
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Cookies"));
        var filteredDuring = false;
        var nextCalled = false;
        var middleware = new ContentReadFilterMiddleware(_ =>
        {
            nextCalled = true;
            filteredDuring = active;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context, filters);

        if (filteredDuring)
            scope.Received(1).Dispose();
        return (filteredDuring, nextCalled);
    }

    [Test]
    public async Task InvokeAsync_FiltersOnlyASignedInUsersSafeRequests()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await RunAsync("GET", true), Is.EqualTo((true, true)));
            Assert.That(await RunAsync("HEAD", true), Is.EqualTo((true, true)));
            Assert.That(await RunAsync("POST", true), Is.EqualTo((false, true)));
            Assert.That(await RunAsync("GET", false), Is.EqualTo((false, true)));
        });
    }

    [Test]
    public void NullArguments_Throw()
    {
        var middleware = new ContentReadFilterMiddleware(_ => Task.CompletedTask);
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentReadFilterMiddleware(null!), Throws.ArgumentNullException);
            Assert.That(() => middleware.InvokeAsync(null!, Substitute.For<IContentPermissionFilters>()), Throws.ArgumentNullException);
            Assert.That(() => middleware.InvokeAsync(new DefaultHttpContext(), null!), Throws.ArgumentNullException);
        });
    }
}
