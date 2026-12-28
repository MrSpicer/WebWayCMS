using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace WebWayCMS.ContentApi.Models;

/// <summary>The new order: every child's id, once.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReorderRequest([Required] IReadOnlyList<Guid>? OrderedIds);
