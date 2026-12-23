using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Admin.RecycleBin;

/// <summary>
/// The form posts of the Recycle Bin widget: restore an entry, delete one for good, empty the bin. Each runs through
/// <see cref="IRecycleBinService"/> (the lifecycle gate decides restore and purge), flashes its message and goes back to the
/// widget's page (<c>returnUrl</c>, local only). A restore whose parent is gone comes back with
/// <c>?restore={entryId}</c>, where the widget asks where it goes.
/// </summary>
[Route(RecycleBinRoutes.ActionBase)]
public class AdminRecycleBinController : Controller
{
    public const string RestoredMessage = "Restored as an unpublished draft.";
    public const string PurgedMessage = "Deleted for good.";

    public static string EmptiedMessage(int purged, int kept) => kept == 0
        ? $"Emptied the recycle bin: {purged} deleted for good."
        : $"Emptied the recycle bin: {purged} deleted for good, {kept} kept (not allowed or not installed).";

    private readonly IRecycleBinService _bin;

    public AdminRecycleBinController(IRecycleBinService bin)
    {
        _bin = bin ?? throw new ArgumentNullException(nameof(bin));
    }

    [RequirePermission(KernelPermissions.UseAdmin)]
    [HttpPost("{entryId:guid}/restore")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(Guid entryId, Guid? parentNodeId, bool toTopLevel, string? returnUrl, CancellationToken ct)
    {
        RestoredParent? parent = parentNodeId is { } chosen && chosen != Guid.Empty ? new RestoredParent(chosen)
            : toTopLevel ? new RestoredParent(null)
            : null;
        var result = await _bin.RestoreAsync(entryId, parent, ct);
        var back = Url.LocalOrDefault(returnUrl, RecycleBinRoutes.PagePath)!;
        if (result.NeedsParent)
        {
            TempData.FlashError(result.ErrorMessage);
            return LocalRedirect(WithQuery(back, RecycleBinRoutes.RestoreQueryKey, entryId.ToString()));
        }
        TempData.Flash(result.Success, result.Success ? result.Notice ?? RestoredMessage : result.ErrorMessage);
        return LocalRedirect(WithQuery(back, RecycleBinRoutes.RestoreQueryKey, null));
    }

    [RequirePermission(KernelPermissions.UseAdmin)]
    [HttpPost("{entryId:guid}/purge")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Purge(Guid entryId, string? returnUrl, CancellationToken ct)
    {
        var (success, error) = await _bin.PurgeAsync(entryId, ct);
        TempData.Flash(success, success ? PurgedMessage : error);
        return LocalRedirect(Url.LocalOrDefault(returnUrl, RecycleBinRoutes.PagePath)!);
    }

    [RequirePermission(KernelPermissions.EmptyRecycleBin)]
    [HttpPost("empty")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Empty(string? returnUrl, CancellationToken ct)
    {
        var (purged, kept) = await _bin.EmptyAsync(ct: ct);
        TempData.Flash(kept == 0, EmptiedMessage(purged, kept));
        return LocalRedirect(WithQuery(Url.LocalOrDefault(returnUrl, RecycleBinRoutes.PagePath)!, "skip", null));
    }

    /// <summary><paramref name="url"/> with <paramref name="key"/> set to <paramref name="value"/>, or removed when null.</summary>
    internal static string WithQuery(string url, string key, string? value)
    {
        var queryStart = url.IndexOf('?');
        var path = queryStart < 0 ? url : url[..queryStart];
        var query = QueryHelpers.ParseQuery(queryStart < 0 ? string.Empty : url[queryStart..]);
        var pairs = query
            .Where(q => !string.Equals(q.Key, key, StringComparison.OrdinalIgnoreCase))
            .SelectMany(q => q.Value.Select(v => new KeyValuePair<string, string?>(q.Key, v)))
            .ToList();
        if (value != null)
            pairs.Add(new KeyValuePair<string, string?>(key, value));
        return QueryHelpers.AddQueryString(path, pairs);
    }
}
