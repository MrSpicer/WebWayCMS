using WebWayCMS.Data.Models;

namespace WebWayCMS.Admin;

/// <summary>The named permissions of the Admin module. Their keys are stored in rules: never change one.</summary>
public static class AdminPermissions
{
    /// <summary>Open the admin at <c>/wadmin</c>. What can be done there is decided by the other permissions.</summary>
    public const string Use = "admin.use";

    internal static void Declare(IWebWayCmsBuilder cms)
    {
        cms.AddPermission(Use, "Use the admin", "Admin");
        cms.AddDefaultPermissionRule(UserProfileRules.EditorRole, Use);
    }
}
