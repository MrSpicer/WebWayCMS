using NUnit.Framework;

using WebWayCMS.Pages;

namespace WebWayCMS.Core.Tests.PageLayouts;

[TestFixture]
public class ResolvedPageLayoutTests
{
    [Test]
    public void ViewPath_IsTheSharedLayoutFile()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new ResolvedPageLayout(Guid.NewGuid(), "_LayoutAdmin").ViewPath, Is.EqualTo("/Views/Shared/_LayoutAdmin.cshtml"));
            Assert.That(ResolvedPageLayout.PathFor("_Layout"), Is.EqualTo("/Views/Shared/_Layout.cshtml"));
        });
    }

    [TestCase("/Views/Shared/_Layout.cshtml", "_Layout")]
    [TestCase(@"Views\Shared\_LayoutAdmin.cshtml", "_LayoutAdmin")]
    [TestCase(null, null)]
    [TestCase(" ", null)]
    public void NameOf_IsTheFileNameWithoutExtension(string? path, string? expected)
    {
        Assert.That(ResolvedPageLayout.NameOf(path), Is.EqualTo(expected));
    }
}
