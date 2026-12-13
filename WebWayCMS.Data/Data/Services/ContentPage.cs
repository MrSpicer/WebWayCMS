namespace WebWayCMS.Data.Services;

/// <summary>One page of a list: <paramref name="Items"/> starting at <paramref name="Skip"/>, out of <paramref name="Total"/>.</summary>
/// <param name="Items">The items on this page (at most <paramref name="Take"/>).</param>
/// <param name="Total">How many items the whole list has.</param>
/// <param name="Skip">How many items come before this page.</param>
/// <param name="Take">The page size asked for.</param>
public sealed record ContentPage<T>(IReadOnlyList<T> Items, int Total, int Skip, int Take)
{
    /// <summary>Pages an in-memory list (<paramref name="skip"/>/<paramref name="take"/> normalized by <see cref="ContentPaging.Normalize"/>).</summary>
    public static ContentPage<T> From(IEnumerable<T> all, int skip, int take)
    {
        (skip, take) = ContentPaging.Normalize(skip, take);
        var list = all as IReadOnlyCollection<T> ?? all.ToList();
        return new ContentPage<T>(list.Skip(skip).Take(take).ToList(), list.Count, skip, take);
    }

    /// <summary>This page with its items mapped by <paramref name="map"/>.</summary>
    public ContentPage<TResult> Select<TResult>(Func<T, TResult> map)
        => new(Items.Select(map).ToList(), Total, Skip, Take);
}
