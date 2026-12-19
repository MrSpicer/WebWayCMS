using System.Globalization;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Admin.Partials;

/// <summary>The admin lists' pager links.</summary>
public static class ListPagerUrls
{
    /// <summary>The current list from <paramref name="skip"/> on: the request's other query values (filters) are kept.</summary>
    public static string PageUrl(HttpRequest request, ListPaging paging, int skip)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(paging);

        var query = request.Query
            .Where(q => !string.Equals(q.Key, ListPaging.SkipQueryKey, StringComparison.OrdinalIgnoreCase)
                     && !string.Equals(q.Key, ListPaging.TakeQueryKey, StringComparison.OrdinalIgnoreCase))
            .SelectMany(q => q.Value.Select(v => new KeyValuePair<string, string?>(q.Key, v)))
            .ToList();
        if (skip > 0)
            query.Add(new(ListPaging.SkipQueryKey, skip.ToString(CultureInfo.InvariantCulture)));
        if (paging.Take != ContentPaging.DefaultTake)
            query.Add(new(ListPaging.TakeQueryKey, paging.Take.ToString(CultureInfo.InvariantCulture)));
        return QueryHelpers.AddQueryString(request.PathBase + request.Path, query);
    }
}
