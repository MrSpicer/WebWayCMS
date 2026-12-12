using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Core.Tests.Lifecycle;

[TestFixture]
public class RoleLifecycleGuardTests
{
    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _articles = null!;
    private RoleLifecycleGuard _guard = null!;

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _articles = Substitute.For<IAdminCrudHandler>();
        _articles.WriteRoles.Returns(["Admin", "Editor"]);
        _articles.PublishRoles.Returns(["Admin", "Publisher"]);
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _registry.GetHandler("articles").Returns(_articles);
        _guard = new RoleLifecycleGuard(_registry);
    }

    private static ContentActor User(params string[] roles)
        => new(Guid.NewGuid(), new ClaimsPrincipal(new ClaimsIdentity(
            roles.Select(r => new Claim(ClaimTypes.Role, r)), "test")), false);

    private async Task<bool> AllowsAsync(ContentLifecycleAction action, string type, ContentActor actor)
        => (await _guard.CheckAsync(new ContentLifecycleRequest(action, type, Guid.NewGuid(), null, actor))).Allowed;

    [Test]
    public void Ctor_NullRegistry_Throws()
        => Assert.That(() => new RoleLifecycleGuard(null!), Throws.ArgumentNullException);

    [Test]
    public void CheckAsync_NullRequest_Throws()
        => Assert.That(() => _guard.CheckAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task CheckAsync_TheSystem_IsAlwaysAllowed()
        => Assert.That(await AllowsAsync(ContentLifecycleAction.Revert, "unknown", ContentActor.System), Is.True);

    [TestCase(ContentLifecycleAction.Save, "Editor", true)]
    [TestCase(ContentLifecycleAction.Delete, "Editor", true)]
    [TestCase(ContentLifecycleAction.Move, "Editor", true)]
    [TestCase(ContentLifecycleAction.Publish, "Editor", false)]
    [TestCase(ContentLifecycleAction.Unpublish, "Editor", false)]
    [TestCase(ContentLifecycleAction.Publish, "Publisher", true)]
    [TestCase(ContentLifecycleAction.Save, "Publisher", false)]
    [TestCase(ContentLifecycleAction.Revert, "Editor", false)]
    [TestCase(ContentLifecycleAction.Discard, "Publisher", false)]
    [TestCase(ContentLifecycleAction.Revert, "Admin", true)]
    public async Task CheckAsync_AppliesTheHandlersRoleForTheAction(ContentLifecycleAction action, string role, bool allowed)
        => Assert.That(await AllowsAsync(action, "articles", User(role)), Is.EqualTo(allowed));

    [Test]
    public async Task CheckAsync_ATypeWithNoHandler_IsAdminOnly()
        => Assert.Multiple(async () =>
        {
            Assert.That(await AllowsAsync(ContentLifecycleAction.Save, "contentzoneitems", User("Editor")), Is.False);
            Assert.That(await AllowsAsync(ContentLifecycleAction.Save, "contentzoneitems", User("Admin")), Is.True);
        });

    [Test]
    public async Task CheckAsync_Anonymous_IsDenied_WithTheActionsMessage()
    {
        var decision = await _guard.CheckAsync(
            new ContentLifecycleRequest(ContentLifecycleAction.Publish, "articles", Guid.NewGuid(), null, ContentActor.Anonymous));

        Assert.That(decision, Is.EqualTo(ContentGuardDecision.Deny(ContentLifecycle.DeniedMessage(ContentLifecycleAction.Publish))));
    }

    [Test]
    public void RolesFor_NullHandler_Throws()
        => Assert.That(() => RoleLifecycleGuard.RolesFor(null!, ContentLifecycleAction.Save), Throws.ArgumentNullException);
}
