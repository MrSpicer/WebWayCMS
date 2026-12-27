namespace WebWayCMS.Attributes;

/// <summary>
/// Keeps a field of a content type's form, or a setting of a widget or page type, out of the content delivery API, which
/// otherwise returns every one of them to anyone. The admin, MCP and the management API still have it.
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class NotDeliveredAttribute : Attribute;
