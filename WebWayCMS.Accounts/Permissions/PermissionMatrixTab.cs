namespace WebWayCMS.Accounts.Permissions;

/// <summary>One tab of a role's permission matrix: the kind of target its rows are.</summary>
public enum PermissionMatrixTab
{
    /// <summary>Everything and each content type, by the content actions.</summary>
    ContentTypes = 0,

    /// <summary>Each widget: view, use and configure.</summary>
    Widgets = 1,

    /// <summary>Each page type: view, use and configure.</summary>
    PageTypes = 2,

    /// <summary>Each field of a content type, and each setting of a widget or page type: view and edit.</summary>
    Fields = 3,

    /// <summary>The named permissions modules declare.</summary>
    Named = 4
}
