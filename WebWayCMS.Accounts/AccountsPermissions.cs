namespace WebWayCMS.Accounts;

/// <summary>The named permissions of the Accounts module. Their keys are stored in rules: never change one.</summary>
public static class AccountsPermissions
{
    /// <summary>Invite, edit, lock and delete users, and grant them roles.</summary>
    public const string ManageUsers = "users.manage";

    /// <summary>Create and change roles and their permission rules.</summary>
    public const string ManageRoles = "roles.manage";

    /// <summary>Export a user's personal data, on every site the data spans.</summary>
    public const string ExportUserData = "users.export";

    /// <summary>Purge a user for good, on every site the user has access to.</summary>
    public const string PurgeUserData = "users.purge";

    internal static void Declare(IWebWayCmsBuilder cms)
    {
        cms.AddPermission(ManageUsers, "Manage users", "Accounts");
        cms.AddPermission(ManageRoles, "Manage roles and permissions", "Accounts");
    }

    /// <summary>The permissions of personal data export and erasure (declared separately so the core user-management test keeps its list).</summary>
    internal static void DeclarePersonalData(IWebWayCmsBuilder cms)
    {
        cms.AddPermission(ExportUserData, "Export user data", "Accounts");
        cms.AddPermission(PurgeUserData, "Purge user data", "Accounts");
    }
}
