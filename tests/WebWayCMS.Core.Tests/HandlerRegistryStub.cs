using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests;

/// <summary>
/// An in-memory handler registry: the write registry over every handler, and the admin one (the real one lives in the
/// Admin project) over those that are admin handlers.
/// </summary>
internal sealed class HandlerRegistryStub(IEnumerable<IContentWriteHandler> handlers) : IAdminHandlerRegistry, IContentWriteHandlerRegistry
{
    private readonly List<IContentWriteHandler> _handlers = handlers.ToList();

    public void Add(IContentWriteHandler handler) => _handlers.Add(handler);

    public IContentWriteHandler? GetHandler(string contentType)
        => _handlers.FirstOrDefault(h => string.Equals(h.ContentType, contentType, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyCollection<IContentWriteHandler> All => _handlers;

    IAdminCrudHandler? IAdminHandlerRegistry.GetHandler(string contentType) => GetHandler(contentType) as IAdminCrudHandler;

    IReadOnlyCollection<IAdminCrudHandler> IAdminHandlerRegistry.All => _handlers.OfType<IAdminCrudHandler>().ToList();
}
