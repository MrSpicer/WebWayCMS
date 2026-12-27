using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace WebWayCMS.ContentApi;

/// <summary>What the OpenAPI document says besides the endpoints.</summary>
[ExcludeFromCodeCoverage(Justification = "Configures the OpenAPI library; the end-to-end specs read the document.")]
internal static class ContentApiDocument
{
    private const string TokenScheme = "apiToken";

    // Called here, in the package that has the endpoints: the library reads the XML comments of the project that calls it.
    public static IServiceCollection AddContentApiDocument(this IServiceCollection services)
        => services.AddOpenApi(ContentApiController.GroupName, o =>
        {
            // The library's default also takes every endpoint without a group: the host's own.
            o.ShouldInclude = description => description.GroupName == ContentApiController.GroupName;
            o.AddDocumentTransformer(Describe);
        });

    private static Task Describe(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken ct)
    {
        document.Info = new OpenApiInfo
        {
            Title = "WebWayCMS content API",
            Version = "1",
            Description =
                "Manages content of every type with its caller's rights. An item's fields depend on its type: GET /api/content/types/{type} "
                + "lists them. Errors are problem documents. A read's ETag is the item's version number in the asked language; "
                + "send it as If-Match with a change, a move or a version restore to refuse overwriting someone else's work.",
        };
        // The paths are below the host the document was read from, whatever name the client used.
        document.Servers = [];
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[TokenScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            Description = "A personal access token from the account's API tokens page.",
        };
        document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(TokenScheme, document)] = [] }];
        return Task.CompletedTask;
    }
}
