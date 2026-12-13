namespace WebWayCMS.Models.Editing;

/// <summary>Someone else with an editor open on the same item or page.</summary>
/// <param name="Name">Their display name.</param>
/// <param name="Screen">The kind of screen (<c>Form</c>, <c>PageZones</c>, <c>LayoutZones</c>, <c>Zone</c>).</param>
/// <param name="IsSelf">True for the caller's own other tabs.</param>
/// <param name="SinceUtc">When they opened it.</param>
public sealed record EditingPresenceEntry(string Name, string Screen, bool IsSelf, DateTime SinceUtc, string Variant = "");
