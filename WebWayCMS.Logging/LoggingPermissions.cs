namespace WebWayCMS.Logging;

/// <summary>The named permissions of the Logging module. Their keys are stored in rules: never change one.</summary>
public static class LoggingPermissions
{
    /// <summary>Read the database log.</summary>
    public const string View = "logs.view";

    internal static void Declare(IWebWayCmsBuilder cms) => cms.AddPermission(View, "View logs", "Logging");
}
