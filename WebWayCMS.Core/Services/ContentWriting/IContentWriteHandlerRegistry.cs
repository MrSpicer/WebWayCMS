namespace WebWayCMS.Services.ContentWriting;

/// <summary>The registered content write handlers, by content type key.</summary>
public interface IContentWriteHandlerRegistry
{
    /// <summary>The write handler of <paramref name="contentType"/> (case-insensitive), or null when none is registered.</summary>
    IContentWriteHandler? GetHandler(string contentType);

    /// <summary>Every registered write handler.</summary>
    IReadOnlyCollection<IContentWriteHandler> All { get; }
}
