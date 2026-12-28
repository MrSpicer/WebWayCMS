namespace WebWayCMS.Services.ContentOperations;

/// <summary>A page of the recycle bin, newest first; <see cref="Total"/> counts every match.</summary>
public sealed record DeletedContentPage(IReadOnlyList<DeletedContentEntry> Items, int Total, int Skip, int Take);
