using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Services.ContentOperations;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Core.Tests.ContentOperations;

[TestFixture]
public class ContentFailuresTests
{
    [TestCase(ContentStore<PageDTO>.StaleVersionMessage, ContentFailureKind.Stale)]
    [TestCase(ContentStore<PageDTO>.NotFoundMessage, ContentFailureKind.NotFound)]
    [TestCase(IContentWriteHandler.VersionNotFoundMessage, ContentFailureKind.NotFound)]
    [TestCase(RecycleBinStore.NotInBinMessage, ContentFailureKind.NotFound)]
    [TestCase(RecycleBinService.NewParentTypeMessage, ContentFailureKind.Invalid)]
    [TestCase(ContentWriteHandler<PageDTO>.ReorderSetMessage, ContentFailureKind.Invalid)]
    [TestCase(IContentWriteHandler.MoveNotSupportedMessage, ContentFailureKind.NotSupported)]
    [TestCase("Something the store says about the item.", ContentFailureKind.Refused)]
    [TestCase(null, ContentFailureKind.Refused)]
    public void Of_KnownMessage_HasItsKind(string? message, ContentFailureKind expected)
        => Assert.That(ContentFailures.Of(message), Is.EqualTo(expected));

    [Test]
    public void Of_EveryDefaultDenial_IsForbidden()
        => Assert.That(Enum.GetValues<ContentLifecycleAction>().Select(a => ContentFailures.Of(ContentLifecycle.DeniedMessage(a))),
            Is.All.EqualTo(ContentFailureKind.Forbidden));

    [TestCase(PermissionLifecycleGuard.ApprovalRequiredMessage, ContentFailureKind.Refused)]
    [TestCase(RecycleBinLifecycleGuard.InBinMessage, ContentFailureKind.Refused)]
    [TestCase("Not yours.", ContentFailureKind.Forbidden)]
    [TestCase(null, ContentFailureKind.Forbidden)]
    public void OfRefusal_IsForbidden_UnlessTheItemsStateIsTheReason(string? reason, ContentFailureKind expected)
        => Assert.That(ContentFailures.OfRefusal(reason), Is.EqualTo(expected));

    [Test]
    public void AdminSaveResult_FailureKind_ComesFromTheFactoryTheFieldOrTheMessage()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new AdminSaveResult(true).FailureKind, Is.Null);
            Assert.That(new AdminSaveResult(false, "x", "Title").FailureKind, Is.EqualTo(ContentFailureKind.Invalid));
            Assert.That(new AdminSaveResult(false, ContentStore<PageDTO>.StaleVersionMessage).FailureKind, Is.EqualTo(ContentFailureKind.Stale));
            Assert.That(AdminSaveResult.Denied("no").FailureKind, Is.EqualTo(ContentFailureKind.Forbidden));
            Assert.That(AdminSaveResult.Denied(PermissionLifecycleGuard.ApprovalRequiredMessage).FailureKind, Is.EqualTo(ContentFailureKind.Refused));
            Assert.That(AdminSaveResult.FieldDenied("no").FailureKind, Is.EqualTo(ContentFailureKind.Forbidden));
            Assert.That(AdminSaveResult.NotFound("no").FailureKind, Is.EqualTo(ContentFailureKind.NotFound));
            Assert.That(AdminSaveResult.NotSupported("no").FailureKind, Is.EqualTo(ContentFailureKind.NotSupported));
        });
    }

    [Test]
    public void AdminSaveResult_FailureKind_IsNoPartOfEqualityOrJson()
    {
        var plain = new AdminSaveResult(false, "no");
        var denied = AdminSaveResult.Denied("no");

        Assert.Multiple(() =>
        {
            Assert.That(denied, Is.EqualTo(plain));
            Assert.That(denied.GetHashCode(), Is.EqualTo(plain.GetHashCode()));
            Assert.That(denied.Equals(null), Is.False);
            Assert.That(denied, Is.Not.EqualTo(new AdminSaveResult(false, "other")));
            Assert.That(denied, Is.Not.EqualTo(new AdminSaveResult(true, "no")));
            Assert.That(denied, Is.Not.EqualTo(new AdminSaveResult(false, "no", "Title")));
            Assert.That(denied, Is.Not.EqualTo(new AdminSaveResult(false, "no", NodeId: Guid.NewGuid())));
            Assert.That(System.Text.Json.JsonSerializer.Serialize(denied), Does.Not.Contain("FailureKind"));
        });
    }
}
