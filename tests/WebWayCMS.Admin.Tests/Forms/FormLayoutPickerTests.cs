using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Forms;
using WebWayCMS.Services;
using WebWayCMS.Services.Themes;
using WebWayCMS.ViewComponents.Forms;

namespace WebWayCMS.Presentation.Tests;

[TestFixture]
public class FormLayoutPickerTests
{
    private IViewDiscoveryService _viewDiscovery = null!;
    private FormLayoutPicker _component = null!;

    [SetUp]
    public void SetUp()
    {
        _viewDiscovery = Substitute.For<IViewDiscoveryService>();
        _viewDiscovery.GetLayouts().Returns(new List<string> { "_Layout", "_LayoutAdmin" });
        _component = new FormLayoutPicker(_viewDiscovery);
        FormComponentHarness.Attach(_component);
    }

    private static FormFieldContext Field(object? value = null, FormFieldMode mode = FormFieldMode.Write) => new()
    {
        Property = new FormPropertyInfo { Name = "ViewName", Label = "Layout File" },
        Value = value,
        Mode = mode,
        InputName = "ViewName",
        ElementId = "ViewName",
        JsonBound = false
    };

    [Test]
    public void Constructor_NullViewDiscovery_Throws()
    {
        Assert.That(() => new FormLayoutPicker(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void Invoke_ReadMode_RendersTheFieldOnly()
    {
        var result = _component.Invoke(Field("_Layout", FormFieldMode.Read));

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("adminread.default"));
            Assert.That(ViewComponentHarness.Model(result), Is.InstanceOf<FormFieldContext>());
        });
        _viewDiscovery.DidNotReceive().GetLayouts();
    }

    [Test]
    public void Invoke_WriteMode_ListsTheDiscoveredLayouts()
    {
        var result = _component.Invoke(Field("_LayoutAdmin"));

        var model = (DropdownViewModel)ViewComponentHarness.Model(result)!;
        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("adminwrite.default"));
            Assert.That(model.Options.Keys, Is.EqualTo(new[] { "_Layout", "_LayoutAdmin" }));
            Assert.That(model.Options["_Layout"], Is.EqualTo("_Layout"));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public void Invoke_WriteMode_NoStoredValue_AddsNothing(string? value)
    {
        var model = (DropdownViewModel)ViewComponentHarness.Model(_component.Invoke(Field(value)))!;

        Assert.That(model.Options, Has.Count.EqualTo(2));
    }

    [Test]
    public void Invoke_WriteMode_StoredValueNoLongerDiscovered_StaysSelectable()
    {
        var model = (DropdownViewModel)ViewComponentHarness.Model(_component.Invoke(Field("_LayoutRetired")))!;

        Assert.That(model.Options.Keys, Does.Contain("_LayoutRetired"));
    }

    [Test]
    public void Invoke_WriteMode_UsesThemeLabelledOptionsWhenAvailable()
    {
        var themeViews = Substitute.For<IThemeViewDiscovery>();
        themeViews.GetLayouts().Returns(new[] { new ThemeViewOption("_Layout", "_Layout (Acme)") });
        var picker = new FormLayoutPicker(_viewDiscovery, themeViews);
        FormComponentHarness.Attach(picker);

        var model = (DropdownViewModel)ViewComponentHarness.Model(picker.Invoke(Field("_Layout")))!;

        Assert.That(model.Options["_Layout"], Is.EqualTo("_Layout (Acme)"));
    }

}
