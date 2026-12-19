using System.Reflection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests.ContentWriting;

/// <summary>
/// An admin handler hands every member of <see cref="IContentWriteHandler"/> to the type's write handler. A member
/// added there with a default implementation, and forgotten in <see cref="AdminCrudModel{TDto}"/>, fails here.
/// </summary>
[TestFixture]
public class AdminCrudModelDelegationTests
{
    private static IEnumerable<TestCaseData> Members()
        => typeof(IContentWriteHandler).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => new TestCaseData(m).SetArgDisplayNames($"{m.Name}/{m.GetParameters().Length}"));

    private static object? Argument(Type type)
    {
        if (type == typeof(string)) return Guid.NewGuid().ToString();
        if (type == typeof(Guid) || type == typeof(Guid?)) return Guid.NewGuid();
        if (type == typeof(int?)) return 7;
        if (type == typeof(Type)) return typeof(string);
        if (type == typeof(object)) return new object();
        if (type == typeof(IReadOnlyList<Guid>)) return new List<Guid> { Guid.NewGuid() };
        return type.IsInterface ? Substitute.For([type], []) : Activator.CreateInstance(type);
    }

    [TestCaseSource(nameof(Members))]
    public void EveryWriteMember_ReachesTheWriteHandler_WithItsArguments(MethodInfo member)
    {
        var writes = Substitute.For<IContentWriteHandler>();
        IContentWriteHandler admin = new StubAdminCrudModel(writes, Substitute.For<IContentStore<ContentBlockDTO>>());
        var arguments = member.GetParameters().Select(p => Argument(p.ParameterType)).ToArray();

        member.Invoke(admin, arguments);

        var call = writes.ReceivedCalls().Single();
        Assert.Multiple(() =>
        {
            Assert.That(call.GetMethodInfo(), Is.EqualTo(member));
            Assert.That(call.GetArguments(), Is.EqualTo(arguments));
        });
    }
}
