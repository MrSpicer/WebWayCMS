namespace WebWayCMS.Services.Variants;

/// <summary>One choice of an <see cref="IContentVariantAxis"/>: the value in the query/form and its display label.</summary>
public sealed class ContentVariantAxisOption
{
    public string Value { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;
}
