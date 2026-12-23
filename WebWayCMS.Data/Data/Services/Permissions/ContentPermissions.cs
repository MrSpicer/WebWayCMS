namespace WebWayCMS.Data.Services.Permissions;

/// <summary>The permissions that apply to content, on any target. Their keys are stored in rules: never change one.</summary>
public static class ContentPermissions
{
    /// <summary>Every permission, content actions and named ones alike.</summary>
    public const string All = "*";

    public const string View = "content.view";
    public const string Create = "content.create";
    public const string Edit = "content.edit";
    public const string Delete = "content.delete";
    public const string Publish = "content.publish";
    public const string Unpublish = "content.unpublish";
    public const string Restore = "content.restore";
    public const string Move = "content.move";
    public const string Submit = "content.submit";
    public const string Approve = "content.approve";
    public const string Reject = "content.reject";
    public const string ApproveOwn = "content.approve-own";

    /// <summary>See the item in the recycle bin and bring it back.</summary>
    public const string RestoreDeleted = "content.restore-deleted";

    /// <summary>Delete the item for good from the recycle bin.</summary>
    public const string Purge = "content.purge";

    /// <summary>Replace chosen personal data in every version of an item (the redaction action).</summary>
    public const string Redact = "content.redact";

    /// <summary>The content actions with their English names, in display order.</summary>
    public static IReadOnlyList<PermissionDefinition> Definitions { get; } =
    [
        Content(View, "View"),
        Content(Create, "Create"),
        Content(Edit, "Edit"),
        Content(Delete, "Delete"),
        Content(Publish, "Publish"),
        Content(Unpublish, "Unpublish"),
        Content(Restore, "Restore a version"),
        Content(Move, "Move and reorder"),
        Content(Submit, "Submit for approval"),
        Content(Approve, "Approve"),
        Content(Reject, "Reject"),
        Content(ApproveOwn, "Approve own changes"),
        Content(RestoreDeleted, "Restore deleted"),
        Content(Purge, "Delete for good"),
        Content(Redact, "Redact personal data"),
    ];

    private static PermissionDefinition Content(string key, string name)
        => new(key, name, PermissionKind.ContentAction, "Kernel");
}
