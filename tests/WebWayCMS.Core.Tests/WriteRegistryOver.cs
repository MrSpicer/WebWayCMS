using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests;

/// <summary>The write registry a test's admin registry stands for: the same handlers, seen as write handlers.</summary>
internal sealed class WriteRegistryOver(IAdminHandlerRegistry admin) : IContentWriteHandlerRegistry
{
    public IContentWriteHandler? GetHandler(string contentType) => admin.GetHandler(contentType);

    public IReadOnlyCollection<IContentWriteHandler> All => admin.All;
}
