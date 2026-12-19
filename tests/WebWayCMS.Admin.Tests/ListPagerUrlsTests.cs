using Microsoft.AspNetCore.Http;

using NUnit.Framework;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ListPagerUrlsTests
{
    private static HttpRequest Request(string query)
    {
        var request = new DefaultHttpContext().Request;
        request.PathBase = "/cms";
        request.Path = "/wadmin/articles";
        request.QueryString = new QueryString(query);
        return request;
    }

    [Test]
    public void PageUrl_KeepsTheFilters_AndReplacesThePaging()
    {
        var first = ListPagerUrls.PageUrl(Request("?list=a&skip=50&take=50"), Paging(ContentPaging.DefaultTake), 0);
        var next = ListPagerUrls.PageUrl(Request("?list=a&skip=50"), Paging(ContentPaging.DefaultTake + 5), 100);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo("/cms/wadmin/articles?list=a"));
            Assert.That(next, Is.EqualTo($"/cms/wadmin/articles?list=a&skip=100&take={ContentPaging.DefaultTake + 5}"));
        });
    }

    [Test]
    public void PageUrl_Null_Throws()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => ListPagerUrls.PageUrl(null!, Paging(10), 0), Throws.ArgumentNullException);
            Assert.That(() => ListPagerUrls.PageUrl(Request(""), null!, 0), Throws.ArgumentNullException);
        });
    }

    private static ListPaging Paging(int take) => new(50, take, 200, take);
}
