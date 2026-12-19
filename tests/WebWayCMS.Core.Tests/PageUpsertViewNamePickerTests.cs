using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Forms;
using WebWayCMS.Models.Page;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class PageUpsertViewNamePickerTests
{
    [Test]
    public void ViewName_IsAViewPickerThatTheScriptFills()
    {
        // The views belong to the page type, so no widget's views may stand in for them.
        var field = FormPropertyBuilder.BuildPropertyInfos(typeof(PageUpsertViewModel)).Single(p => p.Name == nameof(PageUpsertViewModel.ViewName));

        Assert.Multiple(() =>
        {
            Assert.That(field.EditorType, Is.EqualTo(EditorType.ViewPicker));
            Assert.That(field.OptionsFromScript, Is.True);
            Assert.That(field.ViewComponentName, Is.Empty);
        });
    }
}
