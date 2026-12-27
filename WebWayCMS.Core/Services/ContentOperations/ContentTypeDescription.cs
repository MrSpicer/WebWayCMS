namespace WebWayCMS.Services.ContentOperations;

/// <summary>The fields of a content type's form.</summary>
public sealed record ContentTypeDescription(string ContentType, string DisplayName, IReadOnlyList<ContentFieldInfo> Fields);
