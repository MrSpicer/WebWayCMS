using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Users;

namespace WebWayCMS.UserManagement.Tests;

/// <summary>The query of a role's permission matrix: role, tab and scope.</summary>
[TestFixture]
public class RolePermissionsRoutesTests
{
    [Test]
    public void RolePermissionsUrl_LeavesTheDefaultsOut()
    {
        Assert.Multiple(() =>
        {
            Assert.That(UserManagementRoutes.RolePermissionsUrl("/wadmin/roles", "Signed-in users"),
                Is.EqualTo("/wadmin/roles?role=Signed-in%20users"));
            Assert.That(UserManagementRoutes.RolePermissionsUrl("", "Editor", PermissionMatrixTab.Fields, PermissionRuleScope.System),
                Is.EqualTo("/?role=Editor&tab=fields&scope=global"));
            Assert.That(UserManagementRoutes.RolePermissionsUrl("/r", "Editor", scope: PermissionRuleScope.Tenant),
                Is.EqualTo("/r?role=Editor&scope=tenant"));
        });
    }

    [TestCase("widgets", PermissionMatrixTab.Widgets)]
    [TestCase("PageTypes", PermissionMatrixTab.PageTypes)]
    [TestCase("named", PermissionMatrixTab.Named)]
    [TestCase("3", PermissionMatrixTab.ContentTypes)]
    [TestCase("99", PermissionMatrixTab.ContentTypes)]
    [TestCase("nonsense", PermissionMatrixTab.ContentTypes)]
    [TestCase(null, PermissionMatrixTab.ContentTypes)]
    public void ParseTab_ReadsATabName(string? value, PermissionMatrixTab expected)
        => Assert.That(UserManagementRoutes.ParseTab(value), Is.EqualTo(expected));

    [TestCase(" Tenant ", PermissionRuleScope.Tenant)]
    [TestCase("global", PermissionRuleScope.System)]
    [TestCase("site", PermissionRuleScope.Site)]
    [TestCase("other", PermissionRuleScope.Site)]
    [TestCase(null, PermissionRuleScope.Site)]
    public void ParseScope_ReadsAScopeName(string? value, PermissionRuleScope expected)
        => Assert.That(UserManagementRoutes.ParseScope(value), Is.EqualTo(expected));

    [Test]
    public void ScopeName_NamesEachScope()
    {
        Assert.Multiple(() =>
        {
            Assert.That(UserManagementRoutes.ScopeName(PermissionRuleScope.System), Is.EqualTo("global"));
            Assert.That(UserManagementRoutes.ScopeName(PermissionRuleScope.Tenant), Is.EqualTo("tenant"));
            Assert.That(UserManagementRoutes.ScopeName(PermissionRuleScope.Site), Is.EqualTo("site"));
        });
    }
}
