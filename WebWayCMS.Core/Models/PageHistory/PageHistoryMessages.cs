using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Models.PageHistory;

/// <summary>User-facing messages shared by the page-history admin UI, the handlers and MCP.</summary>
public static class PageHistoryMessages
{
    /// <summary>Why a version delete was refused: a page-history entry still captures that version.</summary>
    public static string VersionInHistory(PageSetSnapshot snapshot)
        => PageHistoryVersionHook.VersionInHistory(snapshot);
}
