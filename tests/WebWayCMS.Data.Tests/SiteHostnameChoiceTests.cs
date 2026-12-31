using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

/// <summary>Which host name a site's links use.</summary>
[TestFixture]
public class SiteHostnameChoiceTests
{
    private static SiteHostnameDTO Name(string hostname, SiteHostnameKind kind = SiteHostnameKind.Both, bool primary = false)
        => new() { Hostname = hostname, Kind = kind, IsPrimary = primary };

    private static (string? Primary, string? Public, string? Admin) Choose(params SiteHostnameDTO[] names)
        => (SiteHostnameChoice.Primary(names), SiteHostnameChoice.Public(names), SiteHostnameChoice.Admin(names));

    [Test]
    public void NoNames_ChooseNone() => Assert.That(Choose(), Is.EqualTo(((string?)null, (string?)null, (string?)null)));

    [Test]
    public void NamesThatServeBoth_HaveNoAdminName()
        => Assert.That(Choose(Name("a.test"), Name("b.test", primary: true)), Is.EqualTo(((string?)"b.test", (string?)"b.test", (string?)null)));

    [Test]
    public void APublicPrimary_LeavesTheAdminToTheAdminName_ThenToOneThatServesBoth()
        => Assert.Multiple(() =>
        {
            Assert.That(Choose(Name("www.test", SiteHostnameKind.Public, true), Name("all.test"), Name("cms.test", SiteHostnameKind.Admin)),
                Is.EqualTo(((string?)"www.test", (string?)"www.test", (string?)"cms.test")));
            Assert.That(Choose(Name("www.test", SiteHostnameKind.Public, true), Name("all.test")).Admin, Is.EqualTo("all.test"));
            Assert.That(Choose(Name("www.test", SiteHostnameKind.Public, true)).Admin, Is.Null);
        });

    [Test]
    public void AnAdminPrimary_IsNotAPagesName()
        => Assert.That(Choose(Name("cms.test", SiteHostnameKind.Admin, true), Name("www.test", SiteHostnameKind.Public)),
            Is.EqualTo(((string?)"cms.test", (string?)"www.test", (string?)"cms.test")));
}
