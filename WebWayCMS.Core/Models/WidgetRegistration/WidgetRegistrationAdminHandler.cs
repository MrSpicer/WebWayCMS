using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services;
using WebWayCMS.Services.Themes;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.WidgetRegistration;

/// <summary>The widget registry admin screens. Writes go through <see cref="WidgetRegistrationModel"/>.</summary>
public sealed class WidgetRegistrationAdminHandler : AdminCrudModel<WidgetRegistrationDTO>
{
    private readonly ContentZoneRegistryHandler _registryHandler;

    public WidgetRegistrationAdminHandler(WidgetRegistrationModel writes, IContentStore<WidgetRegistrationDTO> store, IWidgetRegistry widgetRegistry, IViewDiscoveryService viewDiscoveryService, IContentVariantScope? variantScope = null, IThemeViewDiscovery? themeViews = null)
        : base(writes, store, variantScope)
    {
        // The widgets admin exposes the same component registry endpoints as the zone editor.
        _registryHandler = new ContentZoneRegistryHandler(
            widgetRegistry ?? throw new ArgumentNullException(nameof(widgetRegistry)),
            viewDiscoveryService ?? throw new ArgumentNullException(nameof(viewDiscoveryService)),
            themeViews);
    }

    public override bool IsCultureNeutral => true;

    public override string IndexViewPath => "~/Views/WidgetRegistration/Index.cshtml";

    public override string UpsertViewPath => "~/Views/WidgetRegistration/WidgetRegistrationUpsert.cshtml";

    public override async Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
    {
        var dtos = await Store.GetAllCurrentDraftsAsync(ct);
        return new WidgetRegistrationIndexViewModel { Registrations = dtos };
    }

    protected override string PickerTitle(WidgetRegistrationDTO item) => item.DisplayName ?? item.ComponentName;

    public override IAdminRegistryHandler? RegistryHandler => _registryHandler;
}
