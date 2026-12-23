using WebWayCMS.Data.Models;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Admin.RecycleBin;

/// <summary>The Recycle Bin widget's list: a page of entries, the type filter, and a restore that asks for a parent.</summary>
public sealed class RecycleBinListViewModel
{
    public required IReadOnlyList<RecycleBinEntryDTO> Entries { get; init; }

    public required ListPaging Paging { get; init; }

    /// <summary>The content types in the bin, with the name shown for each.</summary>
    public required IReadOnlyList<(string Key, string Name)> Types { get; init; }

    public string? TypeFilter { get; init; }

    /// <summary>Who deleted each entry, by user id.</summary>
    public required IReadOnlyDictionary<string, string> DeletedByNames { get; init; }

    /// <summary>The page URL without a query: the filter form's target and the clear link.</summary>
    public required string ListUrl { get; init; }

    /// <summary>The page URL with its query: where the forms come back to.</summary>
    public required string CurrentUrl { get; init; }

    /// <summary>Whether the user may empty the bin.</summary>
    public bool CanEmpty { get; init; }

    /// <summary>The entry whose restore asks where it goes, and the choices; null otherwise.</summary>
    public RecycleBinEntryDTO? Restoring { get; init; }

    public RecycleBinRestoreOptions RestoreOptions { get; init; } = RecycleBinRestoreOptions.None;

    /// <summary>The name shown for <paramref name="contentType"/>.</summary>
    public string TypeName(string contentType)
        => Types.FirstOrDefault(t => string.Equals(t.Key, contentType, StringComparison.OrdinalIgnoreCase)).Name ?? contentType;
}
