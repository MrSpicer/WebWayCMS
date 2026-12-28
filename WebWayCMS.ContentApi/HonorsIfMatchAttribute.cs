namespace WebWayCMS.ContentApi;

/// <summary>Marks a write that checks <c>If-Match</c>. Any other write refuses the header, which would promise a check nobody makes.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class HonorsIfMatchAttribute : Attribute;
