using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.Shared;
using WebWayCMS.Pages;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.PageControllerRegistration;

/// <summary>The page type registry admin screens. Writes go through <see cref="PageControllerRegistrationModel"/>.</summary>
public sealed class PageControllerRegistrationAdminHandler : AdminCrudModel<PageControllerRegistrationDTO>
{
    public PageControllerRegistrationAdminHandler(PageControllerRegistrationModel writes, IContentStore<PageControllerRegistrationDTO> store, IContentVariantScope? variantScope = null)
        : base(writes, store, variantScope)
    {
    }

    public override bool IsCultureNeutral => true;

    public override string IndexViewPath => "~/Views/PageControllerRegistration/Index.cshtml";

    public override string UpsertViewPath => "~/Views/PageControllerRegistration/PageControllerRegistrationUpsert.cshtml";

    public override async Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
    {
        var dtos = await Store.GetAllCurrentDraftsAsync(ct);
        return new PageControllerRegistrationIndexViewModel { Registrations = dtos };
    }

    protected override string PickerTitle(PageControllerRegistrationDTO item) => item.DisplayName ?? item.ControllerName;
}
