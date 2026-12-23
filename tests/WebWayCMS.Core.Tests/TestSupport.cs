using NSubstitute;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Services.Relations;
using WebWayCMS.Tests;

namespace WebWayCMS.Core.Tests;

internal static class TestSupport
{
    /// <summary>Builds a real IMapper from the production mapping profiles, the module under test's included.</summary>
    public static IMapper CreateMapper() =>
        new MapperConfiguration(c =>
        {
            foreach (var profile in ModuleAssemblies.All.SelectMany(a => a.GetTypes())
                         .Where(t => t.IsSubclassOf(typeof(Profile)) && t.Name.EndsWith("MappingProfile", StringComparison.Ordinal)))
                c.AddProfile((Profile)Activator.CreateInstance(profile)!);
        }).CreateMapper();

    /// <summary>A relation binder that accepts every model (the binder has its own tests).</summary>
    public static IRelationBinder AcceptingBinder()
    {
        var binder = Substitute.For<IRelationBinder>();
        binder.ValidateAsync(Arg.Any<object>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((AdminSaveResult?)null);
        return binder;
    }

    /// <summary>A transaction that just runs its work (commit/rollback are the real one's, tested in Data).</summary>
    public static ICmsTransaction PassThroughTransaction()
    {
        var transaction = Substitute.For<ICmsTransaction>();
        transaction.RunAsync(Arg.Any<Func<CancellationToken, Task<bool>>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<Func<CancellationToken, Task<bool>>>()(c.Arg<CancellationToken>()));
        return transaction;
    }

    /// <summary>
    /// A delete service that only runs the model's own delete (no relation descendants), so a model's
    /// <c>DeleteAsync</c> exercises its <c>DeleteSelfAsync</c>. The real cascade has its own tests.
    /// </summary>
    public static IContentDeleteService PassThroughDeletes() => new PassThroughDeleteService();

    private sealed class PassThroughDeleteService : IContentDeleteService
    {
        public async Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> DeleteAsync(
            Guid nodeId, Func<Guid, CancellationToken, Task<bool>> deleteSelf, CancellationToken ct = default)
            => (await deleteSelf(nodeId, ct), null, 0);

        public Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> MoveToBinAsync(Guid nodeId, CancellationToken ct = default)
            => Task.FromResult<(bool, string?, int)>((true, null, 0));

        public Task<(bool Success, string? ErrorMessage)> PurgeAsync(Guid entryId, CancellationToken ct = default)
            => Task.FromResult<(bool, string?)>((true, null));
    }
}
