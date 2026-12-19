using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Image;

/// <summary>The image admin screens. Writes go through <see cref="ImageModel"/>.</summary>
public sealed class ImageAdminHandler : AdminCrudModel<ImageDTO>
{
    private readonly IMapper _mapper;

    public ImageAdminHandler(ImageModel writes, IContentStore<ImageDTO> store, IMapper mapper, IContentVariantScope? variantScope = null)
        : base(writes, store, variantScope)
    {
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    public override string IndexViewPath => "~/Views/AdminImage/Images.cshtml";

    public override string UpsertViewPath => "~/Views/AdminImage/ImageUpsert.cshtml";

    public Task<ImageIndexViewModel> GetImageIndexAsync(CancellationToken ct = default)
        => GetImageIndexAsync(0, ContentPaging.DefaultTake, ct);

    public async Task<ImageIndexViewModel> GetImageIndexAsync(int skip, int take, CancellationToken ct = default)
    {
        // The chain read, so an image not translated into the selected variant shows its fallback, marked by the
        // variant the shown draft belongs to; the default variant keeps the plain read (and its SQL).
        var page = await Store.GetCurrentDraftsInChainPageAsync(skip, take, ct);
        var items = page.Items.Select(d =>
        {
            var item = _mapper.Map<ImageItemViewModel>(d);
            item.SourceCulture = d.Version.Culture;
            item.SourceSegment = d.Version.Segment;
            return item;
        }).ToList();
        return new ImageIndexViewModel { Images = items, Paging = ListPaging.Of(page) };
    }

    // IAdminCrudHandler members
    public override async Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => await GetImageIndexAsync(ct);

    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        return await GetImageIndexAsync(skip, take, ct);
    }
}
