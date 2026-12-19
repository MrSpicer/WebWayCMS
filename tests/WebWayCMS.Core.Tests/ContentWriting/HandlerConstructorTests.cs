using System.Reflection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Page;

namespace WebWayCMS.Core.Tests.ContentWriting;

/// <summary>Every admin handler and reader refuses a missing dependency when it is built, not on the first request.</summary>
[TestFixture]
public class HandlerConstructorTests
{
    private static IEnumerable<TestCaseData> RequiredDependencies()
        => typeof(PageAdminHandler).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith("WebWayCMS.Models", StringComparison.Ordinal) == true
                && (t.Name.EndsWith("AdminHandler", StringComparison.Ordinal) || t.Name.EndsWith("Reader", StringComparison.Ordinal)))
            .Append(typeof(ZoneItemPropertiesBuilder))
            .SelectMany(t => t.GetConstructors().Single().GetParameters().Where(p => !p.HasDefaultValue)
                .Select(p => new TestCaseData(t, p.Position).SetArgDisplayNames(t.Name, p.Name!)));

    private static object Create(Type type)
    {
        if (type.IsInterface)
            return Substitute.For([type], []);
        var constructor = type.GetConstructors().Single();
        return constructor.Invoke(Arguments(constructor));
    }

    private static object?[] Arguments(ConstructorInfo constructor)
        => constructor.GetParameters().Select(p => p.HasDefaultValue ? null : Create(p.ParameterType)).ToArray();

    [TestCaseSource(nameof(RequiredDependencies))]
    public void ANullDependency_Throws(Type type, int position)
    {
        var constructor = type.GetConstructors().Single();
        var arguments = Arguments(constructor);
        arguments[position] = null;

        Assert.That(() => constructor.Invoke(arguments), Throws.TargetInvocationException.With.InnerException.TypeOf<ArgumentNullException>());
    }
}
