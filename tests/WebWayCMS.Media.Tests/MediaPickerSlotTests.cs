using Microsoft.AspNetCore.Mvc.ViewComponents;

using NUnit.Framework;

using WebWayCMS.Admin.Slots;
using WebWayCMS.Media;

namespace WebWayCMS.Core.Tests.Slots;

[TestFixture]
public class MediaPickerSlotTests
{
    [Test]
    public void Invoke_RendersTheSlotsView()
        => Assert.That(((ViewViewComponentResult)new MediaPickerSlotViewComponent().Invoke(AdminSlot.FormScripts, null)).ViewName, Is.EqualTo("FormScripts"));
}
