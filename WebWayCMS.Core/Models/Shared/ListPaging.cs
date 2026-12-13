using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services;

namespace WebWayCMS.Models.Shared;

/// <summary>
/// Where an admin list screen is: <see cref="Count"/> items shown from <see cref="Skip"/>, out of <see cref="Total"/>.
/// Rendered by the admin's shared <c>_ListPager</c> partial, which links to the previous and next pages with
/// <see cref="SkipQueryKey"/>/<see cref="TakeQueryKey"/>.
/// </summary>
public sealed record ListPaging(int Skip, int Take, int Total, int Count)
{
    /// <summary>The query key of the number of items before the page.</summary>
    public const string SkipQueryKey = "skip";

    /// <summary>The query key of the page size.</summary>
    public const string TakeQueryKey = "take";

    /// <summary>No items, first page.</summary>
    public static ListPaging Empty { get; } = new(0, ContentPaging.DefaultTake, 0, 0);

    /// <summary>Whether a page comes before this one.</summary>
    public bool HasPrevious => Skip > 0;

    /// <summary>Whether a page comes after this one.</summary>
    public bool HasNext => Skip + Count < Total;

    /// <summary>The paging of <paramref name="page"/>.</summary>
    public static ListPaging Of<T>(ContentPage<T> page) => new(page.Skip, page.Take, page.Total, page.Items.Count);

    /// <summary>The <see cref="SkipQueryKey"/>/<see cref="TakeQueryKey"/> values of <paramref name="query"/>, normalized (missing or unreadable: the first page, default size).</summary>
    public static (int Skip, int Take) FromQuery(IQueryCollection? query)
        => ContentPaging.Normalize(Read(query, SkipQueryKey, 0), Read(query, TakeQueryKey, ContentPaging.DefaultTake));

    private static int Read(IQueryCollection? query, string key, int fallback)
        => query != null && int.TryParse(query[key].FirstOrDefault(), out var value) ? value : fallback;
}
