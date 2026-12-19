using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Admin.Slots;

namespace WebWayCMS.Core.Tests.Slots;

[TestFixture]
public class AdminSlotTests
{
    private sealed class FirstComponent : ViewComponent;

    private sealed class SecondComponent : ViewComponent;

    [Test]
    public void AddAdminSlot_KeepsTheRegistrationOrder_AndRefusesNull()
    {
        var services = new ServiceCollection()
            .AddAdminSlot<FirstComponent>(AdminSlot.PageEditorActions)
            .AddAdminSlot<SecondComponent>(AdminSlot.Head);

        Assert.Multiple(() =>
        {
            Assert.That(services.BuildServiceProvider().GetServices<AdminSlotContribution>(), Is.EqualTo(new[]
            {
                new AdminSlotContribution(AdminSlot.PageEditorActions, typeof(FirstComponent)),
                new AdminSlotContribution(AdminSlot.Head, typeof(SecondComponent))
            }));
            Assert.That(() => AdminSlotServiceCollectionExtensions.AddAdminSlot<FirstComponent>(null!, AdminSlot.Head), Throws.ArgumentNullException);
        });
    }
}
