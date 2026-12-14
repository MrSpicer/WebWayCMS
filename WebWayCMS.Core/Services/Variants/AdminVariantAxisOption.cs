namespace WebWayCMS.Services.Variants;

/// <summary>One choice of an <see cref="IAdminVariantAxis"/>: the value in the query/form and its display label.</summary>
public sealed class AdminVariantAxisOption
{
    public string Value { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;
}
