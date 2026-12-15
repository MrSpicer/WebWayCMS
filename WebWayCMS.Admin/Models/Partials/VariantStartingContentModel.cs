namespace WebWayCMS.Admin.Partials;

/// <summary>
/// The "start from" picker shown on the edit form of an item that has no version in the selected language yet: the
/// default language's versions (latest published preselected, else the current draft) or a blank slate.
/// </summary>
/// <param name="Options">The choices, the one the form shows marked selected.</param>
public sealed record VariantStartingContentModel(IReadOnlyList<VariantStartOption> Options)
{
    /// <summary>The ViewData key the edit form reads the picker from.</summary>
    public const string ViewDataKey = "Variant:StartingContent";

    /// <summary>The query key naming the choice.</summary>
    public const string QueryKey = "from";

    /// <summary>The choice that starts the translation with its text fields empty.</summary>
    public const string BlankValue = "blank";
}
