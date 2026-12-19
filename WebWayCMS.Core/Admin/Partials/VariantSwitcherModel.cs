namespace WebWayCMS.Admin.Partials;

/// <summary>The admin variant switcher: one axis of links per registered axis (language, plus a module's segments).</summary>
public sealed class VariantSwitcherModel
{
    public IReadOnlyList<VariantAxisModel> Axes { get; init; } = [];
}
