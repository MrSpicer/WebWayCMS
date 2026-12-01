using WebWayCMS.ContentZones;
using WebWayCMS.Data.Services;
using WebWayCMS.Forms;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Services.WidgetInheritance;

/// <inheritdoc cref="IWidgetInheritanceResolver"/>
/// <remarks>
/// For each binding it walks the item and page frames, nearest first (zone frames hold no subjects), and stops
/// at the first frame with a subject of the bound type: that frame's runtime subject if it has one, else its
/// first configured one. A runtime subject inferred from a widget's model carries no type; its node's type is
/// looked up once per request. The target is the subject itself (no relation) or the subject's relation targets
/// at the read context (one hop). A many field takes every target; a single field the binding's picked item when
/// it is one of them, else the first. A matching frame whose relation is empty resolves the field empty; the walk
/// does not continue outward.
/// </remarks>
public sealed class WidgetInheritanceResolver : IWidgetInheritanceResolver
{
    private readonly IContentRelations _relations;
    private readonly Dictionary<Guid, string?> _nodeTypes = [];

    public WidgetInheritanceResolver(IContentRelations relations)
    {
        _relations = relations ?? throw new ArgumentNullException(nameof(relations));
    }

    public async Task ResolveAsync(WidgetContext context, WidgetConfiguration configuration, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.InheritBindings.Count == 0)
            return;

        var relations = RelationProperties.Describe(configuration.GetType());
        foreach (var (propertyName, binding) in configuration.InheritBindings)
        {
            var relation = relations.FirstOrDefault(r => string.Equals(r.Name, propertyName, StringComparison.OrdinalIgnoreCase));
            if (relation == null)
                continue;

            var targets = await ResolveTargetsAsync(context, binding, ct);
            if (!relation.IsMany && binding.Item is { } item && targets.Contains(item))
                targets = [item];
            RelationProperties.SetTargets(configuration, relation, targets);
        }
    }

    private async Task<IReadOnlyList<Guid>> ResolveTargetsAsync(WidgetContext context, InheritBinding binding, CancellationToken ct)
    {
        var subject = await FindSubjectAsync(context, binding.ContentType, ct);
        if (subject == null)
            return [];

        return binding.Relation == null
            ? [subject.NodeId]
            : await _relations.GetTargetsAtReadContextAsync(subject.NodeId, binding.Relation, ct);
    }

    /// <summary>The nearest item or page frame's subject of <paramref name="contentType"/>: runtime first, then configured.</summary>
    internal async Task<WidgetContextSubject?> FindSubjectAsync(WidgetContext context, string contentType, CancellationToken ct)
    {
        foreach (var frame in context.Frames.Reverse())
        {
            if (frame.Kind == WidgetContextFrameKind.Zone)
                continue;

            var matching = new List<WidgetContextSubject>();
            foreach (var subject in frame.Subjects)
            {
                var type = subject.ContentType ?? await NodeTypeAsync(subject.NodeId, ct);
                if (type != null && IsSameType(type, contentType))
                    matching.Add(subject);
            }

            if (matching.Count > 0)
                return matching.FirstOrDefault(s => s.SourceField == null) ?? matching[0];
        }
        return null;
    }

    /// <summary>The content type of an untyped (inferred) subject, looked up once per node per request.</summary>
    private async Task<string?> NodeTypeAsync(Guid nodeId, CancellationToken ct)
    {
        if (!_nodeTypes.TryGetValue(nodeId, out var type))
        {
            var nodes = await _relations.GetNodesAsync([nodeId], ct);
            type = nodes.TryGetValue(nodeId, out var node) ? node.ContentTypeKey : null;
            _nodeTypes[nodeId] = type;
        }
        return type;
    }

    /// <summary>Two type names for one content type: equal, or one the other's plural (as relations declare targets).</summary>
    internal static bool IsSameType(string a, string b)
        => RelationBinder.IsTargetType(a, b) || RelationBinder.IsTargetType(b, a);
}
