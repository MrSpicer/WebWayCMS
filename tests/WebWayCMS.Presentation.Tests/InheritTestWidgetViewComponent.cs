using Microsoft.AspNetCore.Mvc;

using WebWayCMS.ContentZones;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Presentation.Tests;

/// <summary>Exposes <see cref="WidgetViewComponent"/>'s widget-context members to the tests.</summary>
internal sealed class InheritTestWidgetViewComponent : WidgetViewComponent
{
    public IViewComponentResult Render(WidgetConfiguration? config) => ModeView(config, (object?)null);

    public IViewComponentResult Render<TModel>(WidgetConfiguration? config, TModel model) => ModeView(config, model);

    public void Provide(Guid nodeId, string contentType) => ProvideSubject(nodeId, contentType);

    public WidgetContext Context => WidgetContext;

    public bool OnWidgetRoute() => IsWidgetRouteRequest();
}
