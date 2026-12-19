namespace WebWayCMS.Services.Variants;

/// <summary>
/// One axis of the admin variant switcher. The free culture axis is shipped; a paid module adds its segment axis
/// (or any other) by registering an implementation, with no core UI change. The switcher offers each axis's options
/// and reloads the screen with the selected values as <c>?culture=…</c>/<c>?segment=…</c>.
/// </summary>
public interface IContentVariantAxis
{
    /// <summary>The query/form parameter this axis selects, e.g. <c>culture</c> or <c>segment</c>.</summary>
    string Name { get; }

    /// <summary>The label the switcher shows (e.g. "Language").</summary>
    string Label { get; }

    /// <summary>The choices to offer; an empty value means the axis's default position.</summary>
    IReadOnlyList<ContentVariantAxisOption> GetOptions();
}
