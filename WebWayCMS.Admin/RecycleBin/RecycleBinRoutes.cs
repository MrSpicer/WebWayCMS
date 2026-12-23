namespace WebWayCMS.Admin.RecycleBin;

/// <summary>The recycle bin's admin page and the form posts of its widget.</summary>
public static class RecycleBinRoutes
{
    /// <summary>The seeded Recycle bin page.</summary>
    public const string PagePath = "/wadmin/recycle-bin";

    /// <summary>The prefix of the widget's form posts.</summary>
    public const string ActionBase = "/wadmin/recyclebin";

    /// <summary>The query key naming the entry whose restore asks where it goes.</summary>
    public const string RestoreQueryKey = "restore";

    /// <summary>The query key of the content type filter.</summary>
    public const string TypeQueryKey = "type";

    public static string Action(string action) => $"{ActionBase}/{action}";
}
