using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

using NSubstitute;
using NUnit.Framework;

using WebWayCMS.Forms;
using WebWayCMS.TagHelpers;
using WebWayCMS.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace WebWayCMS.Forms.Tests;

[TestFixture]
public class FormFieldsTagHelperTests
{
    private ViewContext _viewContext = null!;
    private IFormComponentResolver _resolver = null!;
    private IViewComponentHelper _vch = null!;

    [SetUp]
    public void SetUp()
    {
        _resolver = Substitute.For<IFormComponentResolver>();
        _vch = Substitute.For<IViewComponentHelper, IViewContextAware>();
        var services = new ServiceCollection();
        services.AddSingleton(_vch);
        var sp = services.BuildServiceProvider();

        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        httpContext.RequestServices = sp;

        _viewContext = new ViewContext(
            new Microsoft.AspNetCore.Mvc.ActionContext(
                httpContext,
                new Microsoft.AspNetCore.Routing.RouteData(),
                new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()),
            Substitute.For<Microsoft.AspNetCore.Mvc.ViewEngines.IView>(),
            new ViewDataDictionary(
                new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(),
                new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary()),
            new TempDataDictionary(
                new Microsoft.AspNetCore.Http.DefaultHttpContext(),
                Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>()),
            TextWriter.Null,
            new HtmlHelperOptions());
    }

    private async Task<string> RenderAsync(object? model, FormFieldMode mode = FormFieldMode.Write, FormFieldBinding binding = FormFieldBinding.Model,
        WidgetDisplayMode? displayMode = null)
    {
        var helper = new FormFieldsTagHelper(_resolver)
        {
            For = model,
            Mode = mode,
            Binding = binding,
            DisplayMode = displayMode,
            ViewContext = _viewContext
        };

        var context = new TagHelperContext(
            new TagHelperAttributeList(),
            new Dictionary<object, object>(),
            Guid.NewGuid().ToString());
        var output = new TagHelperOutput(
            "form-fields",
            new TagHelperAttributeList(),
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

        await helper.ProcessAsync(context, output);

        Assert.That(output.TagName, Is.Null, "wrapping element should be suppressed");
        return output.Content.GetContent();
    }

    [Test]
    public async Task Process_NullModel_RendersNothing()
    {
        Assert.That(await RenderAsync(null), Is.Empty);
    }

    [Test]
    public async Task Process_ModelWithoutProperties_RendersNothing()
    {
        Assert.That(await RenderAsync(new EmptyModel()), Is.Empty);
    }

    [Test]
    public async Task Process_GroupedModel_RendersSectionHeadings()
    {
        var html = await RenderAsync(new GroupedModel());

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("form-group-section"));
            Assert.That(html, Does.Contain(">First<"));
            Assert.That(html, Does.Contain(">Second<"));
        });
    }

    [Test]
    public async Task Process_HorizontalGroup_RendersFieldBody()
    {
        var componentInfo = new FormComponentInfo
        {
            Name = "Text",
            ViewComponentName = "Text"
        };
        _resolver.ResolveAsync(Arg.Any<FormPropertyInfo>(), Arg.Any<CancellationToken>()).Returns(componentInfo);
        _vch.InvokeAsync(componentInfo.ViewComponentName, Arg.Any<object>()).Returns(Task.FromResult<IHtmlContent>(new HtmlString("<mock/>")));

        var html = await RenderAsync(new HorizontalGroupModel());

        Assert.That(html, Does.Contain("field is-horizontal"));
        Assert.That(html, Does.Contain("field-body"));
    }

    [Test]
    public async Task Process_HorizontalGroupBreak_RendersTrailingUngroupedInBody()
    {
        var componentInfo = new FormComponentInfo
        {
            Name = "Text",
            ViewComponentName = "Text"
        };
        _resolver.ResolveAsync(Arg.Any<FormPropertyInfo>(), Arg.Any<CancellationToken>()).Returns(componentInfo);
        _vch.InvokeAsync(componentInfo.ViewComponentName, Arg.Any<object>()).Returns(Task.FromResult<IHtmlContent>(new HtmlString("<mock/>")));

        var html = await RenderAsync(new HorizontalGroupBreakModel());

        Assert.That(html, Does.Contain("field is-horizontal"));
    }

    [Test]
    public async Task Process_EndsInGroup_ClosesTrailingSection()
    {
        var html = await RenderAsync(new EndsInGroupModel());

        Assert.That(html, Does.Contain("form-group-section"));
        Assert.That(html, Does.Contain(">Only<"));
    }

    // Renders DisplayModeModel and returns the names of the fields that were rendered.
    private async Task<List<string>> RenderedDisplayModeFieldsAsync(WidgetDisplayMode? displayMode = null)
    {
        var componentInfo = new FormComponentInfo { Name = "Text", ViewComponentName = "Text" };
        var rendered = new List<string>();
        _resolver.ResolveAsync(Arg.Any<FormPropertyInfo>(), Arg.Any<CancellationToken>()).Returns(x =>
        {
            rendered.Add(x.Arg<FormPropertyInfo>().Name);
            return componentInfo;
        });
        _vch.InvokeAsync(componentInfo.ViewComponentName, Arg.Any<object>()).Returns(Task.FromResult<IHtmlContent>(new HtmlString("<mock/>")));

        await RenderAsync(new DisplayModeModel(), displayMode: displayMode);
        return rendered;
    }

    [Test]
    public async Task Process_NoDisplayMode_RendersEveryField()
    {
        Assert.That(await RenderedDisplayModeFieldsAsync(), Is.EqualTo(new[] { "SingleOnly", "ListOnly", "Shared" }));
    }

    [Test]
    public async Task Process_DisplayModeAttribute_RendersOnlyMatchingFields()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await RenderedDisplayModeFieldsAsync(WidgetDisplayMode.Single), Is.EqualTo(new[] { "SingleOnly", "Shared" }));
            Assert.That(await RenderedDisplayModeFieldsAsync(WidgetDisplayMode.List), Is.EqualTo(new[] { "ListOnly", "Shared" }));
        });
    }

    [Test]
    public async Task Process_DisplayModeAndExclusionsFromViewData_FilterFields()
    {
        _viewContext.ViewData["DynamicForm:DisplayMode"] = WidgetDisplayMode.List;
        _viewContext.ViewData["DynamicForm:ExcludedProperties"] = new[] { "shared" };

        Assert.That(await RenderedDisplayModeFieldsAsync(), Is.EqualTo(new[] { "ListOnly" }));
    }

    [Test]
    public void Constructor_NullResolver_ThrowsArgumentNullException()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => new FormFieldsTagHelper(null!));
        Assert.That(ex!.ParamName, Is.EqualTo("resolver"));
    }

    [Test]
    public async Task Process_ReadMode_RendersField()
    {
        var componentInfo = new FormComponentInfo
        {
            Name = "Text",
            ViewComponentName = "Text"
        };
        _resolver.ResolveAsync(Arg.Any<FormPropertyInfo>(), Arg.Any<CancellationToken>()).Returns(componentInfo);
        _vch.InvokeAsync(componentInfo.ViewComponentName, Arg.Any<object>()).Returns(Task.FromResult<IHtmlContent>(new HtmlString("<mock/>")));

        var html = await RenderAsync(new StyledFieldsModel(), mode: FormFieldMode.Read);

        Assert.That(html, Does.Contain("<mock/>"));
    }

    [Test]
    public async Task Process_PassesOnlyTheFieldContext_CarryingTheMode()
    {
        // The view (and its render mode) is resolved by the component itself, so the tag helper
        // passes just the field: no view name.
        var componentInfo = new FormComponentInfo { Name = "Text", ViewComponentName = "Text" };
        var args = new List<object>();
        _resolver.ResolveAsync(Arg.Any<FormPropertyInfo>(), Arg.Any<CancellationToken>()).Returns(componentInfo);
        _vch.InvokeAsync(componentInfo.ViewComponentName, Arg.Do<object>(args.Add))
            .Returns(Task.FromResult<IHtmlContent>(new HtmlString("<mock/>")));

        await RenderAsync(new StyledFieldsModel(), mode: FormFieldMode.Read);

        Assert.That(args, Is.Not.Empty);
        foreach (var arg in args)
        {
            var props = arg.GetType().GetProperties();
            Assert.Multiple(() =>
            {
                Assert.That(props.Select(pi => pi.Name), Is.EqualTo(new[] { "field" }));
                Assert.That(((FormFieldContext)props[0].GetValue(arg)!).Mode, Is.EqualTo(FormFieldMode.Read));
            });
        }
    }

    [Test]
    public async Task Process_JsonBinding_RendersField()
    {
        var componentInfo = new FormComponentInfo
        {
            Name = "Text",
            ViewComponentName = "Text"
        };
        _resolver.ResolveAsync(Arg.Any<FormPropertyInfo>(), Arg.Any<CancellationToken>()).Returns(componentInfo);
        _vch.InvokeAsync(componentInfo.ViewComponentName, Arg.Any<object>()).Returns(Task.FromResult<IHtmlContent>(new HtmlString("<mock/>")));

        var html = await RenderAsync(new StyledFieldsModel(), binding: FormFieldBinding.Json);

        Assert.That(html, Does.Contain("<mock/>"));
    }

    [Test]
    public async Task Process_ElementIds_AreTheNames_OrOneSettingsFormsOwn()
    {
        var info = new FormComponentInfo { Name = "Text", ViewComponentName = "Text" };
        _resolver.ResolveAsync(Arg.Any<FormPropertyInfo>(), Arg.Any<CancellationToken>()).Returns(info);
        var fields = new List<FormFieldContext>();
        _vch.InvokeAsync("Text", Arg.Any<object>()).Returns(call =>
        {
            var arg = call.ArgAt<object>(1);
            fields.Add((FormFieldContext)arg.GetType().GetProperties()[0].GetValue(arg)!);
            return Task.FromResult<IHtmlContent>(new HtmlString("<mock/>"));
        });
        async Task<List<FormFieldContext>> FieldsAsync(FormFieldBinding binding)
        {
            fields.Clear();
            await RenderAsync(new StyledFieldsModel(), binding: binding);
            return fields.ToList();
        }

        var model = await FieldsAsync(FormFieldBinding.Model);
        var first = await FieldsAsync(FormFieldBinding.Json);
        var second = await FieldsAsync(FormFieldBinding.Json);

        Assert.Multiple(() =>
        {
            Assert.That(model, Is.Not.Empty);
            Assert.That(model.All(f => f.ElementId == f.Name));
            Assert.That(first.All(f => f.ElementId.EndsWith("_" + f.Name) && char.IsLetter(f.ElementId[0])));
            Assert.That(first.Concat(second).Concat(model).Select(f => f.ElementId), Is.Unique);
        });
    }

    [Test]
    public async Task Process_TextLocalizerRegistered_TranslatesGroupHeadings()
    {
        var text = Substitute.For<WebWayCMS.Forms.Localization.ICmsTextLocalizer>();
        text.Find(default!, default!).ReturnsForAnyArgs((string?)null);
        text.FindName(default).ReturnsForAnyArgs((string?)null);
        text.Find(typeof(GroupedModel).Assembly, "First").Returns("Premier");
        var services = new ServiceCollection();
        services.AddSingleton(_vch);
        services.AddSingleton(text);
        _viewContext.HttpContext.RequestServices = services.BuildServiceProvider();

        var html = await RenderAsync(new GroupedModel());

        Assert.That(html, Does.Contain(">Premier<"));
    }
}
