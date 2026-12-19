using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.ContentBlock;

/// <summary>The content block admin screens. Writes go through <see cref="ContentBlockModel"/>.</summary>
public sealed class ContentBlockAdminHandler : AdminCrudModel<ContentBlockDTO>
{
    private readonly IMapper _mapper;

    public ContentBlockAdminHandler(ContentBlockModel writes, IContentStore<ContentBlockDTO> store, IMapper mapper, IContentVariantScope? variantScope = null)
        : base(writes, store, variantScope)
    {
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    public override string IndexViewPath => "~/Views/AdminContentBlock/ContentBlocks.cshtml";

    public override string UpsertViewPath => "~/Views/AdminContentBlock/ContentBlockUpsert.cshtml";

    public Task<ContentBlockIndexViewModel> GetContentBlockIndexAsync(CancellationToken ct = default)
        => GetContentBlockIndexAsync(0, ContentPaging.DefaultTake, ct);

    public async Task<ContentBlockIndexViewModel> GetContentBlockIndexAsync(int skip, int take, CancellationToken ct = default)
    {
        // The chain read, so a block not translated into the selected variant shows its fallback, marked by the
        // variant the shown draft belongs to; the default variant keeps the plain read (and its SQL).
        var page = await Store.GetCurrentDraftsInChainPageAsync(skip, take, ct);
        var items = page.Items.Select(d =>
        {
            var item = _mapper.Map<ContentBlockItemViewModel>(d);
            item.SourceCulture = d.Version.Culture;
            item.SourceSegment = d.Version.Segment;
            return item;
        }).ToList();
        return new ContentBlockIndexViewModel { ContentBlocks = items, Paging = ListPaging.Of(page) };
    }

    // IAdminCrudHandler members
    public override async Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => await GetContentBlockIndexAsync(ct);

    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        return await GetContentBlockIndexAsync(skip, take, ct);
    }
}
