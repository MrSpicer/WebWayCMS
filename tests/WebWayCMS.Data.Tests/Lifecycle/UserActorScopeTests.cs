using System.Security.Claims;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class UserActorScopeTests
{
    [Test]
    public void Begin_NullPrincipal_Throws()
        => Assert.That(() => UserActorScope.Begin(null!), Throws.ArgumentNullException);

    [Test]
    public void Begin_ActsAsThePrincipalUntilDisposed_AndNestedScopesRestoreTheOuterOne()
    {
        var outer = new ClaimsPrincipal();
        var inner = new ClaimsPrincipal();
        Assert.That(UserActorScope.Principal, Is.Null);

        using (UserActorScope.Begin(outer))
        {
            using (UserActorScope.Begin(inner))
                Assert.That(UserActorScope.Principal, Is.SameAs(inner));

            Assert.That(UserActorScope.Principal, Is.SameAs(outer));
        }

        Assert.That(UserActorScope.Principal, Is.Null);
    }
}
