using Microsoft.AspNetCore.Html;

using NUnit.Framework;

using WebWayCMS.Admin.Partials;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminRowModelTests
{
    [TestCase(false, false, true)]
    [TestCase(true, true, true)]
    [TestCase(true, false, false)]
    public void PublishToggle_OffersPublishUntilEverythingIsLive(bool published, bool pending, bool expected)
        => Assert.That(new RowPublishToggleModel("pages", Guid.NewGuid(), published) { HasPendingChanges = pending }.OffersPublish, Is.EqualTo(expected));

    [Test]
    public void RowMenu_HasADividerOnlyWhenSomethingIsAboveIt()
    {
        Func<object?, IHtmlContent> item = _ => HtmlString.Empty;
        var menu = new RowMenuModel("pages", "1", "Home") { ShowHistory = false };

        Assert.Multiple(() =>
        {
            Assert.That(menu.HasItemsAboveDivider, Is.False);
            Assert.That((menu with { ShowHistory = true }).HasItemsAboveDivider, Is.True);
            Assert.That((menu with { ItemsBefore = item }).HasItemsAboveDivider, Is.True);
            Assert.That((menu with { ItemsAfter = item }).HasItemsAboveDivider, Is.True);
        });
    }
}
