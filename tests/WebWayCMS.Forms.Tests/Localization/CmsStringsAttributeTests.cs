using NUnit.Framework;

using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Forms.Tests.Localization;

[TestFixture]
public class CmsStringsAttributeTests
{
    [Test]
    public void Ctor_BaseName_IsKept()
        => Assert.That(new CmsStringsAttribute("A.Resources.B").BaseName, Is.EqualTo("A.Resources.B"));

    [Test]
    public void Ctor_NullBaseName_Throws()
        => Assert.That(() => new CmsStringsAttribute(null!), Throws.ArgumentNullException);
}
