using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

public sealed class FixtureInvariantModel : AdminCrudModel<FixtureInvariantDTO>
{
    private readonly IContentStore<FixtureInvariantDTO> _store;
    private readonly IMapper _mapper;
    private readonly bool _missing;

    public FixtureInvariantModel(IContentStore<FixtureInvariantDTO> store, IMapper mapper, AdminCrudServices services, bool missing = false)
        : base(services)
    {
        _store = store;
        _mapper = mapper;
        _missing = missing;
    }

    protected override IContentStore<FixtureInvariantDTO> Store => _store;
    protected override string VersionHistoryContentType => "fixtures";
    protected override string GetVersionHistoryBackUrl(string? parentKey = null) => "/wadmin/fixtures";
    protected override Task<List<FixtureInvariantDTO>> GetAllVersionsAsync(Guid nodeId, CancellationToken ct) => _store.GetAllVersionsAsync(nodeId, ct);
    protected override Task<bool> DeleteVersionCoreAsync(Guid id, CancellationToken ct) => _store.DeleteVersionAsync(id, ct);

    public override string ContentType => "fixtureinvariants";
    public override string DisplayName => "Fixture";
    public override string IndexViewPath => "i";
    public override string UpsertViewPath => "u";

    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default) => Task.FromResult<object>("index");

    public override Task<object?> GetUpsertViewModelAsync(Guid? id, Microsoft.AspNetCore.Http.IQueryCollection query, CancellationToken ct = default)
        => Task.FromResult<object?>(null);

    public override object CreateEmptyUpsertViewModel()
        => _missing ? new FixtureMissingInvariantUpsertViewModel() : new FixtureInvariantUpsertViewModel();

    protected override async Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
    {
        var vm = (FixtureInvariantUpsertViewModel)model;
        var result = await _store.SaveDraftAsync(_mapper.Map<FixtureInvariantDTO>(vm), vm.ExpectedVersionNumber, ct);
        return new AdminSaveResult(result.Success, result.ErrorMessage, NodeId: result.NodeId);
    }
}
