using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tests.Tokens;

/// <summary>How a token's permission list is stored, read back and shown.</summary>
[TestFixture]
public class ApiTokenRulesTests
{
    private static readonly IReadOnlyList<PermissionDefinition> Catalogue =
    [
        new(ContentPermissions.View, "View", PermissionKind.ContentAction, "Kernel"),
        new("logs.view", "View logs", PermissionKind.Named, "Logging"),
    ];

    [Test]
    public void FormatAndParse_RoundTrip_NullIsFullAccess()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ApiTokenRules.FormatPermissions(null), Is.Null);
            Assert.That(ApiTokenRules.FormatPermissions([" a ", "A", " ", "b"]), Is.EqualTo("a b"));
            Assert.That(ApiTokenRules.FormatPermissions([]), Is.Empty);
            Assert.That(ApiTokenRules.ParsePermissions(null), Is.Null);
            Assert.That(ApiTokenRules.ParsePermissions(" a  b "), Is.EqualTo(new[] { "a", "b" }));
            Assert.That(ApiTokenRules.ReadOnlyPermissions, Is.EqualTo(new[] { ContentPermissions.View }));
        });
    }

    [Test]
    public void Describe_NamesFullAccess_ReadOnly_OrThePermissions()
    {
        static string Upper(string text) => text.ToUpperInvariant();

        Assert.Multiple(() =>
        {
            Assert.That(ApiTokenAccess.Describe(new ApiTokenDTO(), Catalogue, Upper), Is.EqualTo("FULL ACCESS"));
            Assert.That(ApiTokenAccess.Describe(new ApiTokenDTO { Permissions = "CONTENT.VIEW" }, Catalogue, Upper), Is.EqualTo("READ ONLY"));
            Assert.That(ApiTokenAccess.Describe(new ApiTokenDTO { Permissions = "logs.view gone.permission" }, Catalogue, Upper),
                Is.EqualTo("VIEW LOGS, gone.permission"), "a key the catalogue no longer lists is shown as is");
            Assert.That(() => ApiTokenAccess.Describe(null!, Catalogue, Upper), Throws.ArgumentNullException);
            Assert.That(() => ApiTokenAccess.Describe(new ApiTokenDTO(), null!, Upper), Throws.ArgumentNullException);
            Assert.That(() => ApiTokenAccess.Describe(new ApiTokenDTO(), Catalogue, null!), Throws.ArgumentNullException);
        });
    }
}
