using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class VariantVersionCheckTests
{
    private static readonly ContentVariant Fr = new("fr", string.Empty);

    private static ContentVersion Version(string culture, int number)
        => new() { Culture = culture, Segment = string.Empty, VersionNumber = number };

    [Test]
    public void IsStale_NoExpectedVersion_IsNotStale()
        => Assert.That(VariantVersionCheck.IsStale(Version("fr", 3), null, Fr), Is.False);

    [Test]
    public void IsStale_OwnDraftAtTheExpectedVersion_IsNotStale()
        => Assert.That(VariantVersionCheck.IsStale(Version("fr", 3), 3, Fr), Is.False);

    [Test]
    public void IsStale_OwnDraftPastTheExpectedVersion_IsStale()
        => Assert.That(VariantVersionCheck.IsStale(Version("fr", 4), 3, Fr), Is.True);

    [Test]
    public void IsStale_AFallbackVersion_IsNeverStale()
        => Assert.That(VariantVersionCheck.IsStale(Version(string.Empty, 9), 3, Fr), Is.False);

    [Test]
    public void IsStale_NullVersion_Throws()
        => Assert.Throws<ArgumentNullException>(() => VariantVersionCheck.IsStale(null!, 3, Fr));
}
