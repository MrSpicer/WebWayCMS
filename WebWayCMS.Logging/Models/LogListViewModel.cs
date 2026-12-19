using WebWayCMS.Data.Services.Logging;

namespace WebWayCMS.Widgets.Models;

/// <summary>The Log Viewer widget in List mode.</summary>
public sealed class LogListViewModel
{
    public LogEntryPage Page { get; init; } = new([], 0);

    public LogFilter Filter { get; init; } = LogFilter.None;

    public int Skip { get; init; }

    public int Take { get; init; } = LogEntryQuery.DefaultTake;

    /// <summary>The Logs page URL (no query), which the filters, pager and detail links build on.</summary>
    public string ListUrl { get; init; } = string.Empty;

    public string DetailUrl(long id) => LogViewerRoutes.DetailUrl(ListUrl, id);

    public string? PreviousPageUrl => Skip > 0
        ? LogViewerRoutes.ListUrl(ListUrl, Filter, Math.Max(0, Skip - Take))
        : null;

    public string? NextPageUrl => Skip + Page.Items.Count < Page.Total
        ? LogViewerRoutes.ListUrl(ListUrl, Filter, Skip + Take)
        : null;
}
