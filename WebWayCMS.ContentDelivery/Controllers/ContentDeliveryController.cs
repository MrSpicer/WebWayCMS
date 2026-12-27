using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

using WebWayCMS.Attributes;
using WebWayCMS.ContentDelivery.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.ContentDelivery;

/// <summary>The published content of the site as JSON, for anyone.</summary>
[ApiController]
[AllowAnonymous]
// Keeps a page from taking the path, which would never show it.
[CmsRoute(BasePath, Action = nameof(GetTypes), IsReserved = true)]
[Route("content-api")]
[ServiceFilter<ContentDeliveryExceptionFilter>]
[ApiExplorerSettings(GroupName = GroupName)]
public sealed class ContentDeliveryController : ControllerBase
{
    /// <summary>The API explorer group, which keeps the endpoints out of a host's own OpenAPI documents.</summary>
    public const string GroupName = "webwaycms-delivery";

    /// <summary>The path every endpoint is below.</summary>
    public const string BasePath = "/content-api";

    internal const string UnknownCulture = "The site has no such language.";
    internal const string UnknownType = "There is no such content type here. GET /content-api/types lists them.";
    internal const string UnknownItem = "There is no such published item.";
    internal const string UnknownPage = "The site shows no page at that path.";

    private readonly IContentDeliveryReader _content;
    private readonly IPageDeliveryReader _pages;
    private readonly ISiteContext _site;

    public ContentDeliveryController(IContentDeliveryReader content, IPageDeliveryReader pages, ISiteContext site)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _pages = pages ?? throw new ArgumentNullException(nameof(pages));
        _site = site ?? throw new ArgumentNullException(nameof(site));
    }

    /// <summary>The content types the API returns, and their fields.</summary>
    [HttpGet("types")]
    [ProducesResponseType<IReadOnlyList<DeliveredType>>(StatusCodes.Status200OK, "application/json")]
    public IActionResult GetTypes() => Json(_content.GetTypes());

    /// <summary>The published items of a type, newest first.</summary>
    /// <param name="type">The content type, e.g. <c>articles</c>.</param>
    /// <param name="skip">How many items to pass over.</param>
    /// <param name="take">How many items to return, at most 200.</param>
    /// <param name="culture">The language, e.g. <c>fr</c>; an item that has no translation is served in its fallback.</param>
    [HttpGet("items/{type}")]
    [ProducesResponseType<DeliveredList>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> List(
        string type, CancellationToken ct, int skip = 0, int take = ContentPaging.DefaultTake, string? culture = null)
        => UseCulture(culture) ? Answer(await _content.ListAsync(type, skip, take, ct), UnknownType) : NoSuchCulture();

    /// <summary>One published item.</summary>
    /// <param name="type">The content type, e.g. <c>articles</c>.</param>
    /// <param name="id">The item's id.</param>
    /// <param name="culture">The language, e.g. <c>fr</c>.</param>
    [HttpGet("items/{type}/{id:guid}")]
    [ProducesResponseType<DeliveredItem>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(string type, Guid id, CancellationToken ct, string? culture = null)
        => UseCulture(culture) ? Answer(await _content.GetAsync(type, id, ct), UnknownItem) : NoSuchCulture();

    /// <summary>One published item, by its slug; the newest one when several have it.</summary>
    /// <param name="type">The content type, e.g. <c>articles</c>.</param>
    /// <param name="slug">The item's slug in the language asked for.</param>
    /// <param name="culture">The language, e.g. <c>fr</c>.</param>
    [HttpGet("items/{type}/by-slug/{slug}")]
    [ProducesResponseType<DeliveredItem>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetBySlug(string type, string slug, CancellationToken ct, string? culture = null)
        => UseCulture(culture) ? Answer(await _content.GetBySlugAsync(type, slug, ct), UnknownItem) : NoSuchCulture();

    /// <summary>The page the site shows at a path, with its settings, head data, layout, zones and widgets.</summary>
    /// <param name="path">The path as a visitor opens it, with the language in front where it has one, e.g. <c>/fr/a-propos</c>.</param>
    [HttpGet("pages/by-url")]
    [ProducesResponseType<DeliveredPage>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetPage([FromQuery, Required] string path, CancellationToken ct)
        => Answer(await _pages.GetByUrlAsync(HttpContext, path, ct), UnknownPage);

    /// <summary>This document.</summary>
    [HttpGet("openapi.json")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> GetDocument([FromKeyedServices(GroupName)] IOpenApiDocumentProvider provider, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var document = await provider.GetOpenApiDocumentAsync(ct);
        return Content(await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, ct), "application/json");
    }

    /// <summary>Marks the request with the language, which the read context picks versions by; false for one the site does not show.</summary>
    private bool UseCulture(string? requested)
    {
        if (string.IsNullOrEmpty(requested))
            return true;
        if (_site.PublicCulture(requested) is not { } culture)
            return false;
        if (culture.Length > 0)
            HttpContext.Items[CmsRequestCulture.ItemKey] = culture;
        return true;
    }

    private static IActionResult NoSuchCulture() => ContentDeliveryProblems.Result(StatusCodes.Status400BadRequest, UnknownCulture);

    private static IActionResult Answer(object? value, string missing)
        => value == null ? ContentDeliveryProblems.Result(StatusCodes.Status404NotFound, missing) : Json(value);

    private static JsonResult Json(object value) => new(value, ContentDeliveryJson.Options);
}
