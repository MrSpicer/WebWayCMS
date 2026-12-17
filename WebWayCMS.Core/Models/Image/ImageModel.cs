using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Image;

public sealed class ImageModel : AdminCrudModel<ImageDTO>, IImageModel
{
    private readonly IContentStore<ImageDTO> _store;
    private readonly IMapper _mapper;
    private readonly IMediaLibrary _mediaLibrary;
    private readonly ICmsTransaction _transaction;

    internal const string BlobMissingMessage = "That image file could not be found. Upload the image again.";

    protected override IContentStore<ImageDTO> Store => _store;

    public override string ContentType => "images";
    public override string DisplayName => "Image";
    public override string IndexViewPath => "~/Views/AdminImage/Images.cshtml";
    public override string UpsertViewPath => "~/Views/AdminImage/ImageUpsert.cshtml";

    public ImageModel(IContentStore<ImageDTO> store, IMapper mapper, IMediaLibrary mediaLibrary, ICmsTransaction transaction,
        AdminCrudServices services)
        : base(services)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
        _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));
        _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
    }

    public async Task<ImageViewModel?> GetViewModelByNodeIdAsync(Guid nodeId, CancellationToken ct = default)
    {
        var dto = await _store.GetAsync(nodeId, ct);
        if (dto == null) return null;

        var vm = _mapper.Map<ImageViewModel>(dto);

        // Dimensions and content type live on the shared media catalog, not on the content row, so
        // that re-using one upload across many items cannot leave them disagreeing.
        var blob = await _mediaLibrary.GetMetadataAsync(dto.BlobHash, ct);
        if (blob != null)
        {
            vm.ContentType = blob.ContentType;
            vm.Width = blob.Width;
            vm.Height = blob.Height;
            vm.OriginalFileName = blob.OriginalFileName;
        }

        return vm;
    }

    public Task<ImageIndexViewModel> GetImageIndexAsync(CancellationToken ct = default)
        => GetImageIndexAsync(0, ContentPaging.DefaultTake, ct);

    public async Task<ImageIndexViewModel> GetImageIndexAsync(int skip, int take, CancellationToken ct = default)
    {
        // The chain read, so an image not translated into the selected variant shows its fallback, marked by the
        // variant the shown draft belongs to; the default variant keeps the plain read (and its SQL).
        var page = await _store.GetCurrentDraftsInChainPageAsync(skip, take, ct);
        var items = page.Items.Select(d =>
        {
            var item = _mapper.Map<ImageItemViewModel>(d);
            item.SourceCulture = d.Version.Culture;
            item.SourceSegment = d.Version.Segment;
            return item;
        }).ToList();
        return new ImageIndexViewModel { Images = items, Paging = ListPaging.Of(page) };
    }

    public Task<ImageUpsertViewModel?> GetUpsertModelAsync(Guid? nodeId, CancellationToken ct = default)
        => LoadUpsertAsync(nodeId, _mapper.Map<ImageUpsertViewModel>, ct);

    public Task<VersionHistoryViewModel?> GetVersionHistoryAsync(Guid nodeId, CancellationToken ct = default)
        => BuildVersionHistoryAsync(nodeId, ct: ct);

    public override Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => MapRestoreAsync(historicalId, _mapper.Map<ImageUpsertViewModel>, ct);

    // IAdminCrudHandler members
    public override async Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => await GetImageIndexAsync(ct);

    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        return await GetImageIndexAsync(skip, take, ct);
    }

    public override async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => await GetUpsertModelAsync(id, ct);

    public override object CreateEmptyUpsertViewModel() => new ImageUpsertViewModel();

    protected override async Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
    {
        var vm = (ImageUpsertViewModel)model;

        // The hash must name a blob that actually exists: it arrives as an ordinary string field, so
        // an MCP client or a seed file can set it to anything.
        var blob = await _mediaLibrary.GetMetadataAsync(vm.BlobHash, ct);
        if (blob == null)
            return new AdminSaveResult(false, BlobMissingMessage);

        // The foreign key from Images.BlobHash refuses the save when a media delete removed the blob after
        // the check above. The save runs in a transaction so that failure is rolled back with a clean change
        // tracker; it is then reported as the missing file it is, not as a concurrent edit or an error.
        AdminSaveResult? saved = null;
        try
        {
            await _transaction.RunAsync(async token =>
            {
                saved = await SaveDraftAsync(_mapper.Map<ImageDTO>(vm), vm, "An error occurred while saving the image.", token);
                return saved.Success;
            }, ct);
        }
        catch (DbUpdateException)
        {
            if (await _mediaLibrary.GetMetadataAsync(vm.BlobHash, ct) == null)
                return new AdminSaveResult(false, BlobMissingMessage);
            throw;
        }

        if (!saved!.Success && await _mediaLibrary.GetMetadataAsync(vm.BlobHash, ct) == null)
            return new AdminSaveResult(false, BlobMissingMessage);
        return saved;
    }
}
