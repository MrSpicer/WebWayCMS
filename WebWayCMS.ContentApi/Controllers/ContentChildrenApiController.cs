using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using WebWayCMS.ContentApi.Models;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi;

/// <summary>Items placed under another: a list's articles, a page's child pages, a zone's widgets.</summary>
[Route("api/content/items/{type}/{id:guid}")]
public sealed class ContentChildrenApiController : ContentApiController
{
    public ContentChildrenApiController(IContentOperations content)
        : base(content)
    {
    }

    /// <summary>The children of one type, by position.</summary>
    [HttpGet("children/{childType}")]
    [ProducesResponseType<IReadOnlyList<RelatedChild>>(200)]
    public async Task<IActionResult> List(
        string type, Guid id, string childType, CancellationToken ct, string? relation = null, string? culture = null, string? segment = null)
        => Answer(await Operations.ListChildrenAsync(Caller(culture, segment), new ContentParent(type, id, relation), childType, ct));

    /// <summary>Creates an item under this one, as a draft.</summary>
    [HttpPost("children/{childType}")]
    [ProducesResponseType<SavedContent>(201)]
    public async Task<IActionResult> Create(
        string type, Guid id, string childType, [FromBody] JsonElement fields, CancellationToken ct,
        string? relation = null, string? culture = null, string? segment = null)
    {
        var caller = Caller(culture, segment);
        var result = await Operations.CreateAsync(caller, childType, fields, new ContentParent(type, id, relation), ct);
        return await SavedAsync(result, caller, childType, result.Value?.NodeId, ct, StatusCodes.Status201Created);
    }

    /// <summary>Puts the children in a new order.</summary>
    [HttpPut("children/{childType}/order")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> Reorder(
        string type, Guid id, string childType, [FromBody] ReorderRequest order, CancellationToken ct,
        string? relation = null, string? culture = null, string? segment = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        var result = await Operations.ReorderChildrenAsync(
            Caller(culture, segment), new ContentParent(type, id, relation), childType, order.OrderedIds!, ct);
        return result.Error is { } error ? Failure(error) : NoContent();
    }

    /// <summary>Moves the item under another parent, or to another place under the same one.</summary>
    [HttpPost("move")]
    [HonorsIfMatch]
    [ProducesResponseType<SavedContent>(200)]
    public async Task<IActionResult> Move(
        string type, Guid id, [FromBody] MoveRequest move, CancellationToken ct, string? culture = null, string? segment = null)
    {
        ArgumentNullException.ThrowIfNull(move);
        if (ReadExpectedVersion(move.ExpectedVersionNumber, out var expected) is { } problem)
            return problem;
        var caller = Caller(culture, segment);
        var target = new ContentParent(move.ParentType!, move.ParentId!.Value, move.Relation);
        return await SavedAsync(await Operations.MoveAsync(caller, target, type, id, move.Position, expected, ct), caller, type, id, ct);
    }
}
