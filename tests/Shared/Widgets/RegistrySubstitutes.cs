using NSubstitute;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;

namespace WebWayCMS.Widgets.Tests;

/// <summary>
/// Registry substitutes for tests written against the synchronous getters: each async member answers what the
/// matching sync member is stubbed to answer, so a stub like <c>GetByName("X").Returns(info)</c> also serves
/// code that awaits <c>GetByNameAsync</c>.
/// </summary>
internal static class RegistrySubstitutes
{
    /// <summary>An <see cref="IWidgetRegistry"/> substitute whose async members answer what its sync stubs answer.</summary>
    public static IWidgetRegistry Widgets()
    {
        var registry = Substitute.For<IWidgetRegistry>();
        registry.GetByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ci => registry.GetByName(ci.ArgAt<string>(0)));
        registry.GetAllComponentsAsync(Arg.Any<CancellationToken>())
            .Returns(_ => registry.GetAllComponents());
        registry.GetComponentsByCategoryAsync(Arg.Any<CancellationToken>())
            .Returns(_ => registry.GetComponentsByCategory());
        registry.CreateDefaultConfigurationAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ci => registry.CreateDefaultConfiguration(ci.ArgAt<string>(0)));
        registry.ValidateConfigurationAsync(
                Arg.Any<string>(), Arg.Any<object>(), Arg.Any<WidgetDisplayMode?>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(ci => ci.ArgAt<IReadOnlyCollection<string>>(3).Count == 0
                ? registry.ValidateConfiguration(ci.ArgAt<string>(0), ci.ArgAt<object>(1), ci.ArgAt<WidgetDisplayMode?>(2))
                : registry.ValidateConfiguration(ci.ArgAt<string>(0), ci.ArgAt<object>(1), ci.ArgAt<WidgetDisplayMode?>(2), ci.ArgAt<IReadOnlyCollection<string>>(3)));
        return registry;
    }
}
