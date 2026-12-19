using NUnit.Framework;

using WebWayCMS.Host.Tests.Startup;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class WebWayCmsModuleAttributeTests
{
    [Test]
    public void Ctor_NullType_Throws()
        => Assert.That(() => new WebWayCmsModuleAttribute(null!), Throws.ArgumentNullException);

    [Test]
    public void Ctor_KeepsTheModuleType()
        => Assert.That(new WebWayCmsModuleAttribute(typeof(OtherModule)).ModuleType, Is.EqualTo(typeof(OtherModule)));
}
