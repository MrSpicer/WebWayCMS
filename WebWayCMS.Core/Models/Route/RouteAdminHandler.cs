using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Route;

/// <summary>The route item admin screens. Writes go through <see cref="RouteModel"/>.</summary>
public sealed class RouteAdminHandler : AdminCrudModel<RouteDTO>
{
    public RouteAdminHandler(RouteModel writes, IContentStore<RouteDTO> store, IContentVariantScope? variantScope = null)
        : base(writes, store, variantScope)
    {
    }

    public override string[]? WriteRoles => UserProfileRules.AdminOrEditor;

    public override string IndexViewPath => "~/Views/AdminRoute/Routes.cshtml";

    public override string UpsertViewPath => "~/Views/AdminRoute/RouteUpsert.cshtml";

    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => GetIndexViewModelAsync(QueryCollection.Empty, ct);

    /// <summary>One page of the route items' current drafts, newest first.</summary>
    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        var page = await Store.GetCurrentDraftsPageAsync(skip, take, ct);
        return new RouteIndexViewModel { Routes = page.Items.ToList(), Paging = ListPaging.Of(page) };
    }

    /// <summary>A route is titled by its pattern; a derived route has none.</summary>
    /// <remarks>The placeholder is in the admin's language (the picker reads it as JSON, past the views' localizer).</remarks>
    protected override string PickerTitle(RouteDTO item)
        => string.IsNullOrWhiteSpace(item.Pattern)
            ? WebWayCMS.Forms.Localization.CmsTextLocalizer.Shared.FindName(DerivedTitle) ?? DerivedTitle
            : item.Pattern;

    private const string DerivedTitle = "(derived)";
}
