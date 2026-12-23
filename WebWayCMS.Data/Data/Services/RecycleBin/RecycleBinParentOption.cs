namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>An item a restore may place an entry under, by the title of its current draft.</summary>
public sealed record RecycleBinParentOption(Guid NodeId, string Title, string ContentTypeKey);
