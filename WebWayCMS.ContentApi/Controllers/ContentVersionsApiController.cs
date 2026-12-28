using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

using WebWayCMS.ContentApi.Models;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi;

/// <summary>Version history.</summary>
[Route("api/content/items/{type}")]
public sealed class ContentVersionsApiController : ContentApiController
{
    public ContentVersionsApiController(IContentOperations content)
        : base(content)
    {
    }

    /// <summary>The item's versions.</summary>
    [HttpGet("{id:guid}/versions")]
    [ProducesResponseType<ContentVersionList>(200)]
    public async Task<IActionResult> List(string type, Guid id, CancellationToken ct, string? culture = null, string? segment = null)
        => Answer(await Operations.ListVersionsAsync(Caller(culture, segment), type, id, ct), ToList);

    /// <summary>One version's fields.</summary>
    [HttpGet("versions/{versionId:guid}")]
    [ProducesResponseType<object>(200)]
    public async Task<IActionResult> Get(string type, Guid versionId, CancellationToken ct, string? culture = null, string? segment = null)
        // Its form carries the item's current version number, which is not this version's tag.
        => Answer(await Operations.GetVersionAsync(Caller(culture, segment), type, versionId, ct) with { VersionNumber = null });

    /// <summary>Restores a version, as a new draft.</summary>
    [HttpPost("versions/{versionId:guid}/restore")]
    [HonorsIfMatch]
    [ProducesResponseType<SavedContent>(200)]
    public async Task<IActionResult> Restore(
        string type, Guid versionId, CancellationToken ct,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RestoreVersionRequest? restore = null, string? culture = null, string? segment = null)
    {
        if (ReadExpectedVersion(restore?.ExpectedVersionNumber, out var expected) is { } problem)
            return problem;
        var caller = Caller(culture, segment);
        var result = await Operations.RestoreVersionAsync(caller, type, versionId, expected, ct);
        return await SavedAsync(result, caller, type, result.NodeId, ct);
    }

    /// <summary>Deletes one version for good. The latest one always stays.</summary>
    [HttpDelete("versions/{versionId:guid}")]
    [ProducesResponseType<ContentDeletion>(200)]
    public async Task<IActionResult> Delete(string type, Guid versionId, CancellationToken ct, string? culture = null, string? segment = null)
        => Answer(await Operations.DeleteVersionAsync(Caller(culture, segment), type, versionId, ct));

    private static ContentVersionList ToList(VersionHistoryViewModel history) => new(
        history.NodeId, history.ItemTitle, history.CurrentVersionNumber,
        history.Versions.Select(v => new ContentVersionEntry(
            v.Id, v.NodeId, v.Version, v.Title, v.State, v.IsLatest, v.IsPublished, v.ModificationDate, v.CreatedBy, v.ChangeNote,
            v.Culture, v.Segment)).ToList());
}
