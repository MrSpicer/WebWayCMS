namespace WebWayCMS.Accounts.Tokens;

/// <summary>A ready-to-paste piece of configuration or command holding a new token.</summary>
/// <param name="Text">What to do with it, in English; the translation comes from any package's resource.</param>
/// <param name="Code">The text to paste.</param>
/// <param name="CopyLabel">The copy button's English text.</param>
public sealed record ApiTokenSetup(string Text, string Code, string CopyLabel);
