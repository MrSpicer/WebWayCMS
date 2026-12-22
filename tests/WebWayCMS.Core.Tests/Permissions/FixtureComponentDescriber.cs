using WebWayCMS.Data.Models;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>Describes <see cref="FixtureComponentForm"/>s of <c>contentzoneitems</c>; every widget's settings are <see cref="SettingsType"/>.</summary>
public sealed class FixtureComponentDescriber : IContentComponentDescriber
{
    public string ContentType { get; init; } = "contentzoneitems";

    public PermissionTargetKind Kind => PermissionTargetKind.Widget;

    /// <summary>The stored component of each node.</summary>
    public Dictionary<Guid, string> Keys { get; } = [];

    public Type? SettingsType { get; set; } = typeof(FixtureWidgetSettings);

    public Task<string?> CurrentKeyAsync(Guid nodeId, CancellationToken ct = default)
        => Task.FromResult(Keys.TryGetValue(nodeId, out var key) ? key : null);

    public Task<ContentComponent?> DescribeAsync(object rowOrForm, CancellationToken ct = default)
        => Task.FromResult(rowOrForm is FixtureComponentForm form ? new ContentComponent(form.Key, form.Settings) : null);

    public bool TrySetSettings(object form, string settingsJson)
    {
        if (form is not FixtureComponentForm component)
            return false;
        component.Settings = settingsJson;
        return true;
    }

    public Task<Type?> SettingsTypeAsync(string componentKey, CancellationToken ct = default) => Task.FromResult(SettingsType);
}
