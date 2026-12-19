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

using WebWayCMS.Attributes;
using WebWayCMS.TagHelpers;

namespace WebWayCMS.Forms.Tests;

/// <summary>A relation to a content type this host does not install has no field.</summary>
[TestFixture]
public class FormFieldsTagHelperOptionalTargetTests
{
    private sealed class Model
    {
        [FormProperty(FormComponent = "Text")]
        [ContentRelation("images", TargetOptional = true)]
        public Guid? Image { get; set; }

        [FormProperty(FormComponent = "Text")]
        [ContentRelation("images")]
        public Guid? Fixed { get; set; }
    }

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

    private void Install(IRelationTargets? targets)
    {
        var services = new ServiceCollection().AddSingleton(_vch);
        if (targets != null)
            services.AddSingleton(targets);
        _viewContext.HttpContext.RequestServices = services.BuildServiceProvider();
    }

    private async Task<string> RenderAsync(object model)
    {
        var helper = new FormFieldsTagHelper(_resolver) { For = model, ViewContext = _viewContext };
        var context = new TagHelperContext([], new Dictionary<object, object>(), "id");
        var output = new TagHelperOutput("form-fields", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        await helper.ProcessAsync(context, output);
        return output.Content.GetContent();
    }

    [TestCase(true, true)]
    [TestCase(false, false)]
    [TestCase(null, true, TestName = "Process_HostThatDoesNotSay_ShowsTheField")]
    public async Task Process_OptionalTarget_ShowsItsFieldOnlyWhenInstalled(bool? installed, bool shown)
    {
        IRelationTargets? targets = null;
        if (installed is { } answer)
        {
            targets = Substitute.For<IRelationTargets>();
            targets.IsInstalled("images").Returns(answer);
        }
        Install(targets);

        var html = await RenderAsync(new Model());

        Assert.Multiple(() =>
        {
            Assert.That(html.Contains("<input name=\"Image\"/>"), Is.EqualTo(shown));
            Assert.That(html, Does.Contain("<input name=\"Fixed\"/>"));
        });
    }
}
