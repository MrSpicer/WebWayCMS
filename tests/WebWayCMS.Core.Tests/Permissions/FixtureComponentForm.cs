namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>A row or form of an item with a component, as <see cref="FixtureComponentDescriber"/> reads it.</summary>
public sealed class FixtureComponentForm
{
    public string Key { get; set; } = string.Empty;

    public string Settings { get; set; } = "{}";
}
