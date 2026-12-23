using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Attributes;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.RecycleBin;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Admin.RecycleBin;

/// <summary>
/// The recycle bin on an admin page (List mode): the site's deleted items the user may restore or purge, newest first, with
/// a type filter (<c>?type=</c>) and paging (<c>?skip=</c>). Each row restores the entry or deletes it for good; who may
/// empty the bin gets Empty bin. A restore whose parent is gone comes back with <c>?restore={entryId}</c>, and the widget
/// asks where it goes. Its forms post to <see cref="RecycleBinRoutes.ActionBase"/>. Nothing renders on a public page.
/// </summary>
[ContentZoneComponent(
    DisplayName = "Recycle Bin",
    Description = "Lists the deleted items the user may restore or delete for good, with a type filter and paging.",
    Category = "System",
    ConfigurationType = typeof(RecycleBinWidgetConfiguration),
    IconClass = "fa-trash-restore",
    Order = 2,
    SupportsList = true
)]
public class RecycleBinViewComponent : WidgetViewComponent
{
    private readonly IRecycleBinService _bin;

    public RecycleBinViewComponent(IRecycleBinService bin)
    {
        _bin = bin ?? throw new ArgumentNullException(nameof(bin));
    }

    public async Task<IViewComponentResult> InvokeAsync(RecycleBinWidgetConfiguration config)
    {
        config ??= new RecycleBinWidgetConfiguration();
        var mode = RenderModeFor(config);
        if (mode == WidgetRenderMode.Edit)
            return ModeView(config, config);
        if (mode != WidgetRenderMode.AdminList || IsWidgetRouteRequest() || !await IsAllowedAsync(KernelPermissions.UseAdmin))
            return Content(string.Empty);

        var ct = HttpContext.RequestAborted;
        var query = HttpContext.Request.Query;
        var type = string.IsNullOrWhiteSpace(query[RecycleBinRoutes.TypeQueryKey]) ? null : query[RecycleBinRoutes.TypeQueryKey].ToString();
        var skip = int.TryParse(query[ListPaging.SkipQueryKey], out var parsedSkip) ? Math.Max(0, parsedSkip) : 0;
        var take = config.EffectivePageSize;

        var page = await _bin.ListAsync(new RecycleBinListQuery(type, skip, take), ct);
        var handlers = HttpContext.RequestServices.GetService<IAdminHandlerRegistry>();
        var types = (await _bin.ListContentTypesAsync(ct))
            .Select(key => (key, handlers?.GetHandler(key)?.DisplayName is { Length: > 0 } name ? name : key))
            .ToList();
        var users = HttpContext.RequestServices.GetService<IUserAdminService>();
        var deleters = page.Entries.Select(e => e.DeletedBy).OfType<Guid>().Select(id => id.ToString()).Distinct().ToList();
        var names = users == null || deleters.Count == 0
            ? new Dictionary<string, string>()
            : await users.GetDisplayNamesAsync(deleters, ct);

        WebWayCMS.Data.Models.RecycleBinEntryDTO? restoring = null;
        var options = RecycleBinRestoreOptions.None;
        if (Guid.TryParse(query[RecycleBinRoutes.RestoreQueryKey], out var restoreId)
            && page.Entries.FirstOrDefault(e => e.Id == restoreId) is { } entry)
        {
            options = await _bin.GetRestoreOptionsAsync(entry.Id, ct: ct);
            restoring = options.NeedsParent ? entry : null;
        }

        var listUrl = HttpContext.Request.PathBase + HttpContext.Request.Path;
        return ModeView(config, new RecycleBinListViewModel
        {
            Entries = page.Entries,
            Paging = new ListPaging(skip, take, page.Total, page.Entries.Count),
            Types = types,
            TypeFilter = type,
            DeletedByNames = names,
            ListUrl = listUrl,
            CurrentUrl = listUrl + HttpContext.Request.QueryString,
            CanEmpty = await IsAllowedAsync(KernelPermissions.EmptyRecycleBin),
            Restoring = restoring,
            RestoreOptions = options,
        });
    }
}
