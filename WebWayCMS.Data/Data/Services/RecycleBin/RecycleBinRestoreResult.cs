namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>What a recycle bin restore did.</summary>
/// <param name="Success">Whether the entry came back.</param>
/// <param name="ErrorMessage">Why it did not.</param>
/// <param name="Notice">What the restore changed (a slug that was taken), when it succeeded.</param>
/// <param name="NeedsParent">The item's parent no longer exists: the restore must name a new one.</param>
/// <param name="NodeId">The restored item.</param>
public sealed record RecycleBinRestoreResult(
    bool Success, string? ErrorMessage = null, string? Notice = null, bool NeedsParent = false, Guid? NodeId = null);
