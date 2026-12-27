using System.Text.Json.Serialization;

using WebWayCMS.Data.Services;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.Controllers.Admin.Handlers;

public sealed record AdminSaveResult(bool Success, string? ErrorMessage = null, string? ErrorField = null, Guid? NodeId = null)
{
    private readonly ContentFailureKind? _failureKind;

    /// <summary>
    /// Why the save failed, for a caller that answers with a status; null on success. Set where the reason is known, else an
    /// error on a field is <see cref="ContentFailureKind.Invalid"/> and any other is found by <see cref="ContentFailures.Of"/>.
    /// It is a hint next to the message: never serialized, and no part of the result's equality.
    /// </summary>
    [JsonIgnore]
    public ContentFailureKind? FailureKind
    {
        get => Success ? null : _failureKind ?? (ErrorField != null ? ContentFailureKind.Invalid : ContentFailures.Of(ErrorMessage));
        init => _failureKind = value;
    }

    /// <summary>A store write's outcome as an admin result: success, or failure with the store's message.</summary>
    public static AdminSaveResult FromWrite(ContentWriteResult result)
        => result.Success ? new AdminSaveResult(true) : new AdminSaveResult(false, result.ErrorMessage);

    /// <summary>A write the lifecycle gate refused, with the guard's reason.</summary>
    public static AdminSaveResult Denied(string? reason)
        => new(false, reason) { FailureKind = ContentFailures.OfRefusal(reason) };

    /// <summary>A write a field rule refused.</summary>
    public static AdminSaveResult FieldDenied(string reason)
        => new(false, reason) { FailureKind = ContentFailureKind.Forbidden };

    /// <summary>A write to an item that does not exist.</summary>
    public static AdminSaveResult NotFound(string message)
        => new(false, message) { FailureKind = ContentFailureKind.NotFound };

    /// <summary>A write the content type does not have.</summary>
    public static AdminSaveResult NotSupported(string message)
        => new(false, message) { FailureKind = ContentFailureKind.NotSupported };

    public bool Equals(AdminSaveResult? other)
        => other is not null
           && (Success, ErrorMessage, ErrorField, NodeId) == (other.Success, other.ErrorMessage, other.ErrorField, other.NodeId);

    public override int GetHashCode() => HashCode.Combine(Success, ErrorMessage, ErrorField, NodeId);
}
