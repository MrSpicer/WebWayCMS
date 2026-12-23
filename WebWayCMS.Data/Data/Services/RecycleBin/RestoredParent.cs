namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>Where a restored item goes when its parent is gone: under <see cref="NodeId"/>, or at the top level (null).</summary>
public sealed record RestoredParent(Guid? NodeId);
