using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

using WebWayCMS.ContentApi.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi;

/// <summary>The site's recycle bin.</summary>
[Route("api/content/recycle-bin")]
public sealed class RecycleBinApiController : ContentApiController
{
    public RecycleBinApiController(IContentOperations content)
        : base(content)
    {
    }

    /// <summary>One page of the bin, newest first; of one content type when <paramref name="type"/> names it.</summary>
    [HttpGet]
    [ProducesResponseType<DeletedContentPage>(200)]
    public async Task<IActionResult> List(CancellationToken ct, string? type = null, int skip = 0, int take = ContentPaging.DefaultTake)
        => Answer(await Operations.ListDeletedAsync(Caller(), type, skip, take, ct));

    /// <summary>Restores an entry, unpublished. Its body places it when its parent is gone.</summary>
    [HttpPost("{entryId:guid}/restore")]
    [ProducesResponseType<RestoredContent>(200)]
    public async Task<IActionResult> Restore(
        Guid entryId, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RestoreDeletedRequest? restore = null)
        => Answer(await Operations.RestoreDeletedAsync(Caller(), entryId, restore?.NewParentId, restore?.ToTopLevel ?? false, ct));

    /// <summary>Deletes one entry for good.</summary>
    [HttpDelete("{entryId:guid}")]
    [ProducesResponseType<ContentDeletion>(200)]
    public async Task<IActionResult> Purge(Guid entryId, CancellationToken ct)
        => Answer(await Operations.PurgeDeletedAsync(Caller(), entryId, ct));

    /// <summary>Deletes every entry for good.</summary>
    [HttpDelete]
    [ProducesResponseType<RecycleBinPurge>(200)]
    public async Task<IActionResult> EmptyBin(CancellationToken ct)
        => Answer(await Operations.EmptyRecycleBinAsync(Caller(), ct));
}
