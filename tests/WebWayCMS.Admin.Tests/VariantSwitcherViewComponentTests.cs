using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Admin.Variants;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class VariantSwitcherViewComponentTests
{
    private static IContentVariantAxis Axis(string name, params string[] values)
    {
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns(name);
        axis.Label.Returns(name);
        axis.GetOptions().Returns(values.Select(v => new ContentVariantAxisOption { Value = v, Label = v }).ToList());
        return axis;
    }

    private static IContentVariantAxis SegmentAxis(IContentVariantScope scope)
    {
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns("segment");
        axis.Label.Returns("Segment");
        axis.GetOptions().Returns(_ => scope.Current == ContentVariant.Default
            ? [new ContentVariantAxisOption { Value = "", Label = "Default" }, new ContentVariantAxisOption { Value = "seg", Label = "Segment A" }]
            : []);
        return axis;
    }

    private static HttpContext Attach(
        VariantSwitcherViewComponent component, string path = "/wadmin/pages/edit/1", string query = "")
    {
        var http = new DefaultHttpContext();
        http.Request.Path = path;
        http.Request.QueryString = new QueryString(query);
        var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary());
        var tempData = new TempDataDictionary(http, Substitute.For<ITempDataProvider>());
        var actionContext = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var viewContext = new ViewContext(
            actionContext,
            Substitute.For<IView>(),
            viewData,
            tempData,
            TextWriter.Null,
            new HtmlHelperOptions());
        component.ViewComponentContext = new ViewComponentContext(
            new ViewComponentDescriptor(),
            new Dictionary<string, object?>(),
            HtmlEncoder.Default,
            viewContext,
            TextWriter.Null);
        return http;
    }

    [Test]
    public void Invoke_ModalRequest_ReturnsEmptyContent()
    {
        var component = new VariantSwitcherViewComponent([Axis("culture", "", "fr")], new ContentVariantScope());
        Attach(component, query: "?modal=1");

        Assert.That(component.Invoke(), Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public void Invoke_CultureNeutralScreen_ReturnsEmptyContent()
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.IsCultureNeutral.Returns(true);
        var registry = Substitute.For<IAdminHandlerRegistry>();
        registry.GetHandler("widgets").Returns(handler);
        var component = new VariantSwitcherViewComponent(
            [Axis("culture", "", "fr")], new ContentVariantScope(), registry);
        var http = Attach(component);
        http.Request.RouteValues["contentType"] = "widgets";

        Assert.That(component.Invoke(), Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public void Invoke_CultureAxisOnly_ReturnsEmptyContent()
    {
        var component = new VariantSwitcherViewComponent([Axis("culture", "", "fr")], new ContentVariantScope());
        Attach(component);

        Assert.That(component.Invoke(), Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public void Invoke_OneSegmentDefault_ReturnsEmptyContent()
    {
        var component = new VariantSwitcherViewComponent([Axis("segment", "")], new ContentVariantScope());
        Attach(component);

        Assert.That(component.Invoke(), Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public void Invoke_SelectedNonDefaultSegment_ShowsTheAxisEvenWithOnlyTheDefaultOption()
    {
        var scope = new ContentVariantScope();
        var segment = Axis("segment", "");
        segment.Label.Returns("Segment");
        var component = new VariantSwitcherViewComponent([segment], scope);
        Attach(component, query: "?culture=fr");

        IViewComponentResult result;
        using (scope.Use(new ContentVariant("fr", "seg")))
            result = component.Invoke();

        var model = (VariantSwitcherModel)((ViewViewComponentResult)result).ViewData!.Model!;
        var axis = model.Axes.Single();
        Assert.Multiple(() =>
        {
            Assert.That(axis.Name, Is.EqualTo("segment"));
            Assert.That(axis.Options.Single().IsCurrent, Is.False);
            Assert.That(axis.Options.Single().Url, Is.EqualTo("/wadmin/pages/edit/1"));
        });
    }

    [Test]
    public void Invoke_SelectedVariant_ReadsTheAxisOptionsInTheDefaultVariant()
    {
        var scope = new ContentVariantScope();
        var component = new VariantSwitcherViewComponent([SegmentAxis(scope)], scope);
        Attach(component, query: "?segment=seg");

        IViewComponentResult result;
        using (scope.Use(new ContentVariant("", "seg")))
            result = component.Invoke();

        var model = (VariantSwitcherModel)((ViewViewComponentResult)result).ViewData!.Model!;
        var axis = model.Axes.Single();
        Assert.Multiple(() =>
        {
            Assert.That(axis.Options.Select(o => o.Label), Is.EqualTo(new[] { "Default", "Segment A" }));
            Assert.That(axis.Options.Single(o => o.IsCurrent).Label, Is.EqualTo("Segment A"));
        });
    }

    [Test]
    public void Invoke_ExtraQueryAndPathBase_AreKeptInEachLink()
    {
        var scope = new ContentVariantScope();
        var component = new VariantSwitcherViewComponent([Axis("segment", "", "seg")], scope);
        var http = Attach(component, path: "/wadmin/pages/edit/1", query: "?list=1&culture=fr&segment=seg");
        http.Request.PathBase = "/site";

        IViewComponentResult result;
        using (scope.Use(new ContentVariant("fr", "seg")))
            result = component.Invoke();

        var model = (VariantSwitcherModel)((ViewViewComponentResult)result).ViewData!.Model!;
        var axis = model.Axes.Single();
        Assert.Multiple(() =>
        {
            Assert.That(axis.Options[0].Url, Is.EqualTo("/site/wadmin/pages/edit/1?list=1"));
            Assert.That(axis.Options[1].Url, Is.EqualTo("/site/wadmin/pages/edit/1?list=1&segment=seg"));
            Assert.That(axis.Options[1].IsCurrent, Is.True);
        });
    }

    [Test]
    public void Constructor_NullDependency_Throws()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new VariantSwitcherViewComponent(null!, new ContentVariantScope()), Throws.ArgumentNullException);
            Assert.That(() => new VariantSwitcherViewComponent([], null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Invoke_AnAxisTheVariantDoesNotKnow_StartsOnItsEmptyOption()
    {
        var component = new VariantSwitcherViewComponent([Axis("audience", "", "members")], new ContentVariantScope());
        Attach(component);

        var model = (VariantSwitcherModel)((ViewViewComponentResult)component.Invoke()).ViewData!.Model!;

        Assert.That(model.Axes.Single().Options.Select(o => o.IsCurrent), Is.EqualTo(new[] { true, false }));
    }

    [Test]
    public void Invoke_WithSegmentStates_ReturnsPillsWithEachSegmentsState()
    {
        var scope = new ContentVariantScope();
        var component = new VariantSwitcherViewComponent([SegmentAxis(scope), Axis("other", "", "b")], scope);
        Attach(component);

        var result = (ViewViewComponentResult)component.Invoke(new Dictionary<string, string> { [""] = "Live" });

        var axes = ((VariantSwitcherModel)result.ViewData!.Model!).Axes;
        Assert.Multiple(() =>
        {
            Assert.That(result.ViewName, Is.EqualTo("Pills"));
            Assert.That(axes[0].Options.Select(o => o.State), Is.EqualTo(new[] { "Live", "No version" }));
            Assert.That(axes[1].Options.Select(o => o.State), Is.All.Null, "only the segment axis has states");
        });
    }
}
