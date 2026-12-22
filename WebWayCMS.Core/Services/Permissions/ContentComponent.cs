namespace WebWayCMS.Services.Permissions;

/// <summary>
/// The component an item renders through (a zone item's widget, a page's page type) and its settings as the form shows them:
/// one JSON object, its relation settings included as ids.
/// </summary>
public sealed record ContentComponent(string Key, string SettingsJson);
