using System.Text.Json.Serialization;

namespace WebWayCMS.ContentApi.Models;

/// <param name="ExpectedVersionNumber">The version number last read; the restore is refused when the item has moved past it.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RestoreVersionRequest(int? ExpectedVersionNumber = null);
