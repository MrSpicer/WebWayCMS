using System.Reflection;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Services.WidgetInheritance;

/// <inheritdoc cref="IWidgetInheritOptionsProvider"/>
/// <remarks>
/// An ancestor offers the types of its configuration's relation fields (a page also offers itself,
/// <c>pages</c>). For each offered type, nearest ancestor first, a field whose target is that type gets the
/// subject itself ("FAQ"), and a field whose target is one of that type's own relations gets the hop
/// ("FAQ › FAQ Topic"). Configuration relations (<c>config.*</c>) are not hop sources: a hop reads a content
/// item's own relations. A widget whose subject is found only at runtime, with no configuration relation of
/// that type, offers nothing.
/// </remarks>
public sealed class WidgetInheritOptionsProvider : IWidgetInheritOptionsProvider
{
    /// <summary>The content type key a page subject carries.</summary>
    public const string PageContentType = "pages";

    private readonly IWidgetAncestry _ancestry;
    private readonly IWidgetRegistry _widgets;
    private readonly ContentRelationRegistry _relations;
    private readonly IAdminHandlerRegistry _handlers;
    private readonly IContentRelations _contentRelations;
    private readonly IContentTypeRegistrationService? _names;

    public WidgetInheritOptionsProvider(
        IWidgetAncestry ancestry,
        IWidgetRegistry widgets,
        ContentRelationRegistry relations,
        IAdminHandlerRegistry handlers,
        IContentRelations contentRelations,
        IContentTypeRegistrationService? names = null)
    {
        _contentRelations = contentRelations ?? throw new ArgumentNullException(nameof(contentRelations));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
        _widgets = widgets ?? throw new ArgumentNullException(nameof(widgets));
        _relations = relations ?? throw new ArgumentNullException(nameof(relations));
        _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));
        _names = names;
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>> GetOptionsAsync(
        string componentName, Guid? itemNodeId, Guid? zoneNodeId, CancellationToken ct = default)
    {
        var configType = await WidgetConfigurationJson.ResolveConfigurationTypeAsync(_widgets, componentName, ct);
        if (configType == null || RelationProperties.Describe(configType).Count == 0)
            return Empty();

        var ancestors = await _ancestry.GetAncestorsAsync(itemNodeId, zoneNodeId, ct);
        var options = GetOptions(configType, ancestors);

        // A hop over the parent's configured item lists what it resolves to now, so a single field can pick one.
        var withItems = Empty();
        foreach (var (field, fieldOptions) in options)
        {
            var list = new List<WidgetInheritOption>();
            foreach (var option in fieldOptions)
                list.Add(await WithItemsAsync(option, ancestors, ct));
            withItems[field] = list;
        }
        return withItems;
    }

    private async Task<WidgetInheritOption> WithItemsAsync(
        WidgetInheritOption option, IReadOnlyList<WidgetAncestor> ancestors, CancellationToken ct)
    {
        if (option.Binding.Relation is not { } relation)
            return option;

        // The nearest ancestor offering the type decides, as at render time; its first configured subject of it.
        var subject = ancestors
            .Select(a => a.Subjects.Where(s => s.ContentType != null && WidgetInheritanceResolver.IsSameType(s.ContentType, option.Binding.ContentType)).ToList())
            .FirstOrDefault(s => s.Count > 0)
            ?.First();
        if (subject == null)
            return option;

        var targets = await _contentRelations.GetCurrentDraftTargetsAsync(subject.NodeId, relation, ct);
        if (targets.Count == 0)
            return option;

        var nodes = await _contentRelations.GetNodesAsync(targets, ct);
        return option with
        {
            Items = targets.Where(nodes.ContainsKey).Select(t => new WidgetInheritItem(t, nodes[t].Title)).ToList()
        };
    }

    public IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>> GetOptions(
        Type configurationType, IReadOnlyList<WidgetAncestor> ancestors)
    {
        ArgumentNullException.ThrowIfNull(configurationType);
        ArgumentNullException.ThrowIfNull(ancestors);

        var fields = RelationProperties.Describe(configurationType);
        var options = Empty();
        if (fields.Count == 0 || ancestors.Count == 0)
            return options;

        var names = _names?.GetPublishedByKey() ?? new Dictionary<string, ContentTypeRegistrationDTO>();
        var subjectTypes = ancestors.SelectMany(OfferedTypes).Select(Canonical).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var field in fields)
        {
            var target = field.Attribute.TargetContentType;
            // Rank 0: the parent item itself; 1: a relation with many targets; 2: a single one. The first option is
            // the default for a widget dropped into the parent's zone, so "all related content" comes first.
            var ranked = new List<(int Rank, WidgetInheritOption Option)>();
            foreach (var subjectType in subjectTypes)
            {
                var subjectName = DisplayName(names, subjectType);
                if (WidgetInheritanceResolver.IsSameType(subjectType, target))
                    Add(ranked, 0, new InheritBinding(subjectType, null), subjectName);

                foreach (var declaration in _relations.Get(subjectType))
                {
                    if (declaration.Name.StartsWith(RelationProperties.ConfigPrefix, StringComparison.Ordinal)
                        || !WidgetInheritanceResolver.IsSameType(declaration.Attribute.TargetContentType, target))
                        continue;
                    Add(ranked, declaration.Property.IsMany ? 1 : 2,
                        new InheritBinding(subjectType, declaration.Name), $"{subjectName} › {FieldLabel(declaration)}");
                }
            }

            if (ranked.Count > 0)
                options[field.Name] = ranked.OrderBy(r => r.Rank).Select(r => r.Option).ToList();
        }

        return options;
    }

    private static Dictionary<string, IReadOnlyList<WidgetInheritOption>> Empty()
        => new(StringComparer.OrdinalIgnoreCase);

    private static void Add(List<(int Rank, WidgetInheritOption Option)> list, int rank, InheritBinding binding, string label)
    {
        if (!list.Any(o => o.Option.Binding.Matches(binding)))
            list.Add((rank, new WidgetInheritOption(binding, label)));
    }

    /// <summary>The subject types an ancestor renders: its configuration's relation targets, and a page itself.</summary>
    private static IEnumerable<string> OfferedTypes(WidgetAncestor ancestor)
    {
        IEnumerable<string> configured = ancestor.ConfigurationType == null
            ? []
            : RelationProperties.Describe(ancestor.ConfigurationType).Select(r => r.Attribute.TargetContentType);
        return ancestor.Kind == WidgetContextFrameKind.Page ? configured.Prepend(PageContentType) : configured;
    }

    /// <summary>The registered key for a declared target (a singular resolves to its plural handler key).</summary>
    private string Canonical(string type)
        => (_handlers.GetHandler(type) ?? _handlers.GetHandler(type + "s"))?.ContentType ?? type;

    private string DisplayName(IReadOnlyDictionary<string, ContentTypeRegistrationDTO> names, string type)
        => names.DisplayNameOr(type, _handlers.GetHandler(type)?.DisplayName ?? type);

    private static string FieldLabel(ContentRelationDeclaration declaration)
        => declaration.Property.Property.GetCustomAttribute<FormPropertyAttribute>()?.Label is { Length: > 0 } label
            ? label
            : FormPropertyBuilder.InsertSpaces(declaration.Name);
}
