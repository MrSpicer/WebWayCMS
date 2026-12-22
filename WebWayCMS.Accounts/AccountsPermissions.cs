namespace WebWayCMS.Accounts;

/// <summary>The named permissions of the Accounts module. Their keys are stored in rules: never change one.</summary>
public static class AccountsPermissions
{
    /// <summary>Invite, edit, lock and delete users, and grant them roles.</summary>
    public const string ManageUsers = "users.manage";

    /// <summary>Create and change roles and their permission rules.</summary>
    public const string ManageRoles = "roles.manage";

    internal static void Declare(IWebWayCmsBuilder cms)
    {
        cms.AddPermission(ManageUsers, "Manage users", "Accounts");
        cms.AddPermission(ManageRoles, "Manage roles and permissions", "Accounts");
    }
}
