using System.Reflection;

using Microsoft.AspNetCore.Mvc.ApplicationModels;

using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class AdminHostOnlyConventionTests
{
    [Test]
    public void Apply_RemovesOnlyTheMarkedControllers()
    {
        var type = typeof(TestController).GetTypeInfo();
        var marked = new ControllerModel(type, [new AdminHostOnlyAttribute()]);
        var plain = new ControllerModel(type, []);
        var application = new ApplicationModel { Controllers = { marked, plain } };

        new AdminHostOnlyConvention().Apply(application);

        Assert.That(application.Controllers, Is.EqualTo(new[] { plain }));
    }

    [Test]
    public void Apply_Null_Throws()
        => Assert.That(() => new AdminHostOnlyConvention().Apply(null!), Throws.ArgumentNullException);
}
