namespace WebWayCMS.Admin.Localization;

/// <summary>
/// Every text the admin scripts (admin.js, the zone editor, the pickers) show through <c>WebWayText</c>: the keys a layout translates into
/// <c>&lt;html data-cms-text&gt;</c> (<see cref="WebWayCMS.Forms.Localization.CmsScriptText"/>). A new script text is
/// added here and to the package's resources; the completeness test checks both.
/// </summary>
public static class AdminScriptTexts
{
    public static IReadOnlyList<string> Keys { get; } =
    [
        "Add",
        "Add Widget",
        "Add {0}",
        "Cannot delete: Item ID not found.",
        "Cannot edit: Item ID not found.",
        "Cannot open settings: item ID not found.",
        "Close",
        "Confirm Delete",
        "Create or edit related content",
        "Default",
        "Delete",
        "Delete \"{0}\" and its {1} {2}? This cannot be undone.",
        "Delete \"{0}\"? This cannot be undone.",
        "Edit",
        "Edit Widget",
        "Failed to delete",
        "Failed to delete widget: {0}",
        "Failed to load available views",
        "Failed to load configuration form",
        "Failed to load entities",
        "Failed to load form",
        "Failed to load item",
        "Failed to load item data",
        "Failed to load the permissions",
        "Failed to load the settings form",
        "Failed to load widget data: {0}",
        "Failed to load {0}",
        "Failed to move widget",
        "Failed to move widget: {0}",
        "Failed to save",
        "Failed to save settings",
        "Failed to save the permissions",
        "Failed to save widget: {0}",
        "Loading permissions…",
        "Loading {0}...",
        "Move \"{0}\" and its {1} {2} to the recycle bin? They can be restored from there.",
        "Move \"{0}\" to the recycle bin? It can be restored from there.",
        "Move down",
        "Move to recycle bin",
        "Move up",
        "Please select a component.",
        "Remove",
        "Remove \"{0}\" and the 1 widget inside it? They stay in their history and can be restored from there.",
        "Remove \"{0}\" and the {1} widgets inside it? They stay in their history and can be restored from there.",
        "Remove \"{0}\"? It stays in its history and can be restored from there.",
        "Request failed",
        "Select",
        "Select {0}",
        "The new order could not be saved.",
        "Time zone: {0}",
        "Unknown entity type: {0}",
        "Widget Settings — {0}",
        "Zone Permissions — {0}",
        "child item",
        "child items",
        "local",
        "this item",
        "this widget",
        "widget",
        "{0} Settings"
    ];
}
