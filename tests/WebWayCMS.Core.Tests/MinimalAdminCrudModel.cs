using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

/// <summary>An <see cref="AdminCrudModel{TDto}"/> that overrides little more than what is abstract, so the base defaults run.</summary>
internal sealed class MinimalAdminCrudModel(MinimalCrudModel writes, IContentStore<ContentBlockDTO> store)
    : AdminCrudModel<ContentBlockDTO>(writes, store)
{
    public override string IndexViewPath => "i";
    public override string UpsertViewPath => "u";

    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default) => Task.FromResult<object>("index");
    public override Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default) => Task.FromResult(Enumerable.Empty<object>());
}
