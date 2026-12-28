namespace WebWayCMS.Services.ContentOperations;

/// <summary>A content operation's outcome: its value, or the error that stopped it.</summary>
public sealed record ContentOperationResult<T>
{
    /// <summary>
    /// The answer. A write that the handler itself refused has its answer here next to <see cref="Error"/>, for a caller that
    /// passes that answer on; a check that stopped the operation before leaves it empty.
    /// </summary>
    public T? Value { get; init; }

    /// <summary>Why the operation did not happen; null when it did.</summary>
    public ContentOperationError? Error { get; init; }

    /// <summary>The fields (camelCase) of a form that were emptied because the caller may not view them.</summary>
    public IReadOnlyList<string> HiddenFields { get; init; } = [];

    /// <summary>The version number of the item's current draft in the caller's variant (after a version's restore, in that version's), where the operation knows it: for a write, the number that write left it at.</summary>
    public int? VersionNumber { get; init; }

    /// <summary>The item, where the operation finds it out and its caller did not name it (a version's restore).</summary>
    public Guid? NodeId { get; init; }

    public bool Success => Error == null;

    public static implicit operator ContentOperationResult<T>(ContentOperationError error) => new() { Error = error };

    public static implicit operator ContentOperationResult<T>(T value) => new() { Value = value };
}
