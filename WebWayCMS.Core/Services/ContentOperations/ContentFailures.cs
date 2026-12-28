using System.Collections.Frozen;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Services.ContentOperations;

/// <summary>
/// The kind of a failure that a write handler or a store reports only by its message: the messages are the constants they
/// publish, compared whole. A failure whose kind is known where it is made names it itself
/// (<see cref="Controllers.Admin.Handlers.AdminSaveResult.FailureKind"/>).
/// </summary>
public static class ContentFailures
{
    private static readonly FrozenDictionary<string, ContentFailureKind> Kinds = Build();

    /// <summary>The kind of <paramref name="message"/>; <see cref="ContentFailureKind.Refused"/> for one not listed here.</summary>
    public static ContentFailureKind Of(string? message)
        => Find(message) ?? ContentFailureKind.Refused;

    /// <summary>The kind of <paramref name="message"/>; null for one not listed here.</summary>
    internal static ContentFailureKind? Find(string? message)
        => message != null && Kinds.TryGetValue(message, out var kind) ? kind : null;

    /// <summary>
    /// The kind of a guard's refusal: <see cref="ContentFailureKind.Refused"/> when the item's state is the reason (it needs
    /// approval, it is in the recycle bin), else <see cref="ContentFailureKind.Forbidden"/>.
    /// </summary>
    public static ContentFailureKind OfRefusal(string? reason)
        => IsAboutState(reason) ? ContentFailureKind.Refused : ContentFailureKind.Forbidden;

    /// <summary>Whether a guard refused because of the item's state, which the caller is told, not a missing right.</summary>
    public static bool IsAboutState(string? reason)
        => reason is PermissionLifecycleGuard.ApprovalRequiredMessage or RecycleBinLifecycleGuard.InBinMessage;

    private static FrozenDictionary<string, ContentFailureKind> Build()
    {
        var kinds = new Dictionary<string, ContentFailureKind>(StringComparer.Ordinal)
        {
            [ContentStore<PageDTO>.StaleVersionMessage] = ContentFailureKind.Stale,
            [ContentStore<PageDTO>.NotFoundMessage] = ContentFailureKind.NotFound,
            [ContentStore<PageDTO>.VariantNotFoundMessage] = ContentFailureKind.NotFound,
            [IContentWriteHandler.VersionNotFoundMessage] = ContentFailureKind.NotFound,
            [IContentZoneService.ItemNotFoundMessage] = ContentFailureKind.NotFound,
            [RecycleBinStore.NotInBinMessage] = ContentFailureKind.NotFound,
            [ContentSegments.TooLongMessage] = ContentFailureKind.Invalid,
            [ContentStore<PageDTO>.TenantContainmentMessage] = ContentFailureKind.Invalid,
            [ContentWriteHandler<PageDTO>.ReorderSetMessage] = ContentFailureKind.Invalid,
            [ContentWriteHandler<PageDTO>.ReorderDefaultVariantMessage] = ContentFailureKind.Invalid,
            [RecycleBinService.NewParentNotFoundMessage] = ContentFailureKind.Invalid,
            [RecycleBinService.NewParentInsideMessage] = ContentFailureKind.Invalid,
            [RecycleBinService.NewParentTypeMessage] = ContentFailureKind.Invalid,
            [IContentWriteHandler.ReorderNotSupportedMessage] = ContentFailureKind.NotSupported,
            [IContentWriteHandler.MoveNotSupportedMessage] = ContentFailureKind.NotSupported,
        };
        // What the gate says when a guard refuses without a reason of its own.
        foreach (var action in Enum.GetValues<ContentLifecycleAction>())
            kinds[ContentLifecycle.DeniedMessage(action)] = ContentFailureKind.Forbidden;
        return kinds.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
