using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests.ContentWriting;

[TestFixture]
public class ContentHandlerServiceCollectionExtensionsTests
{
    [Test]
    public void AddContentWriteHandler_ForwardsTheScopedHandler()
    {
        using var provider = new ServiceCollection().AddContentWriteHandler<MinimalHandler>().BuildServiceProvider();
        using var scope = provider.CreateScope();

        var handler = scope.ServiceProvider.GetRequiredService<IContentWriteHandler>();

        Assert.Multiple(() =>
        {
            Assert.That(handler, Is.SameAs(scope.ServiceProvider.GetRequiredService<MinimalHandler>()));
            Assert.That(scope.ServiceProvider.GetService<IAdminCrudHandler>(), Is.Null);
        });
    }

    [Test]
    public void AddAdminCrudHandler_ForwardsTheScopedHandler_AndIsNoWriteHandler()
    {
        using var provider = new ServiceCollection().AddAdminCrudHandler<MinimalHandler>().BuildServiceProvider();
        using var scope = provider.CreateScope();

        var handler = scope.ServiceProvider.GetRequiredService<IAdminCrudHandler>();

        Assert.Multiple(() =>
        {
            Assert.That(handler, Is.SameAs(scope.ServiceProvider.GetRequiredService<MinimalHandler>()));
            Assert.That(scope.ServiceProvider.GetService<IContentWriteHandler>(), Is.Null);
        });
    }

    [Test]
    public void NullServices_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => default(IServiceCollection)!.AddContentWriteHandler<MinimalHandler>(), Throws.ArgumentNullException);
            Assert.That(() => default(IServiceCollection)!.AddAdminCrudHandler<MinimalHandler>(), Throws.ArgumentNullException);
        });
    }
}
