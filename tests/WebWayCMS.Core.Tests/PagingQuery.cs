using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace WebWayCMS.Core.Tests;

/// <summary>An admin list query asking for one page.</summary>
internal static class PagingQuery
{
    public static IQueryCollection For(int skip, int take)
        => new QueryCollection(new Dictionary<string, StringValues> { ["skip"] = skip.ToString(), ["take"] = take.ToString() });
}
