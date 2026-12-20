using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteHostnameKindsTests
{
    private static readonly Dictionary<string, SiteHostnameKind> Existing = new()
    {
        ["www.example.com"] = SiteHostnameKind.Public,
        ["admin.example.com"] = SiteHostnameKind.Admin
    };

    [Test]
    public void Resolve_KeepsExistingKinds_AndNeverOpensTheAdminOnANewName()
    {
        var (kinds, error) = SiteHostnameKinds.Resolve(["WWW.example.com", "admin.example.com", "new.example.com", "new.example.com", "not a host"], null, Existing, kindsInUse: true);

        Assert.Multiple(() =>
        {
            Assert.That(error, Is.Null);
            Assert.That(kinds["WWW.example.com"], Is.EqualTo(SiteHostnameKind.Public));
            Assert.That(kinds["admin.example.com"], Is.EqualTo(SiteHostnameKind.Admin));
            Assert.That(kinds["new.example.com"], Is.EqualTo(SiteHostnameKind.Public));
            Assert.That(kinds["not a host"], Is.EqualTo(SiteHostnameKind.Public));
        });
    }

    [Test]
    public void Resolve_WhereNoKindsAreUsed_ANewNameServesBoth()
        => Assert.That(SiteHostnameKinds.Resolve(["a.example.com"], null, new Dictionary<string, SiteHostnameKind>(), kindsInUse: false).Kinds["a.example.com"],
            Is.EqualTo(SiteHostnameKind.Both));

    [Test]
    public void Resolve_RequestedKinds_AreUsed()
    {
        var (kinds, error) = SiteHostnameKinds.Resolve(["www.example.com", "b.example.com"], [" both ", "ADMIN"], Existing, kindsInUse: true);

        Assert.Multiple(() =>
        {
            Assert.That(error, Is.Null);
            Assert.That(kinds["www.example.com"], Is.EqualTo(SiteHostnameKind.Both));
            Assert.That(kinds["b.example.com"], Is.EqualTo(SiteHostnameKind.Admin));
        });
    }

    [TestCase("Public", "Admin")]
    [TestCase("Nope")]
    [TestCase("1")]
    public void Resolve_BadRequest_IsAnError(params string[] requested)
        => Assert.That(SiteHostnameKinds.Resolve(["www.example.com"], requested, Existing, kindsInUse: true).ErrorMessage, Is.Not.Null);

    [Test]
    public void Resolve_NullArguments()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SiteHostnameKinds.Resolve(["www.example.com"], [null!], Existing, true).ErrorMessage, Is.Not.Null);
            Assert.That(() => SiteHostnameKinds.Resolve(null!, null, Existing, true), Throws.ArgumentNullException);
            Assert.That(() => SiteHostnameKinds.Resolve([], null, null!, true), Throws.ArgumentNullException);
        });
    }
}
