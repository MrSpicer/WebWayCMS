using NUnit.Framework;

using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>A component's settings: the ones the rules name, which a write changes, kept and left-out ones.</summary>
[TestFixture]
public class ComponentSettingsTests
{
    private static readonly Type Settings = typeof(FixtureWidgetSettings);

    [Test]
    public void Of_ListsTheFormSettings_WithTheirRuleFieldAndLabel()
    {
        var settings = ComponentSettings.Of("Hero", Settings);

        Assert.That(settings, Is.EqualTo(new[]
        {
            new ComponentSettings.Setting("Heading", "heading", "Heading"),
            new ComponentSettings.Setting("Secret", "secret", "Secret"),
            new ComponentSettings.Setting("Count", "count", "Count"),
        }));
    }

    [Test]
    public void Of_RequiresAKeyAndAType()
    {
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => ComponentSettings.Of(" ", Settings));
            Assert.Throws<ArgumentNullException>(() => ComponentSettings.Of("Hero", null!));
        });
    }

    [Test]
    public void Changed_ComparesAsTheTypeReadsThem_WhateverTheCase()
    {
        var changed = ComponentSettings.Changed("Hero", Settings, "{\"heading\":\"a\",\"count\":1}", "{\"Heading\":\"b\",\"COUNT\":1}");

        Assert.That(changed.Select(s => s.Field), Is.EqualTo(new[] { "heading" }));
    }

    [Test]
    public void Changed_AMissingValueIsTheDefault()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ComponentSettings.Changed("Hero", Settings, null, "{\"count\":0,\"plain\":\"x\"}"), Is.Empty);
            Assert.That(ComponentSettings.Changed("Hero", Settings, null, "{\"secret\":\"x\"}").Select(s => s.Field),
                Is.EqualTo(new[] { "secret" }));
        });
    }

    [Test]
    public void Keep_TakesTheNamedSettingsFromTheStoredPayload()
    {
        var kept = ComponentSettings.Keep("{\"Secret\":\"s\",\"heading\":\"old\"}", "{\"heading\":\"new\",\"SECRET\":\"posted\"}", ["Secret"]);

        Assert.That(kept, Is.EqualTo("{\"heading\":\"new\",\"Secret\":\"s\"}"));
    }

    [Test]
    public void Keep_LeavesOutWhatTheStoredPayloadDoesNotHave()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ComponentSettings.Keep("{}", "{\"secret\":\"posted\",\"heading\":\"h\"}", ["Secret"]), Is.EqualTo("{\"heading\":\"h\"}"));
            Assert.That(ComponentSettings.Keep("{\"secret\":null}", "{}", ["Secret"]), Is.EqualTo("{\"Secret\":null}"));
            Assert.Throws<ArgumentNullException>(() => ComponentSettings.Keep("{}", "{}", null!));
        });
    }

    [Test]
    public void Without_RemovesTheNamedSettings_AndReadsABadPayloadAsEmpty()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ComponentSettings.Without("{\"heading\":\"h\",\"secret\":\"s\"}", ["Secret"]), Is.EqualTo("{\"heading\":\"h\"}"));
            Assert.That(ComponentSettings.Without(null, ["Secret"]), Is.EqualTo("{}"));
            Assert.That(ComponentSettings.Without(" ", ["Secret"]), Is.EqualTo("{}"));
            Assert.That(ComponentSettings.Without("not json", ["Secret"]), Is.EqualTo("{}"));
            Assert.That(ComponentSettings.Without("[1]", ["Secret"]), Is.EqualTo("{}"));
            Assert.Throws<ArgumentNullException>(() => ComponentSettings.Without("{}", null!));
        });
    }
}
