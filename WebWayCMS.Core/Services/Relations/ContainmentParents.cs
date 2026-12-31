using WebWayCMS.Attributes;
using WebWayCMS.Forms;

namespace WebWayCMS.Services.Relations;

/// <summary>The parents a content form puts its item in.</summary>
internal static class ContainmentParents
{
    /// <summary>The values of <paramref name="form"/>'s containment relations; none for a form without any, or with none chosen.</summary>
    public static IReadOnlyList<RelationValue> Of(object form)
    {
        ArgumentNullException.ThrowIfNull(form);
        var containments = RelationProperties.Describe(form.GetType())
            .Where(r => r.Attribute.Kind == ContentRelationKind.Containment)
            .Select(r => r.Name)
            .ToHashSet(StringComparer.Ordinal);
        return containments.Count == 0 ? [] : RelationProperties.Read(form).Where(v => containments.Contains(v.Name)).ToList();
    }
}
