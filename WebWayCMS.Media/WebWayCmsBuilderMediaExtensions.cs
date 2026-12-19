using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services;

namespace WebWayCMS;

public static class WebWayCmsBuilderMediaExtensions
{
    /// <summary>
    /// Replaces the storage medium for media bytes. The default stores them in the database; a host
    /// can swap in a filesystem or cloud implementation without touching the media catalog, which
    /// always stays in the database.
    /// </summary>
    public static IWebWayCmsBuilder AddMediaStore<TStore>(this IWebWayCmsBuilder cms) where TStore : class, IMediaBlobStore
    {
        ArgumentNullException.ThrowIfNull(cms);
        // The default is registered with TryAdd, and modules run before the host's callback: the last one wins.
        cms.Services.AddScoped<IMediaBlobStore, TStore>();
        return cms;
    }
}
