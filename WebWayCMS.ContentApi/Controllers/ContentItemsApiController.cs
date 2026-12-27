using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Content;
using WebWayCMS.ContentApi.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi;

/// <summary>Content items of every type: read, create, change, publish, review and translate.</summary>
[Route("api/content/items/{type}")]
public sealed class ContentItemsApiController : ContentApiController
{
    public ContentItemsApiController(IContentOperations content)
        : base(content)
    {
    }

    /// <summary>One page of the type's items, newest first.</summary>
    [HttpGet]
    [ProducesResponseType<ContentPage<object>>(200)]
    public async Task<IActionResult> List(
        string type, CancellationToken ct, int skip = 0, int take = ContentPaging.DefaultTake, string? culture = null, string? segment = null)
        => Answer(await Operations.ListAsync(Caller(culture, segment), type, skip, take, ct));

    /// <summary>Creates an item, as a draft, from the fields sent.</summary>
    [HttpPost]
    [ProducesResponseType<SavedContent>(201)]
    public async Task<IActionResult> Create(
        string type, [FromBody] JsonElement fields, CancellationToken ct, string? culture = null, string? segment = null)
    {
        var caller = Caller(culture, segment);
        var result = await Operations.CreateAsync(caller, type, fields, ct: ct);
        return await SavedAsync(result, caller, type, result.Value?.NodeId, ct, StatusCodes.Status201Created);
    }

    /// <summary>One item's fields, from its current draft.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<object>(200)]
    public async Task<IActionResult> Get(string type, Guid id, CancellationToken ct, string? culture = null, string? segment = null)
        => Answer(await Operations.GetAsync(Caller(culture, segment), type, id, ct));

    /// <summary>Changes the fields sent and keeps the rest, as a new draft. <c>null</c> clears a field.</summary>
    [HttpPatch("{id:guid}")]
    [HonorsIfMatch]
    [ProducesResponseType<SavedContent>(200)]
    public async Task<IActionResult> Update(
        string type, Guid id, [FromBody] JsonElement fields, CancellationToken ct, string? culture = null, string? segment = null)
    {
        if (ReadExpectedVersion(ExpectedVersionIn(fields), out var expected) is { } problem)
            return problem;
        var caller = Caller(culture, segment);
        return await SavedAsync(await Operations.UpdateAsync(caller, type, id, fields, expected, ct), caller, type, id, ct);
    }

    /// <summary>
    /// Moves the item, with what it contains, to the recycle bin. With another culture than the default, only that translation.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType<ContentDeletion>(200)]
    public async Task<IActionResult> Delete(string type, Guid id, CancellationToken ct, string? culture = null, string? segment = null)
        => Answer(await Operations.DeleteAsync(Caller(culture, segment), type, id, ct));

    /// <summary>The item's draft and published state, and every translation it has.</summary>
    [HttpGet("{id:guid}/state")]
    [ProducesResponseType<ContentItemState>(200)]
    public async Task<IActionResult> State(string type, Guid id, CancellationToken ct, string? culture = null, string? segment = null)
        => Answer(await Operations.GetStateAsync(Caller(culture, segment), type, id, ct));

    /// <summary>Publishes the current draft, or schedules it when its publish date is still to come.</summary>
    [HttpPost("{id:guid}/publish")]
    [ProducesResponseType<SavedContent>(200)]
    public async Task<IActionResult> Publish(string type, Guid id, CancellationToken ct, string? culture = null, string? segment = null)
    {
        var caller = Caller(culture, segment);
        return await SavedAsync(await Operations.PublishAsync(caller, type, id, ct), caller, type, id, ct);
    }

    /// <summary>Takes the item off the site.</summary>
    [HttpPost("{id:guid}/unpublish")]
    [ProducesResponseType<SavedContent>(200)]
    public async Task<IActionResult> Unpublish(string type, Guid id, CancellationToken ct, string? culture = null, string? segment = null)
    {
        var caller = Caller(culture, segment);
        return await SavedAsync(await Operations.UnpublishAsync(caller, type, id, ct), caller, type, id, ct);
    }

    /// <summary>Submits, approves or rejects the current draft.</summary>
    [HttpPost("{id:guid}/review")]
    [ProducesResponseType<SavedContent>(200)]
    public async Task<IActionResult> Review(
        string type, Guid id, [FromBody] ReviewRequest review, CancellationToken ct, string? culture = null, string? segment = null)
    {
        ArgumentNullException.ThrowIfNull(review);
        var caller = Caller(culture, segment);
        return await SavedAsync(await Operations.ReviewAsync(caller, type, id, review.Action, review.Reason, ct), caller, type, id, ct);
    }

    /// <summary>Starts a translation, as a draft. One that exists already is left as it is.</summary>
    [HttpPost("{id:guid}/variants")]
    [ProducesResponseType<SavedContent>(201)]
    public async Task<IActionResult> CreateVariant(string type, Guid id, [FromBody] CreateVariantRequest variant, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(variant);
        if (Request.Query.ContainsKey("culture") || Request.Query.ContainsKey("segment"))
            return ContentApiProblems.Result(StatusCodes.Status400BadRequest, "Name the new translation's culture and segment in the body, not in the URL.");
        var caller = Caller(variant.Culture, variant.Segment);
        var result = await Operations.CreateVariantAsync(caller, type, id, variant.SourceVersionId, ct);
        return await SavedAsync(result, caller, type, id, ct, StatusCodes.Status201Created);
    }

    /// <summary>Moves one translation to the recycle bin. It must not be published, and the default language stays.</summary>
    [HttpDelete("{id:guid}/variants")]
    [ProducesResponseType<ContentDeletion>(200)]
    public async Task<IActionResult> DeleteVariant(string type, Guid id, CancellationToken ct, string? culture = null, string? segment = null)
        => Answer(await Operations.DeleteVariantAsync(Caller(culture, segment), type, id, ct), _ => new ContentDeletion(true));

    /// <summary>The expected version among the fields sent, when it is a whole number (anything else fails as the field does).</summary>
    private static int? ExpectedVersionIn(JsonElement fields)
        => fields.ValueKind == JsonValueKind.Object
           && fields.EnumerateObject().LastOrDefault(p => p.Name.Equals("expectedVersionNumber", StringComparison.OrdinalIgnoreCase)).Value
               is { ValueKind: JsonValueKind.Number } value
           && value.TryGetInt32(out var number)
            ? number
            : null;
}
