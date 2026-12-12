using NSubstitute;

using WebWayCMS.Pages;

namespace WebWayCMS.Routing.Tests;

/// <summary>
/// Registry substitutes for tests written against the synchronous getters: each async member answers what the
/// matching sync member is stubbed to answer, so a stub like <c>GetByName("X").Returns(info)</c> also serves
/// code that awaits <c>GetByNameAsync</c>.
/// </summary>
internal static class RegistrySubstitutes
{
    /// <summary>An <see cref="IPageControllerRegistry"/> substitute whose async members answer what its sync stubs answer.</summary>
    public static IPageControllerRegistry PageControllers()
    {
        var registry = Substitute.For<IPageControllerRegistry>();
        registry.GetByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ci => registry.GetByName(ci.ArgAt<string>(0)));
        registry.GetAllControllersAsync(Arg.Any<CancellationToken>())
            .Returns(_ => registry.GetAllControllers());
        registry.ValidateConfigurationAsync(Arg.Any<string>(), Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(ci => registry.ValidateConfiguration(ci.ArgAt<string>(0), ci.ArgAt<object>(1)));
        return registry;
    }
}
