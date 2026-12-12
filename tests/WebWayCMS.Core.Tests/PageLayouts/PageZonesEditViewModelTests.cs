using NUnit.Framework;

using WebWayCMS.Models.ContentZone;

namespace WebWayCMS.Core.Tests.PageLayouts;

[TestFixture]
public class PageZonesEditViewModelTests
{
    [Test]
    public void Labels_FollowTheRootType()
    {
        var page = new PageZonesEditViewModel();
        var layout = new PageZonesEditViewModel { ContentType = "PageLayouts" };

        Assert.Multiple(() =>
        {
            Assert.That(page.ContentType, Is.EqualTo("pages"));
            Assert.That(page.IsLayout, Is.False);
            Assert.That(page.KindLabel, Is.EqualTo("page"));
            Assert.That(page.ListLabel, Is.EqualTo("Pages"));
            Assert.That(layout.IsLayout, Is.True);
            Assert.That(layout.KindLabel, Is.EqualTo("page layout"));
            Assert.That(layout.ListLabel, Is.EqualTo("Page Layouts"));
        });
    }
}
