using System.Text.Json.Serialization;

namespace WebWayCMS.ContentApi.Models;

/// <summary>Where a restored item goes when its parent is gone.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RestoreDeletedRequest(Guid? NewParentId = null, bool ToTopLevel = false);
