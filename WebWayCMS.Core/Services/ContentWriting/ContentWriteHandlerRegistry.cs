namespace WebWayCMS.Services.ContentWriting;

/// <summary>Looks up the registered <see cref="IContentWriteHandler"/>s; two handlers sharing a key fail here.</summary>
public sealed class ContentWriteHandlerRegistry : IContentWriteHandlerRegistry
{
    private readonly Dictionary<string, IContentWriteHandler> _handlers;

    public ContentWriteHandlerRegistry(IEnumerable<IContentWriteHandler> handlers)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        All = handlers.ToList();
        _handlers = All.ToDictionary(h => h.ContentType, StringComparer.OrdinalIgnoreCase);
    }

    public IContentWriteHandler? GetHandler(string contentType) => _handlers.GetValueOrDefault(contentType);

    public IReadOnlyCollection<IContentWriteHandler> All { get; }
}
