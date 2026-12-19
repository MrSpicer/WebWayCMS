using System.Globalization;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class CultureAdminVariantAxisTests
{
    [Test]
    public void Constructor_Null_Throws()
        => Assert.That(() => new CultureAdminVariantAxis(null!), Throws.ArgumentNullException);

    [Test]
    public void GetOptions_ListsTheCulturesInOrder_TheDefaultOneAsTheBareVariant()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("fr-ca", false, 2), new SiteCultureInfo("not a culture!", false, 3), new SiteCultureInfo("en-us", true, 1), new SiteCultureInfo("", false, 4)]);
        var axis = new CultureAdminVariantAxis(site);

        var options = axis.GetOptions();

        Assert.Multiple(() =>
        {
            Assert.That(axis.Name, Is.EqualTo("culture"));
            Assert.That(axis.Label, Is.EqualTo("Language"));
            Assert.That(options.Select(o => o.Value), Is.EqualTo(new[] { "", "fr-ca", "not a culture!", "" }));
            Assert.That(options[0].Label, Is.EqualTo($"Default ({new CultureInfo("en-us").DisplayName})"));
            Assert.That(options[1].Label, Is.EqualTo(new CultureInfo("fr-ca").DisplayName));
            Assert.That(options[2].Label, Is.EqualTo("not a culture!"), "an unknown tag names itself");
        });
    }
}
