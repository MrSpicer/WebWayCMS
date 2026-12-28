namespace WebWayCMS.Admin.Partials;

/// <summary>One switcher option: its label, the URL that reloads the screen with it selected, and whether it is current.</summary>
public sealed class VariantAxisOptionModel
{
    public string Label { get; init; } = string.Empty;
    public string Url { get; init; } = string.Empty;
    public bool IsCurrent { get; init; }

    /// <summary>The item's state in this option ("Live", "Draft", "No version"…), or null where the screen does not show it.</summary>
    public string? State { get; init; }
}
