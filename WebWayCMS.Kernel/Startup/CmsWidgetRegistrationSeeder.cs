using System.Diagnostics.CodeAnalysis;
using System.Reflection;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Attributes;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Registrations;
using WebWayCMS.Forms;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsWidgetRegistrationSeeder
{
    /// <summary>
    /// One registration per <c>[ContentZoneComponent]</c> view component. <see cref="WidgetRegistrationDTO.SupportsList"/>
    /// and the configuration type (<see cref="WidgetRegistrationDTO.ConfigurationTypeName"/> with its property
    /// definitions) come from code, so they are the code-owned columns kept in line on every boot (<see cref="Sync"/>).
    /// </summary>
    internal static WebApplication EnsureWidgetRegistrationsSeeded(this WebApplication app, bool throwOnError = false)
        => app.EnsureRegistrationsSynced(
            "widget",
            "WEBWAYCMS_SKIP_DEFAULTWIDGETS",
            throwOnError,
            services => new VersionedRegistrationSyncTarget<WidgetRegistrationDTO>(
                services.GetRequiredService<CmsDbContext>(),
                services.GetRequiredService<IContentStore<WidgetRegistrationDTO>>(),
                w => w.ComponentName,
                services.GetService<IContentLifecycle>(),
                "widgets"),
            (services, logger) => Declared(
                CmsStartupHelpers.SeedAssemblies(services, typeof(ContentZoneViewComponent).Assembly), logger));

    private static IEnumerable<RegistrationSyncItem<WidgetRegistrationDTO>> Declared(IEnumerable<Assembly> assemblies, ILogger logger)
    {
        foreach (var (type, attribute) in CmsRegistrationSync.TypesWith<ContentZoneComponentAttribute>(
                     assemblies, t => typeof(ViewComponent).IsAssignableFrom(t), logger))
        {
            var componentName = GetWidgetComponentName(type);
            yield return new RegistrationSyncItem<WidgetRegistrationDTO>(
                componentName,
                () => Create(componentName, attribute, logger),
                row => Sync(row, componentName, attribute, logger));
        }
    }

    /// <summary>
    /// Brings a row's code-owned columns in line with the widget's code: <c>SupportsList</c>, and the
    /// configuration type (its name and the property definitions built from it), so a configuration class that
    /// moved assembly or namespace is picked up at the next boot. True when anything changed.
    /// </summary>
    internal static bool Sync(WidgetRegistrationDTO row, string componentName, ContentZoneComponentAttribute attribute, ILogger logger)
    {
        var changed = false;
        if (row.SupportsList != attribute.SupportsList)
        {
            row.SupportsList = attribute.SupportsList;
            changed = true;
        }

        var configurationTypeName = attribute.ConfigurationType?.FullName;
        if (!string.Equals(row.ConfigurationTypeName, configurationTypeName, StringComparison.Ordinal))
        {
            row.ConfigurationTypeName = configurationTypeName;
            row.PropertyDefinitionsJson = BuildPropertyDefinitions(componentName, attribute, logger);
            changed = true;
        }

        return changed;
    }

    private static string BuildPropertyDefinitions(string componentName, ContentZoneComponentAttribute attribute, ILogger logger)
    {
        if (attribute.ConfigurationType == null)
            return PropertyDefinitionsJson.Empty;

        try
        {
            return PropertyDefinitionsJson.Build(attribute.ConfigurationType);
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "Failed to build property definitions for widget '{ComponentName}'", componentName);
            return PropertyDefinitionsJson.Empty;
        }
    }

    private static WidgetRegistrationDTO Create(string componentName, ContentZoneComponentAttribute attribute, ILogger logger)
    {
        var propertyDefinitionsJson = BuildPropertyDefinitions(componentName, attribute, logger);

        var displayName = string.IsNullOrEmpty(attribute.DisplayName)
            ? FormPropertyBuilder.InsertSpaces(componentName)
            : attribute.DisplayName;

        return new WidgetRegistrationDTO
        {
            Version = new ContentVersion
            {
                Title = displayName,
                Slug = componentName.ToLowerInvariant(),
            },
            ComponentName = componentName,
            DisplayName = displayName,
            Description = attribute.Description ?? string.Empty,
            Category = attribute.Category ?? "General",
            IconClass = attribute.IconClass ?? string.Empty,
            Order = attribute.Order,
            ConfigurationTypeName = attribute.ConfigurationType?.FullName,
            PropertyDefinitionsJson = propertyDefinitionsJson,
            SupportsList = attribute.SupportsList,
            IsActive = true,
        };
    }

    /// <summary>
    /// The name MVC invokes the component by (and searches its views under):
    /// <c>[ViewComponent(Name = ...)]</c> when present, else the type name minus "ViewComponent".
    /// </summary>
    internal static string GetWidgetComponentName(Type type)
        => ViewComponentConventions.GetComponentName(type.GetTypeInfo());
}
