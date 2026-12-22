using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Routing;

namespace WebWayCMS.Host.Tests;

/// <summary>The public site's reads are checked; a refused page asks an anonymous visitor to sign in.</summary>
[TestFixture]
public class PublicContentReadMiddlewareTests
{
    private IContentPermissionFilters _filters = null!;
    private IAuthenticationService _authentication = null!;
    private IAuthenticationSchemeProvider _schemes = null!;
    private bool _publicInside;

    [SetUp]
    public void SetUp()
    {
        _filters = Substitute.For<IContentPermissionFilters>();
        _filters.UsePublic().Returns(Substitute.For<IDisposable>());
        _authentication = Substitute.For<IAuthenticationService>();
        _schemes = Substitute.For<IAuthenticationSchemeProvider>();
        _schemes.GetDefaultChallengeSchemeAsync()
            .Returns(new AuthenticationScheme("Cookies", null, typeof(IAuthenticationHandler)));
        _publicInside = false;
    }

    /// <summary>A middleware whose next step answers <paramref name="status"/>, marking the page refused when asked.</summary>
    private PublicContentReadMiddleware New(int status = StatusCodes.Status404NotFound, bool refused = true)
        => new(context =>
        {
            _publicInside = _filters.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(IContentPermissionFilters.UsePublic));
            if (refused)
                context.Items[CMSRouteTransformer.RefusedPageItemKey] = true;
            context.Response.StatusCode = status;
            return Task.CompletedTask;
        }, Options.Create(new AdminPathOptions()));

    private HttpContext Request(string path = "/members", bool signedIn = false, bool withSchemes = true)
    {
        var services = new ServiceCollection().AddSingleton(_authentication);
        if (withSchemes)
            services.AddSingleton(_schemes);
        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider(), Request = { Path = path } };
        if (signedIn)
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "u")], "Cookies"));
        return context;
    }

    [Test]
    public async Task InvokeAsync_AnAdminPath_IsNotChecked()
    {
        await New().InvokeAsync(Request("/wadmin/pages"), _filters);

        Assert.That(_publicInside, Is.False);
        await _authentication.DidNotReceiveWithAnyArgs().ChallengeAsync(default!, default, default);
    }

    [TestCase("/members")]
    [TestCase("/_preview/page")]
    public async Task InvokeAsync_APublicPathOrThePreview_IsChecked(string path)
    {
        await New(StatusCodes.Status200OK).InvokeAsync(Request(path), _filters);

        Assert.That(_publicInside, Is.True);
        await _authentication.DidNotReceiveWithAnyArgs().ChallengeAsync(default!, default, default);
    }

    [Test]
    public async Task InvokeAsync_ARefusedPage_AsksAnAnonymousVisitorToSignIn()
    {
        var context = Request();

        await New().InvokeAsync(context, _filters);

        await _authentication.Received(1).ChallengeAsync(context, null, null);
    }

    [Test]
    public async Task InvokeAsync_ARefusedPage_StaysNotFound_ForASignedInVisitorOrWithoutASignIn()
    {
        await New().InvokeAsync(Request(signedIn: true), _filters);
        await New().InvokeAsync(Request(withSchemes: false), _filters);
        _schemes.GetDefaultChallengeSchemeAsync().Returns((AuthenticationScheme?)null);
        await New().InvokeAsync(Request(), _filters);

        await _authentication.DidNotReceiveWithAnyArgs().ChallengeAsync(default!, default, default);
    }

    [Test]
    public async Task InvokeAsync_AnUnmarkedNotFound_OrAStartedResponse_IsLeftAlone()
    {
        await New(refused: false).InvokeAsync(Request(), _filters);
        var started = Request();
        started.Features.Set<IHttpResponseFeature>(new StartedResponse());
        await New().InvokeAsync(started, _filters);

        await _authentication.DidNotReceiveWithAnyArgs().ChallengeAsync(default!, default, default);
    }

    [Test]
    public void NullArguments_Throw()
    {
        RequestDelegate next = _ => Task.CompletedTask;
        Assert.Multiple(() =>
        {
            Assert.That(() => new PublicContentReadMiddleware(null!, Options.Create(new AdminPathOptions())), Throws.ArgumentNullException);
            Assert.That(() => new PublicContentReadMiddleware(next, null!), Throws.ArgumentNullException);
            Assert.That(() => New().InvokeAsync(null!, _filters), Throws.ArgumentNullException);
            Assert.That(() => New().InvokeAsync(Request(), null!), Throws.ArgumentNullException);
        });
    }

    /// <summary>A response whose headers are already sent.</summary>
    private sealed class StartedResponse : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }
}
