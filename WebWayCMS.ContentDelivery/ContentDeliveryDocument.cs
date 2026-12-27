using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace WebWayCMS.ContentDelivery;

/// <summary>What the OpenAPI document says besides the endpoints.</summary>
[ExcludeFromCodeCoverage(Justification = "Configures the OpenAPI library; the end-to-end specs read the document.")]
internal static class ContentDeliveryDocument
{
    // Called here, in the package that has the endpoints: the library reads the XML comments of the project that calls it.
    public static IServiceCollection AddContentDeliveryDocument(this IServiceCollection services)
        => services.AddOpenApi(ContentDeliveryController.GroupName, o =>
        {
            // The library's default also takes every endpoint without a group: the host's own.
            o.ShouldInclude = description => description.GroupName == ContentDeliveryController.GroupName;
            o.AddDocumentTransformer(Describe);
        });

    private static Task Describe(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken ct)
    {
        document.Info = new OpenApiInfo
        {
            Title = "WebWayCMS content delivery API",
            Version = "1",
            Description =
                "The site's published content, read-only and without a sign-in. An item's fields depend on its type: GET /content-api/types "
                + "lists them. Errors are problem documents.",
        };
        // The paths are below the host the document was read from, whatever name the client used.
        document.Servers = [];
        return Task.CompletedTask;
    }
}
