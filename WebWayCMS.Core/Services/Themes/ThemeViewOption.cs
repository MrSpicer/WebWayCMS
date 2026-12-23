namespace WebWayCMS.Services.Themes;

/// <summary>A view choice for a picker: the stored value and the label shown (the value, with its themes when theme-specific).</summary>
public sealed record ThemeViewOption(string Value, string Label);
