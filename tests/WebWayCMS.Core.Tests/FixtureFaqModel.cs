using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

/// <summary>A host-style model: nothing relation-specific beyond the constructor parameters.</summary>
public sealed class FixtureFaqModel : ContentWriteHandler<FixtureFaqDTO>
{
    private readonly IContentStore<FixtureFaqDTO> _store;
    private readonly IMapper _mapper;

    public FixtureFaqModel(IContentStore<FixtureFaqDTO> store, IMapper mapper, ContentWriteServices services)
        : base(services)
    {
        _store = store;
        _mapper = mapper;
    }

    protected override IContentStore<FixtureFaqDTO> Store => _store;
    protected override string VersionHistoryContentType => "faqs";
    protected override string GetVersionHistoryBackUrl(string? parentKey = null) => "/wadmin/faqs";
    protected override Task<List<FixtureFaqDTO>> GetAllVersionsAsync(Guid nodeId, CancellationToken ct) => _store.GetAllVersionsAsync(nodeId, ct);
    protected override Task<bool> DeleteVersionCoreAsync(Guid id, CancellationToken ct) => _store.DeleteVersionAsync(id, ct);

    public override string ContentType => "faqs";
    public override string DisplayName => "FAQ";


    public override async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => id is { } nodeId && await _store.GetCurrentDraftAsync(nodeId, ct) is { } dto
            ? _mapper.Map<FixtureFaqUpsertViewModel>(dto)
            : null;

    public override object CreateEmptyUpsertViewModel() => new FixtureFaqUpsertViewModel();

    protected override async Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
    {
        var vm = (FixtureFaqUpsertViewModel)model;
        var result = await _store.SaveDraftAsync(_mapper.Map<FixtureFaqDTO>(vm), vm.ExpectedVersionNumber, ct);
        return new AdminSaveResult(result.Success, result.ErrorMessage, NodeId: result.NodeId);
    }

    protected override Task<bool> DeleteSelfAsync(Guid id, CancellationToken ct = default) => _store.DeleteAsync(id, softDelete: false, ct);

}
