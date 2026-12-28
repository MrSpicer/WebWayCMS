using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi;

/// <summary>The API's OpenAPI document, for who may call the API.</summary>
[Route("api/content/openapi.json")]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class ContentApiDocumentController : ContentApiController
{
    private readonly IOpenApiDocumentProvider _document;

    public ContentApiDocumentController(IContentOperations content, [FromKeyedServices(GroupName)] IOpenApiDocumentProvider document)
        : base(content)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
    }

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var document = await _document.GetOpenApiDocumentAsync(ct);
        return Content(await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, ct), "application/json");
    }
}
