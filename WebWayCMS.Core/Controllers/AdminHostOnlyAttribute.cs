namespace WebWayCMS.Controllers;

/// <summary>
/// Marks a controller that only an admin host serves. A module that also runs on a rendering-only host puts it on its
/// admin screens: there the controller is left out, as its services are.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AdminHostOnlyAttribute : Attribute;
