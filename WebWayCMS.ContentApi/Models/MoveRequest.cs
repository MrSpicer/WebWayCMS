using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace WebWayCMS.ContentApi.Models;

/// <summary>Where an item moves to.</summary>
/// <param name="ParentType">The new parent's content type.</param>
/// <param name="ParentId">The new parent.</param>
/// <param name="Position">Its place among the children, from 0, when they are ordered; last when left out.</param>
/// <param name="ExpectedVersionNumber">The version number last read; the move is refused when the item has moved past it.</param>
/// <param name="Relation">The relation that places it there, needed only when there are several.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MoveRequest(
    [Required] string? ParentType, [Required] Guid? ParentId, int? Position = null, int? ExpectedVersionNumber = null, string? Relation = null);
