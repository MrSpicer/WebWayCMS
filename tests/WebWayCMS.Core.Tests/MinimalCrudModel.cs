using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

/// <summary>
/// Minimal ContentWriteHandler that does NOT override GetRestoreVersionViewModelAsync, so the base
/// virtual (returns null) is executed for coverage.
/// </summary>
internal sealed class MinimalCrudModel : ContentWriteHandler<ContentBlockDTO>
{
    public MinimalCrudModel(IContentStore<ContentBlockDTO> store, ContentWriteServices services)
        : base(services)
    {
        _store = store;
    }

    private readonly IContentStore<ContentBlockDTO> _store;

    protected override IContentStore<ContentBlockDTO> Store => _store;

    public bool SaveUpsertCoreCalled { get; private set; }

    protected override string VersionHistoryContentType => "minimal-crud";
    protected override string GetVersionHistoryBackUrl(string? parentKey = null) => "/minimal-crud";
    protected override Task<List<ContentBlockDTO>> GetAllVersionsAsync(Guid nodeId, CancellationToken ct) => Task.FromResult(new List<ContentBlockDTO>());
    public bool DeleteVersionResult { get; set; } = true;

    protected override Task<bool> DeleteVersionCoreAsync(Guid id, CancellationToken ct) => Task.FromResult(DeleteVersionResult);

    public override string ContentType => "minimal-crud";
    public override string DisplayName => "Minimal Crud";

    public override Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default) => Task.FromResult<object?>(null);
    public override object CreateEmptyUpsertViewModel() => new object();

    protected override Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
    {
        SaveUpsertCoreCalled = true;
        return Task.FromResult(new AdminSaveResult(true));
    }

    protected override Task<bool> DeleteSelfAsync(Guid id, CancellationToken ct = default) => Task.FromResult(true);
}
