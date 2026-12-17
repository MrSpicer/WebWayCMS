using NSubstitute;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Core.Tests;

/// <summary>Stubs a substitute content store's current-draft reads, full and paged, from one list.</summary>
internal static class ContentStoreStubs
{
    /// <summary>
    /// <see cref="IContentStore{T}.GetAllCurrentDraftsAsync"/> returns <paramref name="drafts"/> and
    /// <see cref="IContentStore{T}.GetCurrentDraftsPageAsync"/> (with its fallback-chain twin) pages them in order.
    /// </summary>
    public static void StubCurrentDrafts<T>(this IContentStore<T> store, params T[] drafts) where T : class, IVersionedContent
    {
        store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(_ => drafts.ToList());
        store.GetCurrentDraftsPageAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci => ContentPage<T>.From(drafts, ci.ArgAt<int>(0), ci.ArgAt<int>(1)));
        store.GetCurrentDraftsInChainPageAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci => ContentPage<T>.From(drafts, ci.ArgAt<int>(0), ci.ArgAt<int>(1)));
    }
}
