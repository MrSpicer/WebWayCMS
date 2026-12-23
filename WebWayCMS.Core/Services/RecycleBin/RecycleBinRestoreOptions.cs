using WebWayCMS.Data.Services.RecycleBin;

namespace WebWayCMS.Services.RecycleBin;

/// <summary>
/// Where an entry may be restored when its parent is gone (<see cref="NeedsParent"/>): under one of
/// <see cref="Parents"/>, or at the top level when <see cref="AllowsRoot"/>.
/// </summary>
public sealed record RecycleBinRestoreOptions(bool NeedsParent, bool AllowsRoot, IReadOnlyList<RecycleBinParentOption> Parents)
{
    public static RecycleBinRestoreOptions None { get; } = new(false, false, []);
}
