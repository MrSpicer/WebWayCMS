using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminNavigationGroupsTests
{
    [Test]
    public void IsAdvanced_MatchesTheAdvancedKeysCaseInsensitively()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AdminNavigationGroups.IsAdvanced("widgets"), Is.True);
            Assert.That(AdminNavigationGroups.IsAdvanced("ContentZoneItems"), Is.True);
            Assert.That(AdminNavigationGroups.IsAdvanced("pages"), Is.False);
            Assert.That(AdminNavigationGroups.IsAdvanced(null), Is.False);
            Assert.That(AdminNavigationGroups.AdvancedContentTypeKeys, Has.Count.EqualTo(6));
        });
    }
}
