namespace WebWayCMS.Presentation.Localization;

/// <summary>
/// Every text the account and form scripts (validation.js, passkeys.js, api-tokens.js) show through <c>WebWayText</c>: the keys a layout translates into
/// <c>&lt;html data-cms-text&gt;</c> (<see cref="WebWayCMS.Forms.Localization.CmsScriptText"/>). A new script text is
/// added here and to the package's resources; the completeness test checks both.
/// </summary>
public static class PresentationScriptTexts
{
    public static IReadOnlyList<string> Keys { get; } =
    [
        "Copied",
        "Could not begin passkey creation.",
        "Could not begin passkey sign-in.",
        "Failed to add passkey.",
        "Passkey sign-in failed.",
        "Please enter a valid value.",
        "Press Ctrl+C",
        "This field is required.",
        "Value exceeds the maximum.",
        "Value is below the minimum.",
        "Value is too long.",
        "Value is too short."
    ];
}
