using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>A page of recycle bin entries (with their members) and how many match in all.</summary>
public sealed record RecycleBinPage(IReadOnlyList<RecycleBinEntryDTO> Entries, int Total);
