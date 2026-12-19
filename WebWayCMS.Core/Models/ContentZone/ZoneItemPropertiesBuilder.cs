using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.ContentZone;

/// <summary>Builds the typed configuration a zone item renders with from its stored JSON, relations and metadata.</summary>
internal sealed class ZoneItemPropertiesBuilder
{
    private readonly IWidgetRegistry _registry;

    public ZoneItemPropertiesBuilder(IWidgetRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    /// <summary>The item's metadata, with a stored List mode downgraded where the widget no longer supports lists.</summary>
    public static WidgetMetadata EffectiveMetadata(ContentZoneItemDTO item, WidgetRegistrationInfo? widget)
    {
        var metadata = WidgetMetadataJson.Parse(item.MetadataJson);

        // A stored List mode only renders as a list while the widget still supports it
        // (the capability is code-owned and can be removed after the item was saved).
        if (metadata.DisplayMode != WidgetDisplayMode.Single && widget?.SupportsList != true)
            metadata.DisplayMode = WidgetDisplayMode.Single;
        return metadata;
    }

    /// <summary>
    /// The configuration a widget is invoked with: its typed config, with the item's metadata attached (so
    /// widget view resolution picks up the display mode) and the item id (so nested zones the widget renders
    /// are owned by it).
    /// </summary>
    public async Task<object> BuildComponentPropertiesAsync(ContentZoneItemDTO item, CancellationToken ct)
        => await BuildComponentPropertiesAsync(item, await _registry.GetByNameAsync(item.ComponentName, ct), ct);

    public async Task<object> BuildComponentPropertiesAsync(ContentZoneItemDTO item, WidgetRegistrationInfo? widget, CancellationToken ct)
    {
        var properties = await DeserializePropertiesToConfigTypeAsync(
            item.ComponentName, widget, item.ComponentPropertiesJson, item.Version.EffectiveRelations(), ct);
        if (properties is WidgetConfiguration widgetConfig)
        {
            widgetConfig.Metadata = EffectiveMetadata(item, widget);
            widgetConfig.ZoneItemNodeId = item.Version.Node.Id;
            widgetConfig.InheritBindings = ContentZoneModel.ReadInheritBindings(widgetConfig.GetType(), item.ComponentPropertiesJson);
        }

        return properties;
    }

    /// <summary>
    /// Deserializes properties JSON into the actual configuration type for the component.
    /// Falls back to a dictionary if the component type is not registered.
    /// </summary>
    private async Task<object> DeserializePropertiesToConfigTypeAsync(
        string componentName, WidgetRegistrationInfo? widget, string json, IEnumerable<ContentRelation> relations, CancellationToken ct)
    {
        object config;
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
        {
            var defaultConfig = await _registry.CreateDefaultConfigurationAsync(componentName, ct);
            if (defaultConfig == null)
                return new { };
            config = defaultConfig;
        }
        else
        {
            try
            {
                var configType = ContentZoneModel.ResolveType(widget?.ConfigurationTypeName);
                if (configType != null)
                {
                    var deserialized = JsonSerializer.Deserialize(json, configType, CmsJson.CaseInsensitive);
                    if (deserialized != null)
                    {
                        config = deserialized;
                        WriteRelationValues(config, relations);
                        return config;
                    }
                }

                var dict = JsonSerializer.Deserialize<Dictionary<string, object>>(json);
                return dict ?? new Dictionary<string, object>();
            }
            catch
            {
                return new { };
            }
        }

        WriteRelationValues(config, relations);
        return config;
    }

    private static void WriteRelationValues(object config, IEnumerable<ContentRelation> relations)
    {
        RelationProperties.Write(
            config,
            relations.Select(r => new RelationValue(r.Name, r.TargetNodeId, r.Ordinal, r.Qualifier)),
            ContentRelationRegistry.ConfigPrefix);
    }
}
