namespace WebWayCMS.Admin.Partials;

/// <summary>One switcher axis (e.g. Language): its label and its options, each with the URL that selects it.</summary>
public sealed class VariantAxisModel
{
    public string Name { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public IReadOnlyList<VariantAxisOptionModel> Options { get; init; } = [];
}
