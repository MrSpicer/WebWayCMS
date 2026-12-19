using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.ContentTypeRegistration;

/// <summary>The content type registry admin screens. Writes go through <see cref="ContentTypeRegistrationModel"/>.</summary>
public sealed class ContentTypeRegistrationAdminHandler : AdminCrudModel<ContentTypeRegistrationDTO>
{
    private readonly IContentTypeRegistry _contentTypes;

    public ContentTypeRegistrationAdminHandler(ContentTypeRegistrationModel writes, IContentStore<ContentTypeRegistrationDTO> store, IContentTypeRegistry contentTypes, IContentVariantScope? variantScope = null)
        : base(writes, store, variantScope)
    {
        _contentTypes = contentTypes ?? throw new ArgumentNullException(nameof(contentTypes));
    }

    public override bool IsCultureNeutral => true;

    public override string IndexViewPath => "~/Views/ContentTypeRegistration/Index.cshtml";

    public override string UpsertViewPath => "~/Views/ContentTypeRegistration/ContentTypeRegistrationUpsert.cshtml";

    public override async Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
    {
        var drafts = await Store.GetAllCurrentDraftsAsync(ct);
        return new ContentTypeRegistrationIndexViewModel
        {
            Registrations = drafts
                .OrderBy(r => r.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Order)
                .ThenBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            OrphanedKeys = drafts
                .Where(r => _contentTypes.Get(r.ContentTypeKey) == null)
                .Select(r => r.ContentTypeKey)
                .ToHashSet(StringComparer.OrdinalIgnoreCase),
        };
    }

    protected override string PickerTitle(ContentTypeRegistrationDTO item) => item.DisplayName;
}
