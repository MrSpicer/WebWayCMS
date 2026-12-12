using System.Security.Claims;

using Microsoft.AspNetCore.Http;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Lifecycle;

/// <summary>Work on a user's behalf outside a request (scheduled publishing) acts as that user.</summary>
[TestFixture]
public class UserActorScopeContextTests
{
    private static ClaimsPrincipal SignedIn(Guid id)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "test"));

    private static HttpContextAccessor RequestBy(ClaimsPrincipal? user)
    {
        var accessor = new HttpContextAccessor();
        if (user != null)
            accessor.HttpContext = new DefaultHttpContext { User = user };
        return accessor;
    }

    [Test]
    public void ActorContext_InAUserScope_IsThatUser_OverTheRequest_AndTheSystemStillWins()
    {
        var id = Guid.NewGuid();
        var scoped = SignedIn(id);
        var actors = new HttpContentActorContext(RequestBy(SignedIn(Guid.NewGuid())));

        using (UserActorScope.Begin(scoped))
        {
            Assert.That(actors.Current, Is.EqualTo(new ContentActor(id, scoped, false)));
            using (actors.UseSystem())
                Assert.That(actors.Current, Is.SameAs(ContentActor.System));
        }
    }

    [Test]
    public void UserContext_InAUserScope_IsThatUsersId_WithOrWithoutARequest()
    {
        var id = Guid.NewGuid();

        using (UserActorScope.Begin(SignedIn(id)))
        {
            Assert.Multiple(() =>
            {
                Assert.That(new HttpContentUserContext(RequestBy(null)).CurrentUserId, Is.EqualTo(id));
                Assert.That(new HttpContentUserContext(RequestBy(SignedIn(Guid.NewGuid()))).CurrentUserId, Is.EqualTo(id));
            });
        }
    }
}
