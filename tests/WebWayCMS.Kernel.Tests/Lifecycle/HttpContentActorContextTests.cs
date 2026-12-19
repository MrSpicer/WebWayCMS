using System.Security.Claims;

using Microsoft.AspNetCore.Http;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Lifecycle;

[TestFixture]
public class HttpContentActorContextTests
{
    private static HttpContentActorContext For(ClaimsPrincipal? user)
    {
        var accessor = new HttpContextAccessor();
        if (user != null)
            accessor.HttpContext = new DefaultHttpContext { User = user };
        return new HttpContentActorContext(accessor);
    }

    private static ClaimsPrincipal SignedIn(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    [Test]
    public void Ctor_NullAccessor_Throws()
        => Assert.That(() => new HttpContentActorContext(null!), Throws.ArgumentNullException);

    [Test]
    public void Current_NoRequest_OrNotSignedIn_IsAnonymous()
        => Assert.Multiple(() =>
        {
            Assert.That(For(null).Current, Is.SameAs(ContentActor.Anonymous));
            Assert.That(For(new ClaimsPrincipal(new ClaimsIdentity())).Current, Is.SameAs(ContentActor.Anonymous));
            Assert.That(For(new ClaimsPrincipal()).Current, Is.SameAs(ContentActor.Anonymous));
        });

    [Test]
    public void Current_SignedIn_IsTheUser_WithItsId()
    {
        var id = Guid.NewGuid();
        var user = SignedIn(new Claim(ClaimTypes.NameIdentifier, id.ToString()));

        Assert.That(For(user).Current, Is.EqualTo(new ContentActor(id, user, false)));
    }

    [Test]
    public void Current_SignedInWithoutAGuidId_IsTheUser_WithNoId()
    {
        var user = SignedIn(new Claim(ClaimTypes.NameIdentifier, "not-a-guid"));

        Assert.That(For(user).Current, Is.EqualTo(new ContentActor(null, user, false)));
    }

    [Test]
    public void UseSystem_MakesTheSystemTheActor_UntilDisposed()
    {
        var user = SignedIn();
        var actors = For(user);

        using (actors.UseSystem())
            Assert.That(actors.Current, Is.SameAs(ContentActor.System));

        Assert.That(actors.Current.Principal, Is.SameAs(user));
    }
}
