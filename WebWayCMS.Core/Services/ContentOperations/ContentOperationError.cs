namespace WebWayCMS.Services.ContentOperations;

/// <summary>Why a content operation did not happen.</summary>
/// <param name="Field">The field the error is about (its form model's property name), when it is about one.</param>
public sealed record ContentOperationError(ContentFailureKind Kind, string Message, string? Field = null)
{
    /// <summary>What went wrong underneath, when a value could not be read (e.g. text for a number).</summary>
    public Exception? Cause { get; init; }
}
