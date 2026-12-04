using Microsoft.AspNetCore.Mvc.ViewComponents;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ViewComponents;
using WebWayCMS.Widgets.Configuration;
using WebWayCMS.Widgets.ViewComponents;

namespace WebWayCMS.Widgets.Tests;

[TestFixture]
public class RichTextViewComponentTests
{
    private RichTextViewComponent _component = null!;
    private WidgetComponentHarness.Context _widget = null!;

    [SetUp]
    public void SetUp()
    {
        _component = new RichTextViewComponent();
        _widget = WidgetComponentHarness.Attach(_component);
        _widget.Hit("RichText", WidgetRenderMode.View, "default", "view.Default");
        _widget.Hit("RichText", WidgetRenderMode.View, "Lead", "view.Lead");
        _widget.Hit("RichText", WidgetRenderMode.Edit, "default", "edit.Default");
    }

    private void UseEditMode()
        => _component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.Edit;

    [Test]
    public void Invoke_NullConfig_RendersNothing()
        => Assert.That(_component.Invoke(null), Is.InstanceOf<ContentViewComponentResult>());

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Invoke_BlankContent_RendersNothing(string? content)
        => Assert.That(_component.Invoke(new RichTextContentZoneConfiguration { Content = content }),
            Is.InstanceOf<ContentViewComponentResult>());

    [Test]
    public void Invoke_NullConfigInEditMode_RendersEditPlaceholderWithEmptyModel()
    {
        UseEditMode();

        var result = _component.Invoke(null);

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("edit.Default"));
            Assert.That(ViewComponentHarness.Model(result), Is.InstanceOf<RichTextContentZoneConfiguration>());
        });
    }

    [Test]
    public void Invoke_BlankContentInEditMode_RendersEditViewWithConfig()
    {
        UseEditMode();
        var config = new RichTextContentZoneConfiguration { Content = " " };

        var result = _component.Invoke(config);

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("edit.Default"));
            Assert.That(ViewComponentHarness.Model(result), Is.SameAs(config));
        });
    }

    [Test]
    public void Invoke_Content_RendersDefaultViewWithConfig()
    {
        var config = new RichTextContentZoneConfiguration { Content = "<p>Hello</p>" };

        var result = _component.Invoke(config);

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("view.Default"));
            Assert.That(ViewComponentHarness.Model(result), Is.SameAs(config));
        });
    }

    [Test]
    public void Invoke_NamedView_IsHonoured()
    {
        var result = _component.Invoke(new RichTextContentZoneConfiguration { Content = "<p>Hi</p>", ViewName = "Lead" });

        Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("view.Lead"));
    }
}
