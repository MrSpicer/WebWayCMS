using NSubstitute;
using NUnit.Framework;

using WebWayCMS.Attributes;

namespace WebWayCMS.Forms.Tests;

[TestFixture]
public class FormComponentResolverTests
{
    private IFormComponentRegistry _registry = null!;
    private FormComponentResolver _resolver = null!;

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<IFormComponentRegistry>();
        _resolver = new FormComponentResolver(_registry);
    }

    [Test]
    public void Constructor_NullRegistry_ThrowsArgumentNullException()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => new FormComponentResolver(null!));
        Assert.That(ex!.ParamName, Is.EqualTo("registry"));
    }

    [Test]
    public async Task Resolve_NullProp_ReturnsNull()
    {
        Assert.That(await _resolver.ResolveAsync(null!), Is.Null);
    }

    [Test]
    public async Task Resolve_ExplicitFormComponent_ReturnsByName()
    {
        var customComponent = new FormComponentInfo { Name = "Custom", ViewComponentName = "Custom" };
        _registry.GetByNameAsync("Custom", Arg.Any<CancellationToken>()).Returns(customComponent);
        var prop = new FormPropertyInfo { FormComponent = "Custom", PropertyType = typeof(string) };

        var result = await _resolver.ResolveAsync(prop);

        Assert.That(result, Is.SameAs(customComponent));
    }

    [Test]
    public async Task Resolve_ExplicitFormComponentNotFound_FallsThroughToEditorType()
    {
        var editorComponent = new FormComponentInfo { Name = "Number", EditorTypeAlias = EditorType.Number };
        _registry.GetByNameAsync("Custom", Arg.Any<CancellationToken>()).Returns((FormComponentInfo?)null);
        _registry.GetForEditorTypeAsync(EditorType.Number, Arg.Any<CancellationToken>()).Returns(editorComponent);
        var prop = new FormPropertyInfo
        {
            FormComponent = "Custom",
            EditorType = EditorType.Number,
            PropertyType = typeof(int)
        };

        var result = await _resolver.ResolveAsync(prop);

        Assert.That(result, Is.SameAs(editorComponent));
    }

    [Test]
    public async Task Resolve_EditorTypeMatch_ReturnsForEditorType()
    {
        var textComponent = new FormComponentInfo { Name = "Textarea", EditorTypeAlias = EditorType.TextArea };
        _registry.GetForEditorTypeAsync(EditorType.TextArea, Arg.Any<CancellationToken>()).Returns(textComponent);
        var prop = new FormPropertyInfo { EditorType = EditorType.TextArea, PropertyType = typeof(string) };

        var result = await _resolver.ResolveAsync(prop);

        Assert.That(result, Is.SameAs(textComponent));
    }

    [Test]
    public async Task Resolve_EditorTypeNotFound_FallsThroughToDefaultForType()
    {
        var stringComponent = new FormComponentInfo { Name = "Text", IsDefaultForType = true };
        _registry.GetForEditorTypeAsync(EditorType.TextArea, Arg.Any<CancellationToken>()).Returns((FormComponentInfo?)null);
        _registry.GetDefaultForAsync(typeof(string), Arg.Any<CancellationToken>()).Returns(stringComponent);
        var prop = new FormPropertyInfo { EditorType = EditorType.TextArea, PropertyType = typeof(string) };

        var result = await _resolver.ResolveAsync(prop);

        Assert.That(result, Is.SameAs(stringComponent));
    }

    [Test]
    public async Task Resolve_ClrDefault_ReturnsDefaultFor()
    {
        var intComponent = new FormComponentInfo { Name = "Number", IsDefaultForType = true };
        _registry.GetDefaultForAsync(typeof(int), Arg.Any<CancellationToken>()).Returns(intComponent);
        var prop = new FormPropertyInfo { PropertyType = typeof(int) };

        var result = await _resolver.ResolveAsync(prop);

        Assert.That(result, Is.SameAs(intComponent));
    }

    [Test]
    public async Task Resolve_NullableUnwrapsToUnderlyingType()
    {
        var intComponent = new FormComponentInfo { Name = "Number", IsDefaultForType = true };
        _registry.GetDefaultForAsync(typeof(int), Arg.Any<CancellationToken>()).Returns(intComponent);
        var prop = new FormPropertyInfo { PropertyType = typeof(int?) };

        var result = await _resolver.ResolveAsync(prop);

        Assert.That(result, Is.SameAs(intComponent));
    }

    [Test]
    public async Task Resolve_TextFallback_ReturnsTextComponent()
    {
        var textComponent = new FormComponentInfo { Name = "Text", ViewComponentName = "Text" };
        _registry.GetByNameAsync("Text", Arg.Any<CancellationToken>()).Returns(textComponent);
        var prop = new FormPropertyInfo { PropertyType = typeof(string) };

        var result = await _resolver.ResolveAsync(prop);

        Assert.That(result, Is.SameAs(textComponent));
    }

    [Test]
    public async Task Resolve_TextFallbackMissing_ReturnsNull()
    {
        _registry.GetByNameAsync("Text", Arg.Any<CancellationToken>()).Returns((FormComponentInfo?)null);
        var prop = new FormPropertyInfo { PropertyType = typeof(string) };

        var result = await _resolver.ResolveAsync(prop);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Resolve_NoMatch_ReturnsNull()
    {
        _registry.GetByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((FormComponentInfo?)null);
        _registry.GetForEditorTypeAsync(Arg.Any<EditorType>(), Arg.Any<CancellationToken>()).Returns((FormComponentInfo?)null);
        _registry.GetDefaultForAsync(Arg.Any<Type>(), Arg.Any<CancellationToken>()).Returns((FormComponentInfo?)null);
        var prop = new FormPropertyInfo { PropertyType = typeof(object) };

        var result = await _resolver.ResolveAsync(prop);

        Assert.That(result, Is.Null);
    }
}
