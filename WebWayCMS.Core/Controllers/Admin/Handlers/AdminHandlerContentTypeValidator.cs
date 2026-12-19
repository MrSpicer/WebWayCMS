using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// Boot check (admin mode): every handler that edits a content type (<see cref="IAdminCrudHandler.IsContentType"/>)
/// must name a key registered with a content store, so a misspelt handler key stops the app instead of writing
/// nodes no registration describes. It must also have a write handler registered under the same key: the seeder,
/// scheduled publishing and the delete cascade only know write handlers, and would skip the type.
/// </summary>
public static class AdminHandlerContentTypeValidator
{
    public static void Validate(IAdminHandlerRegistry handlers, IContentTypeRegistry contentTypes, IContentWriteHandlerRegistry writes)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(contentTypes);
        ArgumentNullException.ThrowIfNull(writes);

        foreach (var handler in handlers.All)
        {
            if (!handler.IsContentType)
                continue;
            if (contentTypes.Get(handler.ContentType) == null)
                throw new InvalidOperationException(
                    $"Admin handler {handler.GetType().Name} edits content type '{handler.ContentType}', which is not registered with a content store (IWebWayCmsBuilder.AddContentType).");
            if (writes.GetHandler(handler.ContentType) == null)
                throw new InvalidOperationException(
                    $"Admin handler {handler.GetType().Name} edits content type '{handler.ContentType}', which has no write handler (services.AddContentWriteHandler<T>()).");
        }
    }
}
