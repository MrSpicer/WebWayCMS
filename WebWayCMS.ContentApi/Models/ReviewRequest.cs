using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace WebWayCMS.ContentApi.Models;

/// <summary>A step in the review of a draft.</summary>
/// <param name="Action"><c>submit</c>, <c>approve</c> or <c>reject</c>.</param>
/// <param name="Reason">Why a draft is rejected; kept in its change note.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviewRequest([Required] string? Action, string? Reason = null);
