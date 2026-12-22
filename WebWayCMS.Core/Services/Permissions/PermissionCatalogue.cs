using System.Reflection;
using System.Text.Json;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Forms;
using WebWayCMS.Pages;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Services.Permissions;

/// <inheritdoc cref="IPermissionCatalogue"/>
public sealed class PermissionCatalogue : IPermissionCatalogue
{
    private readonly IContentTypeRegistry _contentTypes;
    private readonly IContentWriteHandlerRegistry _writeHandlers;
    private readonly IWidgetRegistry _widgets;
    private readonly IPageControllerRegistry _pageTypes;
    private readonly Dictionary<string, PermissionDefinition> _byKey;

    public PermissionCatalogue(
        IEnumerable<PermissionDefinition> declared,
        IEnumerable<PermissionDefaultRule> defaultRules,
        IContentTypeRegistry contentTypes,
        IContentWriteHandlerRegistry writeHandlers,
        IWidgetRegistry widgets,
        IPageControllerRegistry pageTypes)
    {
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(defaultRules);
        _contentTypes = contentTypes ?? throw new ArgumentNullException(nameof(contentTypes));
        _writeHandlers = writeHandlers ?? throw new ArgumentNullException(nameof(writeHandlers));
        _widgets = widgets ?? throw new ArgumentNullException(nameof(widgets));
        _pageTypes = pageTypes ?? throw new ArgumentNullException(nameof(pageTypes));

        var named = declared.ToList();
        if (named.FirstOrDefault(p => p.Kind != PermissionKind.Named) is { } action)
            throw new InvalidOperationException($"Permission '{action.Key}' is declared as a content action; only the kernel declares those.");
        Permissions = [.. ContentPermissions.Definitions, .. named];
        _byKey = new Dictionary<string, PermissionDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var permission in Permissions)
            if (!_byKey.TryAdd(permission.Key, permission))
                throw new InvalidOperationException(
                    $"Permission '{permission.Key}' is declared twice ({_byKey[permission.Key].Module} and {permission.Module}).");

        DefaultRules = defaultRules.ToList();
        foreach (var rule in DefaultRules)
        {
            if (rule.Permission != ContentPermissions.All && Find(rule.Permission) == null)
                throw new InvalidOperationException($"A default rule for '{rule.RoleName}' names permission '{rule.Permission}', which nothing declares.");
            if (rule.TargetKind == PermissionTargetKind.Item)
                throw new InvalidOperationException($"A default rule for '{rule.RoleName}' names an item; default rules are role rules.");
            var asRule = new PermissionRuleDTO
            {
                RoleName = rule.RoleName, Permission = rule.Permission, Effect = rule.Effect,
                TargetKind = rule.TargetKind, TargetKey = rule.TargetKey,
            };
            if (PermissionRuleService.Validate(asRule) is { } error)
                throw new InvalidOperationException($"A default rule for '{rule.RoleName}' on '{rule.Permission}' is not valid: {error}");
        }
    }

    public IReadOnlyList<PermissionDefinition> Permissions { get; }

    public IReadOnlyList<PermissionDefaultRule> DefaultRules { get; }

    public PermissionDefinition? Find(string? key)
        => key != null && _byKey.TryGetValue(key, out var permission) ? permission : null;

    public async Task<IReadOnlyList<PermissionTarget>> GetTargetsAsync(CancellationToken ct = default)
    {
        var targets = new List<PermissionTarget> { new(PermissionTargetKind.Everything, null, "Everything") };
        foreach (var type in _contentTypes.All)
        {
            var handler = _writeHandlers.GetHandler(type.Key);
            targets.Add(new PermissionTarget(PermissionTargetKind.ContentType, type.Key,
                handler?.DisplayName ?? type.DisplayName ?? ContentTypeDescriptor.DeriveDisplayName(type.ClrType)));
            if (handler != null)
                targets.AddRange(Fields(type.Key, handler.CreateEmptyUpsertViewModel().GetType()));
        }
        foreach (var widget in (await _widgets.GetAllComponentsAsync(ct)).OrderBy(w => w.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            targets.Add(new PermissionTarget(PermissionTargetKind.Widget, widget.Name, widget.DisplayName));
            if (ClrTypeResolver.Resolve(widget.ConfigurationTypeName) is { } settings)
                targets.AddRange(Fields(widget.Name, settings));
        }
        foreach (var page in (await _pageTypes.GetAllControllersAsync(ct)).OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            targets.Add(new PermissionTarget(PermissionTargetKind.PageType, page.Name, page.DisplayName));
            if (page.ConfigurationType is { } settings)
                targets.AddRange(Fields(page.Name, settings));
        }
        return targets;
    }

    /// <summary>
    /// The fields of a form: every visible <see cref="FormPropertyAttribute"/> property and every
    /// <c>[ContentRelation]</c> one, named as the API names them (camelCase).
    /// </summary>
    public static IEnumerable<PermissionTarget> Fields(string contentType, Type viewModelType)
    {
        var relations = RelationProperties.Describe(viewModelType);
        foreach (var property in viewModelType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var form = property.GetCustomAttribute<FormPropertyAttribute>();
            var isRelation = relations.Any(r => r.Property.Name == property.Name);
            if ((form == null && !isRelation) || form?.EditorType == EditorType.Hidden)
                continue;
            var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            yield return new PermissionTarget(PermissionTargetKind.Field, $"{contentType}/{name}",
                string.IsNullOrEmpty(form?.Label) ? property.Name : form.Label, contentType);
        }
    }
}
