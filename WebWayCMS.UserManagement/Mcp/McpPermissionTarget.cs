namespace WebWayCMS.Mcp;

/// <summary>
/// Something a rule can be on: everything, a content type, a field (<c>{contentType}/{field}</c> or <c>{widget}/{setting}</c>),
/// a widget or a page type.
/// </summary>
public sealed record McpPermissionTarget(string Kind, string? Key, string Name, string? ContentType);
