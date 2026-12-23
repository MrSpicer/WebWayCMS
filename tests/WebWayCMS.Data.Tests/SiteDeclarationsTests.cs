using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteDeclarationsTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();

    [Test]
    public void Merge_Null_Throws()
        => Assert.That(() => SiteDeclarations.Merge(null!), Throws.ArgumentNullException);

    [Test]
    public void Merge_NothingUsable_IsEmpty()
        => Assert.That(SiteDeclarations.Merge([new SiteDefinition(Guid.Empty, "x", [], "s")]), Is.Empty);

    [Test]
    public void Merge_DeclarationsOfOneSite_AddUp()
    {
        var kinds = new Dictionary<string, SiteHostnameKind> { ["a.example.com"] = SiteHostnameKind.Public };
        var cultures = new[] { new SiteCultureDefinition("en-us", true) };

        var site = SiteDeclarations.Merge([
            new SiteDefinition(A, " ", [], "first.json") { PublicTheme = "First" },
            new SiteDefinition(A, "Name", ["a.example.com"], "second.json") { HostnameKinds = kinds, Cultures = cultures, AdminTheme = "Second" },
            new SiteDefinition(A, "Later", ["b.example.com"], "third.json") { Cultures = [new SiteCultureDefinition("fr", true)] }]).Single();

        Assert.Multiple(() =>
        {
            Assert.That(site.Source, Is.EqualTo("first.json"));
            Assert.That(site.Name, Is.EqualTo("Name"));
            Assert.That(site.Hostnames, Is.EqualTo(new[] { "a.example.com" }));
            Assert.That(site.HostnameKinds, Is.SameAs(kinds));
            Assert.That(site.Cultures, Is.SameAs(cultures));
            Assert.That(site.IsDefault, Is.True);
            Assert.That(site.PublicTheme, Is.EqualTo("First"));
            Assert.That(site.AdminTheme, Is.EqualTo("Second"));
        });
    }

    [Test]
    public void Merge_ExactlyOneDefault_TheFirstMarkedElseTheFirst()
    {
        var a = new SiteDefinition(A, null, [], "a");
        var b = new SiteDefinition(B, null, [], "b");

        Assert.Multiple(() =>
        {
            Assert.That(SiteDeclarations.Merge([a, b]).Select(s => s.IsDefault), Is.EqualTo(new[] { true, false }));
            Assert.That(SiteDeclarations.Merge([a, b, b with { IsDefault = true }]).Select(s => s.IsDefault), Is.EqualTo(new[] { false, true }));
            Assert.That(SiteDeclarations.Merge([a with { IsDefault = true }, b with { IsDefault = true }]).Select(s => s.IsDefault),
                Is.EqualTo(new[] { true, false }));
        });
    }
}
