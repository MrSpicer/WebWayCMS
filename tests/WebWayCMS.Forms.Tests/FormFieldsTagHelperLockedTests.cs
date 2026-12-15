using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.TagHelpers;

namespace WebWayCMS.Forms.Tests;

/// <summary>A locked field keeps its control in an inert wrapper, followed by the locked help.</summary>
[TestFixture]
public class FormFieldsTagHelperLockedTests
{
    private IFormComponentResolver _resolver = null!;
    private IViewComponentHelper _vch = null!;
    private ViewContext _viewContext = null!;

    [SetUp]
    public void SetUp()
    {
        _resolver = Substitute.For<IFormComponentResolver>();
        _resolver.ResolveAsync(Arg.Any<FormPropertyInfo>(), Arg.Any<CancellationToken>())
            .Returns(new FormComponentInfo { Name = "Text", ViewComponentName = "Text" });
        _vch = Substitute.For<IViewComponentHelper, IViewContextAware>();
        _vch.InvokeAsync("Text", Arg.Any<object>()).Returns(ci =>
        {
            var field = (FormFieldContext)ci.ArgAt<object>(1).GetType().GetProperty("field")!.GetValue(ci.ArgAt<object>(1))!;
            return Task.FromResult<IHtmlContent>(new HtmlString($"<input name=\"{field.Property.Name}\"/>"));
        });

        var services = new ServiceCollection();
        services.AddSingleton(_vch);
        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        _viewContext = new ViewContext
        {
            HttpContext = http,
            ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()),
        };
    }

    private async Task<string> RenderAsync(object model)
    {
        var helper = new FormFieldsTagHelper(_resolver) { For = model, ViewContext = _viewContext };
        var context = new TagHelperContext([], new Dictionary<object, object>(), "id");
        var output = new TagHelperOutput("form-fields", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        await helper.ProcessAsync(context, output);
        return output.Content.GetContent();
    }

    [Test]
    public async Task Process_LockedField_IsWrappedInertWithTheHelp()
    {
        _viewContext.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey] = new[] { "styled" };
        _viewContext.ViewData[FormFieldsTagHelper.LockedHelpHtmlViewDataKey] = "<a href=\"/x\">Edit in the default language</a>";

        var html = await RenderAsync(new StyledFieldsModel());

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("<div class=\"form-field-locked\" data-locked-field=\"Styled\"><div inert><input name=\"Styled\"/></div><p class=\"help\"><a href=\"/x\">Edit in the default language</a></p></div>"));
            Assert.That(html, Does.Contain("<input name=\"Pick\"/>"));
            Assert.That(html, Does.Not.Contain("data-locked-field=\"Pick\""));
        });
    }

    [Test]
    public async Task Process_LockedFieldInAHorizontalGroup_WithoutHelp_IsWrappedOnly()
    {
        _viewContext.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey] = new[] { "Right" };

        var html = await RenderAsync(new HorizontalGroupModel());

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("<div class=\"form-field-locked\" data-locked-field=\"Right\"><div inert><input name=\"Right\"/></div></div>"));
            Assert.That(html, Does.Not.Contain("class=\"help\""));
        });
    }
}
