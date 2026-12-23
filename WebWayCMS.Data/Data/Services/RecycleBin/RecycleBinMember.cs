namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>A node a delete takes: the deleted item at depth 0, or something that goes with it.</summary>
public sealed record RecycleBinMember(Guid NodeId, int Depth);
