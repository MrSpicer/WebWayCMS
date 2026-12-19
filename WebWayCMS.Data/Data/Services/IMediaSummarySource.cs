namespace WebWayCMS.Data.Services;

/// <summary>How much the media library holds, for a screen that reports on the whole site. The Media module implements it.</summary>
public interface IMediaSummarySource
{
    Task<MediaLibrarySummary> GetSummaryAsync(CancellationToken ct = default);
}
