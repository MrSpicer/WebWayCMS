using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

public static class HiddenContentExtensions
{
    /// <summary>
    /// The items not marked Hidden (<see cref="ContentNode.IsHidden"/>): what a public list shows. A read by id, slug or URL
    /// still returns a hidden item, so filter a list only, never an item the editor picked.
    /// </summary>
    public static IEnumerable<T> WithoutHidden<T>(this IEnumerable<T> items)
        where T : IVersionedContent
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.Where(i => !i.IsHidden());
    }

    /// <summary>Whether the item is marked Hidden; false for a version read without its node.</summary>
    public static bool IsHidden(this IVersionedContent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Version.Node?.IsHidden ?? false;
    }
}
