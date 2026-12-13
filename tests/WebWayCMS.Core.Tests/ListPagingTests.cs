using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

using NUnit.Framework;

using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ListPagingTests
{
    private static IQueryCollection Query(params (string Key, string Value)[] pairs)
        => new QueryCollection(pairs.ToDictionary(p => p.Key, p => new StringValues(p.Value)));

    [Test]
    public void FromQuery_ReadsSkipAndTake()
        => Assert.That(ListPaging.FromQuery(Query(("skip", "100"), ("take", "25"))), Is.EqualTo((100, 25)));

    [Test]
    public void FromQuery_MissingOrUnreadable_IsTheFirstDefaultPage()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ListPaging.FromQuery(null), Is.EqualTo((0, ContentPaging.DefaultTake)));
            Assert.That(ListPaging.FromQuery(Query()), Is.EqualTo((0, ContentPaging.DefaultTake)));
            Assert.That(ListPaging.FromQuery(Query(("skip", "x"), ("take", "y"))), Is.EqualTo((0, ContentPaging.DefaultTake)));
        });
    }

    [Test]
    public void FromQuery_Normalizes()
        => Assert.That(ListPaging.FromQuery(Query(("skip", "-4"), ("take", "5000"))), Is.EqualTo((0, ContentPaging.MaxTake)));

    [TestCase(0, 10, 25, 10, false, true)]
    [TestCase(10, 10, 25, 10, true, true)]
    [TestCase(20, 10, 25, 5, true, false)]
    [TestCase(0, 10, 3, 3, false, false)]
    public void HasPreviousAndHasNext(int skip, int take, int total, int count, bool previous, bool next)
    {
        var paging = new ListPaging(skip, take, total, count);

        Assert.That((paging.HasPrevious, paging.HasNext), Is.EqualTo((previous, next)));
    }

    [Test]
    public void Of_TakesThePagesPosition()
        => Assert.That(ListPaging.Of(new ContentPage<int>([1, 2], 9, 4, 2)), Is.EqualTo(new ListPaging(4, 2, 9, 2)));

    [Test]
    public void Empty_IsTheFirstPageOfNothing()
        => Assert.That(ListPaging.Empty, Is.EqualTo(new ListPaging(0, ContentPaging.DefaultTake, 0, 0)));
}
