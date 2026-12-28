namespace WebWayCMS.Services.ContentOperations;

/// <summary>Describes a single editable field of a content type's form.</summary>
public sealed record ContentFieldInfo(
    string Name,
    string Label,
    string EditorType,
    bool Required,
    string? HelpText,
    int Order,
    ContentRelationInfo? Relation = null);
