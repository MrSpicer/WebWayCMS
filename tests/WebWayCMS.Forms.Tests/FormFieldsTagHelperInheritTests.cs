using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.TagHelpers;

namespace WebWayCMS.Forms.Tests;

[TestFixture]
public class FormFieldsTagHelperInheritTests
{
    private ViewContext _viewContext = null!;
    private IFormComponentResolver _resolver = null!;
    private IViewComponentHelper _vch = null!;
    private List<FormFieldContext> _fields = null!;

    [SetUp]
    public void SetUp()
    {
        _resolver = Substitute.For<IFormComponentResolver>();
        _resolver.ResolveAsync(Arg.Any<FormPropertyInfo>(), Arg.Any<CancellationToken>()).Returns(new FormComponentInfo { Name = "Text", ViewComponentName = "Text" });
        _vch = Substitute.For<IViewComponentHelper, IViewContextAware>();
        _fields = [];
        _vch.InvokeAsync("Text", Arg.Do<object>(arg => _fields.Add((FormFieldContext)arg.GetType().GetProperty("field")!.GetValue(arg)!)))
            .Returns(Task.FromResult<IHtmlContent>(new HtmlString("<x/>")));

        var services = new ServiceCollection();
        services.AddSingleton(_vch);
        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        _viewContext = new ViewContext(
            new ActionContext(httpContext, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()),
            Substitute.For<Microsoft.AspNetCore.Mvc.ViewEngines.IView>(),
            new ViewDataDictionary(new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary()),
            new TempDataDictionary(httpContext, Substitute.For<ITempDataProvider>()),
            TextWriter.Null,
            new HtmlHelperOptions());
    }

    private async Task RenderAsync()
    {
        var helper = new FormFieldsTagHelper(_resolver)
        {
            For = new InheritFieldsModel(),
            Binding = FormFieldBinding.Json,
            ViewContext = _viewContext
        };
        await helper.ProcessAsync(
            new TagHelperContext(new TagHelperAttributeList(), new Dictionary<object, object>(), "id"),
            new TagHelperOutput("form-fields", new TagHelperAttributeList(),
                (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent())));
    }

    [Test]
    public async Task Process_InheritViewData_ReachesOnlyTheNamedField()
    {
        var option = new WidgetInheritOption(new InheritBinding("faqs", "FaqTopicId"), "FAQ › Topic");
        var binding = new InheritBinding("faqs", "FaqTopicId");
        _viewContext.ViewData[FormFieldsTagHelper.InheritOptionsViewDataKey] =
            new Dictionary<string, IReadOnlyList<WidgetInheritOption>>(StringComparer.OrdinalIgnoreCase) { ["TopicId"] = [option] };
        _viewContext.ViewData[FormFieldsTagHelper.InheritBindingsViewDataKey] =
            new Dictionary<string, InheritBinding>(StringComparer.OrdinalIgnoreCase) { ["TopicId"] = binding };

        await RenderAsync();

        var topic = _fields.Single(f => f.Name == "TopicId");
        var heading = _fields.Single(f => f.Name == "Heading");
        Assert.Multiple(() =>
        {
            Assert.That(topic.InheritOptions, Is.EqualTo(new[] { option }));
            Assert.That(topic.InheritBinding, Is.EqualTo(binding));
            Assert.That(heading.InheritOptions, Is.Empty);
            Assert.That(heading.InheritBinding, Is.Null);
        });
    }

    [Test]
    public async Task Process_NoInheritViewData_FieldsHaveNone()
    {
        await RenderAsync();

        Assert.Multiple(() =>
        {
            Assert.That(_fields, Has.Count.EqualTo(2));
            Assert.That(_fields.All(f => f.InheritOptions.Count == 0 && f.InheritBinding == null), Is.True);
        });
    }
}
