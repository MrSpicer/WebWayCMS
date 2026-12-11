using System.Globalization;

using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace WebWayCMS.Widgets.Models;

/// <summary>URLs of the Log Viewer widget: its list (with filters) and its <c>entry/{logId:long}</c> detail route.</summary>
public static class LogViewerRoutes
{
    /// <summary>The Logs page's URL in the CMS's own seed content.</summary>
    public const string LogsPagePath = "/wadmin/logs";

    /// <summary>The literal segment before the entry id in the widget's route (<c>entry/{logId:long}</c>).</summary>
    public const string DetailSegment = "entry";

    /// <summary>The route value carrying the entry id.</summary>
    public const string LogIdRouteValue = "logId";

    /// <summary>The format of the From/To filters (<c>datetime-local</c>, read as UTC).</summary>
    public const string FilterTimeFormat = "yyyy-MM-ddTHH:mm";

    /// <summary>An entry's detail screen under the Logs page at <paramref name="listUrl"/>.</summary>
    public static string DetailUrl(string listUrl, long id) =>
        $"{listUrl.TrimEnd('/')}/{DetailSegment}/{id.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The list URL with its filters and offset (unset ones left out).</summary>
    public static string ListUrl(string listUrl, LogFilter filter, int skip)
    {
        var query = new Dictionary<string, string?>();
        if (filter.Level is { } level)
            query["level"] = level.ToString().ToLowerInvariant();
        if (filter.From is { } from)
            query["from"] = from.UtcDateTime.ToString(FilterTimeFormat, CultureInfo.InvariantCulture);
        if (filter.To is { } to)
            query["to"] = to.UtcDateTime.ToString(FilterTimeFormat, CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(filter.Text))
            query["q"] = filter.Text;
        if (skip > 0)
            query["skip"] = skip.ToString(CultureInfo.InvariantCulture);
        var path = string.IsNullOrEmpty(listUrl) ? "/" : listUrl;
        return QueryHelpers.AddQueryString(path, query);
    }

    /// <summary>The filters named by a request's query (<c>level</c>, <c>from</c>, <c>to</c>, <c>q</c>); unreadable values are ignored.</summary>
    public static LogFilter ParseFilter(string? level, string? from, string? to, string? text) => new(
        Enum.TryParse<LogLevel>(level, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) && parsed != LogLevel.None
            ? parsed
            : null,
        ParseTime(from),
        ParseTime(to),
        string.IsNullOrWhiteSpace(text) ? null : text.Trim());

    private static DateTimeOffset? ParseTime(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? new DateTimeOffset(parsed, TimeSpan.Zero)
            : null;
}
