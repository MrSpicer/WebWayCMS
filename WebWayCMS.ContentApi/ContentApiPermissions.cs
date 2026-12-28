namespace WebWayCMS.ContentApi;

/// <summary>The named permissions of the management API. Their keys are stored in rules: never change one.</summary>
public static class ContentApiPermissions
{
    /// <summary>Call the management API, with a token or from the admin.</summary>
    public const string Use = "api.use";
}
