using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Data.Services;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi;

/// <summary>The content types, their fields and their registries.</summary>
[Route("api/content/types")]
public sealed class ContentTypesApiController : ContentApiController
{
    public ContentTypesApiController(IContentOperations content)
        : base(content)
    {
    }

    /// <summary>Every content type and what it supports.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ContentTypeInfo>>(200)]
    public IActionResult List() => Answer(new ContentOperationResult<IReadOnlyList<ContentTypeInfo>> { Value = Operations.ListTypes() });

    /// <summary>The fields a create or change of the type takes.</summary>
    [HttpGet("{type}")]
    [ProducesResponseType<ContentTypeDescription>(200)]
    public async Task<IActionResult> Describe(string type, CancellationToken ct)
        => Answer(await Operations.DescribeTypeAsync(Caller(), type, ct));

    /// <summary>The type's registry: the widgets, or the page types.</summary>
    [HttpGet("{type}/registry")]
    [ProducesResponseType<IReadOnlyList<object>>(200)]
    public async Task<IActionResult> Registry(string type, CancellationToken ct)
        => Answer(await Operations.ListRegistryAsync(Caller(), type, ct));

    /// <summary>The settings of one registry entry.</summary>
    [HttpGet("{type}/registry/{name}")]
    [ProducesResponseType<object>(200)]
    public async Task<IActionResult> RegistryEntry(string type, string name, CancellationToken ct)
        => Answer(await Operations.GetRegistryEntryAsync(Caller(), type, name, ct));

    /// <summary>One page of an additional list of the type (its <c>secondaryApiListKeys</c>).</summary>
    [HttpGet("{type}/lists/{key}")]
    [ProducesResponseType<ContentPage<object>>(200)]
    public async Task<IActionResult> SecondaryList(
        string type, string key, CancellationToken ct, int skip = 0, int take = ContentPaging.DefaultTake, string? culture = null, string? segment = null)
        => Answer(await Operations.ListSecondaryAsync(Caller(culture, segment), type, key, skip, take, ct));
}
