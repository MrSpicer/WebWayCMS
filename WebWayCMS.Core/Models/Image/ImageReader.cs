using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Image;

/// <inheritdoc cref="IImageReader"/>
public sealed class ImageReader : IImageReader
{
    private readonly IContentStore<ImageDTO> _store;
    private readonly IMapper _mapper;
    private readonly IMediaLibrary _mediaLibrary;

    public ImageReader(
        IContentStore<ImageDTO> store,
        IMapper mapper,
        IMediaLibrary mediaLibrary)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
        _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));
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
}
