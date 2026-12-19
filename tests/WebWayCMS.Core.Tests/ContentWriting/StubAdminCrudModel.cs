using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests.ContentWriting;

/// <summary>An <see cref="AdminCrudModel{TDto}"/> over any write handler, a substitute included.</summary>
internal sealed class StubAdminCrudModel(IContentWriteHandler writes, IContentStore<ContentBlockDTO> store)
    : AdminCrudModel<ContentBlockDTO>(writes, store)
{
    public override string IndexViewPath => "i";
    public override string UpsertViewPath => "u";

    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default) => Task.FromResult<object>("index");
}
