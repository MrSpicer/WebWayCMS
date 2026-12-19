using System.Reflection;

namespace WebWayCMS.Host.Tests.Startup;

/// <summary>An assembly whose name and assembly attributes a test sets (or whose attributes cannot be read).</summary>
internal sealed class FakeAssembly : Assembly
{
    private readonly string _fullName;
    private readonly Attribute[] _attributes;
    private readonly bool _throwOnAttributes;

    public FakeAssembly(string fullName, bool throwOnAttributes = false, params Attribute[] attributes)
    {
        _fullName = fullName;
        _attributes = attributes;
        _throwOnAttributes = throwOnAttributes;
    }

    public override string FullName => _fullName;

    /// <summary>When set, <see cref="GetTypes"/> returns (or throws) what this gives.</summary>
    public Func<Type[]>? Types { get; init; }

    public override Type[] GetTypes() => Types?.Invoke() ?? [];

    public override object[] GetCustomAttributes(Type attributeType, bool inherit)
    {
        if (_throwOnAttributes)
            throw new FileNotFoundException("A dependency of this assembly is missing.");

        var matches = _attributes.Where(attributeType.IsInstanceOfType).ToArray();
        var result = Array.CreateInstance(attributeType, matches.Length);
        Array.Copy(matches, result, matches.Length);
        return (object[])result;
    }

    public override object[] GetCustomAttributes(bool inherit) => GetCustomAttributes(typeof(Attribute), inherit);
}
