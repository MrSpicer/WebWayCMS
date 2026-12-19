namespace WebWayCMS.Admin.Partials;

/// <summary>One choice of the content a new translation starts from: a default-language version, or a blank slate.</summary>
/// <param name="Value">The <c>?from=</c> value: a version id, or <see cref="VariantStartingContentModel.BlankValue"/>.</param>
/// <param name="Label">What the admin reads, e.g. "Version 4 · Published".</param>
/// <param name="Selected">Whether the form currently shows this choice.</param>
public sealed record VariantStartOption(string Value, string Label, bool Selected);
