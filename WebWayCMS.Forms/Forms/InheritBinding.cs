namespace WebWayCMS.Forms;

/// <summary>
/// A widget configuration relation field bound to "inherit from parent": the field takes its value from the
/// nearest ancestor that renders a subject of <paramref name="ContentType"/>. A null <paramref name="Relation"/>
/// means the subject itself; otherwise the targets of the subject's own relation <paramref name="Relation"/>
/// (one hop, e.g. FAQ › Topics). A single-valued field takes the first target, or <paramref name="Item"/> when it
/// is one of them. Stored in the configuration JSON as <c>"{Field}@inherit"</c>.
/// </summary>
public sealed record InheritBinding(string ContentType, string? Relation, Guid? Item = null)
{
    /// <summary>Same source: type (case-insensitive) and relation name (ordinal); the picked item is not compared.</summary>
    public bool Matches(InheritBinding other)
        => other != null
        && string.Equals(ContentType, other.ContentType, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Relation, other.Relation, StringComparison.Ordinal);
}
