using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>The kernel's declarations: content actions, named permissions, default rules and reserved holders.</summary>
[TestFixture]
public class PermissionDeclarationTests
{
    [Test]
    public void ContentPermissions_AreDistinctContentActions()
    {
        var keys = ContentPermissions.Definitions.Select(d => d.Key).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(keys, Has.Count.EqualTo(15));
            Assert.That(keys, Is.Unique);
            Assert.That(ContentPermissions.Definitions.All(d => d.Kind == PermissionKind.ContentAction && d.Module == "Kernel"));
            Assert.That(keys, Does.Contain(ContentPermissions.ApproveOwn).And.Contain(ContentPermissions.RestoreDeleted).And.Contain(ContentPermissions.Purge).And.Contain(ContentPermissions.Redact));
        });
    }

    [Test]
    public void KernelPermissions_GiveAdminEverythingAndEditorsTheirContentRights()
    {
        Assert.Multiple(() =>
        {
            Assert.That(KernelPermissions.Definitions.Select(d => d.Key), Is.EqualTo(new[] { KernelPermissions.ManageSettings, KernelPermissions.UseAdmin, KernelPermissions.EmptyRecycleBin }));
            Assert.That(KernelPermissions.DefaultRules, Has.One.EqualTo(new PermissionDefaultRule(UserProfileRules.AdminRole, ContentPermissions.All)));
            var editor = KernelPermissions.DefaultRules.Where(r => r.RoleName == UserProfileRules.EditorRole).Select(r => r.Permission).ToList();
            Assert.That(editor, Does.Contain(ContentPermissions.Publish).And.Contain(ContentPermissions.Create).And.Contain(KernelPermissions.UseAdmin).And.Contain(ContentPermissions.RestoreDeleted));
            Assert.That(editor, Does.Not.Contain(ContentPermissions.Delete).And.Not.Contain(ContentPermissions.Approve).And.Not.Contain(ContentPermissions.Purge));
            Assert.That(KernelPermissions.DefaultRules.Where(r => r.Effect == PermissionEffect.Allow)
                .All(r => r.TargetKind == PermissionTargetKind.Everything && r.TargetKey == null));
            Assert.That(KernelPermissions.DefaultRules.Where(r => r.Effect == PermissionEffect.Deny), Is.EqualTo(
                new[] { "contenttypes", "widgets", "pagetypes", "formcomponents", "cmsroutes" }.Select(type => new PermissionDefaultRule(
                    UserProfileRules.EditorRole, ContentPermissions.All, PermissionEffect.Deny, PermissionTargetKind.ContentType, type))));
        });
    }

    [TestCase("Everyone", true)]
    [TestCase(" signed-in USERS ", true)]
    [TestCase("Editor", false)]
    [TestCase(null, false)]
    public void PermissionHolders_IsReserved(string? name, bool reserved) => Assert.That(PermissionHolders.IsReserved(name), Is.EqualTo(reserved));

    [Test]
    public void PermissionDefinition_KeepsItsValues()
    {
        var definition = new PermissionDefinition("users.manage", "Manage users", PermissionKind.Named, "Accounts");
        Assert.That((definition.Key, definition.DisplayName, definition.Kind, definition.Module),
            Is.EqualTo(("users.manage", "Manage users", PermissionKind.Named, "Accounts")));
    }

    [TestCase("", "Name", "Module")]
    [TestCase("key", " ", "Module")]
    [TestCase("key", "Name", "")]
    [TestCase("*", "Name", "Module")]
    [TestCase("a key", "Name", "Module")]
    public void PermissionDefinition_InvalidValues_Throw(string key, string name, string module)
        => Assert.That(() => new PermissionDefinition(key, name, PermissionKind.Named, module), Throws.InstanceOf<ArgumentException>());

    [Test]
    public void PermissionDefinition_LongKey_Throws()
        => Assert.That(() => new PermissionDefinition(new string('k', 129), "Name", PermissionKind.Named, "M"), Throws.ArgumentException);
}
