namespace WebWayCMS.Services.ContentOperations;

/// <summary>An item restored from the recycle bin (as an unpublished draft), and a note such as a slug that was taken and changed.</summary>
public sealed record RestoredContent(Guid NodeId, string? Notice);
