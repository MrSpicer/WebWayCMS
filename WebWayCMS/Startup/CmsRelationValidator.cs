using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsRelationValidator
{
    /// <summary>
    /// Admin-mode boot checks of the content type keys code declares: every content-type admin handler names a
    /// key registered with a content store and has a write handler (<see cref="AdminHandlerContentTypeValidator"/>), and the
    /// <see cref="ContentRelationRegistry"/> builds once, so an invalid <c>[ContentRelation]</c> declaration (a
    /// many containment, a target with no handler or no content store, …) stops the app instead of surfacing on
    /// the first delete.
    /// </summary>
    internal static Task ValidateAsync(IServiceProvider services, CancellationToken ct)
    {
        AdminHandlerContentTypeValidator.Validate(
            services.GetRequiredService<IAdminHandlerRegistry>(),
            services.GetRequiredService<IContentTypeRegistry>(),
            services.GetRequiredService<IContentWriteHandlerRegistry>());
        services.GetRequiredService<ContentRelationRegistry>().Validate();
        InvariantDeclarationValidator.Validate(
            services.GetRequiredService<IContentWriteHandlerRegistry>(),
            services.GetRequiredService<InvariantFieldMap>());
        return Task.CompletedTask;
    }
}
