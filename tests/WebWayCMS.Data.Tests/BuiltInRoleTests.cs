using NUnit.Framework;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class BuiltInRoleTests
{
    [TestCase("admin", true)]
    [TestCase("User", true)]
    [TestCase("Author", false)]
    [TestCase(null, false)]
    public void IsBuiltInRole_IgnoresCase(string? role, bool expected)
        => Assert.That(UserProfileRules.IsBuiltInRole(role), Is.EqualTo(expected));

    [Test]
    public void AdminOrEditor_IsANewArrayEachTime()
    {
        var first = UserProfileRules.AdminOrEditor;

        Assert.That(first, Is.EqualTo(new[] { "Admin", "Editor" }).And.Not.SameAs(UserProfileRules.AdminOrEditor));
    }
}
