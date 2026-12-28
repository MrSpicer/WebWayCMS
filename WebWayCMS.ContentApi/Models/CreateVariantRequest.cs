using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace WebWayCMS.ContentApi.Models;

/// <summary>The translation to start.</summary>
/// <param name="Culture">Its culture, a BCP 47 tag the site has enabled.</param>
/// <param name="Segment">Its segment, for a module that adds them.</param>
/// <param name="SourceVersionId">The version to copy; the default variant's current draft when left out.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateVariantRequest([Required] string? Culture, string? Segment = null, Guid? SourceVersionId = null);
