using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.ContentBlock;

public sealed class ContentBlockModel : ContentWriteHandler<ContentBlockDTO>
{
    private readonly IContentStore<ContentBlockDTO> _store;

    private readonly IMapper _mapper;

    protected override IContentStore<ContentBlockDTO> Store => _store;

    public override string ContentType => "contentblocks";

    public override string DisplayName => "Content Block";

    public ContentBlockModel(IContentStore<ContentBlockDTO> store, IMapper mapper, ContentWriteServices services)
        : base(services)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    public Task<ContentBlockUpsertViewModel?> GetUpsertModelAsync(Guid? nodeId, CancellationToken ct = default)
        => LoadUpsertAsync(nodeId, _mapper.Map<ContentBlockUpsertViewModel>, ct);

    public Task<VersionHistoryViewModel?> GetVersionHistoryAsync(Guid nodeId, CancellationToken ct = default)
        => BuildVersionHistoryAsync(nodeId, ct: ct);

    public override Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => MapRestoreAsync(historicalId, _mapper.Map<ContentBlockUpsertViewModel>, ct);

    public override async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => await GetUpsertModelAsync(id, ct);

    public override object CreateEmptyUpsertViewModel() => new ContentBlockUpsertViewModel();

    protected override Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
    {
        var vm = (ContentBlockUpsertViewModel)model;
        return SaveDraftAsync(_mapper.Map<ContentBlockDTO>(vm), vm, "An error occurred while saving the content block.", ct);
    }
}
