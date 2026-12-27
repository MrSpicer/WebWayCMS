namespace WebWayCMS.Services.ContentOperations;

/// <summary>A delete's outcome; <paramref name="DeletedDescendants"/> counts the items that went with it.</summary>
public sealed record ContentDeletion(bool Deleted, int DeletedDescendants = 0);
