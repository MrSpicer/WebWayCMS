using NUnit.Framework;

using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class ContentPageTests
{
    [TestCase(-1, 0, 0, ContentPaging.DefaultTake)]
    [TestCase(3, -5, 3, ContentPaging.DefaultTake)]
    [TestCase(0, 10, 0, 10)]
    [TestCase(0, 1000, 0, ContentPaging.MaxTake)]
    public void Normalize_ClampsSkipAndTake(int skip, int take, int expectedSkip, int expectedTake)
        => Assert.That(ContentPaging.Normalize(skip, take), Is.EqualTo((expectedSkip, expectedTake)));

    [Test]
    public void From_PagesAList()
    {
        var page = ContentPage<int>.From([1, 2, 3, 4, 5], 1, 2);

        Assert.Multiple(() =>
        {
            Assert.That(page.Items, Is.EqualTo(new[] { 2, 3 }));
            Assert.That((page.Total, page.Skip, page.Take), Is.EqualTo((5, 1, 2)));
        });
    }

    [Test]
    public void From_PagesAnEnumerable_AndNormalizes()
    {
        var page = ContentPage<int>.From(new[] { 1, 2, 3 }.Where(_ => true), -2, 0);

        Assert.Multiple(() =>
        {
            Assert.That(page.Items, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That((page.Total, page.Skip, page.Take), Is.EqualTo((3, 0, ContentPaging.DefaultTake)));
        });
    }

    [Test]
    public void Select_MapsTheItems_KeepingThePaging()
    {
        var page = new ContentPage<int>([1, 2], 9, 4, 2).Select(i => i * 10);

        Assert.Multiple(() =>
        {
            Assert.That(page.Items, Is.EqualTo(new[] { 10, 20 }));
            Assert.That((page.Total, page.Skip, page.Take), Is.EqualTo((9, 4, 2)));
        });
    }
}
