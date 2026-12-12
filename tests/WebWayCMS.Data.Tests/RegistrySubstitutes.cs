using NSubstitute;

using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

/// <summary>
/// Registry substitutes for tests written against the synchronous getters: each async member answers what the
/// matching sync member is stubbed to answer, so a stub like <c>GetByName("X").Returns(info)</c> also serves
/// code that awaits <c>GetByNameAsync</c>.
/// </summary>
internal static class RegistrySubstitutes
{
    /// <summary>An <see cref="ICMSRouteRegistry"/> substitute whose async getter answers what its sync stub answers.</summary>
    public static ICMSRouteRegistry Routes()
    {
        var registry = Substitute.For<ICMSRouteRegistry>();
        registry.GetActiveRoutesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => registry.GetActiveRoutes());
        return registry;
    }
}
