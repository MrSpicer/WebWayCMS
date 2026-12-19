using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

using NUnit.Framework;

using WebWayCMS.Admin.Slots;

namespace WebWayCMS.Core.Tests.Slots;

[TestFixture]
public class PageHistorySlotTests
{
    [Test]
    public void PageHistorySlot_PassesTheEditorToItsView()
    {
        var context = new object();

        var component = new PageHistorySlotViewComponent
        {
            ViewComponentContext = new ViewComponentContext
            {
                ViewContext = new ViewContext
                {
                    HttpContext = new DefaultHttpContext(),
                    ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary())
                }
            }
        };

        var result = (ViewViewComponentResult)component.Invoke(AdminSlot.PageEditorActions, context);

        Assert.That((result.ViewName, result.ViewData!.Model), Is.EqualTo(("PageEditorActions", context)));
    }
}
