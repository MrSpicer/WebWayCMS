using System.Security.Claims;
using System.Text.Json;

using Microsoft.AspNetCore.Http;

using NSubstitute;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentOperations;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.RecycleBin;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Core.Tests.ContentOperations;

/// <summary>A <see cref="ContentOperationService"/> over doubles that allow everything, and what they were asked.</summary>
internal sealed class OperationSetup
{
    public static readonly ContentOperationCaller Caller = new(new ClaimsPrincipal(new ClaimsIdentity("Test")));

    public OperationSetup()
    {
        Articles = Handler("articles", () => new OperationForm());
        Articles.SupportsVersionHistory.Returns(true);
        Articles.SupportsPublishing.Returns(true);
        Lists = Handler("lists", () => new FakeUpsert());
        Notes = Handler("notes", () => new TwiceContainedForm());
        Surface = Handler("surface", () => new FakeUpsert());
        Surface.IsContentType.Returns(false);
        Registry = Substitute.For<IAdminHandlerRegistry>();
        IAdminCrudHandler[] all = [Articles, Lists, Notes, Surface];
        Registry.All.Returns(all);
        Registry.GetHandler(Arg.Any<string>()).Returns(c => all.FirstOrDefault(h => h.ContentType == c.Arg<string>()));

        Lifecycle = Substitute.For<IContentLifecycle>();
        Lifecycle.AuthorizeAsync(Arg.Do<ContentOperation>(Asked.Add), Arg.Any<CancellationToken>()).Returns(_ => Decision);
        Scope = Substitute.For<IContentVariantScope>();
        Scope.Use(Arg.Do<ContentVariant>(Variants.Add)).Returns(Substitute.For<IDisposable>());
        Scope.Current.Returns(_ => Variants.Count == 0 ? ContentVariant.Default : Variants[^1]);
        Items = Substitute.For<IItemPermissions>();
        Items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Arg.Any<Guid>(), null, Arg.Any<CancellationToken>()).Returns(_ => MayView);
        Items.AllowsVersionAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => MayView);
        Items.RequestForAsync(ContentPermissions.View, Arg.Any<Guid>(), null, Arg.Any<CancellationToken>()).Returns(_ => Exists ? new PermissionRequest(ContentPermissions.View) : null);
        Items.NodeOfVersionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => Exists ? Node : (Guid?)null);
        Fields = Substitute.For<IContentFieldAccess>();
        Fields.ForFormAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Type>(), Arg.Any<CancellationToken>()).Returns(_ => new ContentFormFieldAccess(Hidden, []));
        Permissions = Substitute.For<IPermissionService>();
        Permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => new PermissionDecision(Granted(c.Arg<PermissionRequest>()), PermissionDecisionReason.Rule));
        Filters = Substitute.For<IContentPermissionFilters>();
        Filters.Use().Returns(Substitute.For<IDisposable>());
        Bin = Substitute.For<IRecycleBinService>();
    }

    public IAdminCrudHandler Articles { get; }
    public IAdminCrudHandler Lists { get; }
    public IAdminCrudHandler Notes { get; }
    public IAdminCrudHandler Surface { get; }
    public IAdminHandlerRegistry Registry { get; }
    public IContentLifecycle Lifecycle { get; }
    public IContentVariantScope Scope { get; }
    public IItemPermissions Items { get; }
    public IContentFieldAccess Fields { get; }
    public IPermissionService Permissions { get; }
    public IContentPermissionFilters Filters { get; }
    public IRecycleBinService Bin { get; }
    public ISiteContext? Site { get; set; }
    public IContentVariantAxis[] Axes { get; set; } = [];
    public IContentTypeRegistry? ContentTypes { get; set; }
    public IContentTypeRegistrationService? Registrations { get; set; }

    public Guid Node { get; } = Guid.NewGuid();
    public List<ContentOperation> Asked { get; } = [];
    public List<ContentVariant> Variants { get; } = [];
    public ContentGuardDecision Decision { get; set; } = ContentGuardDecision.Allow;
    public bool MayView { get; set; } = true;
    public bool Exists { get; set; } = true;
    public string[] Hidden { get; set; } = [];
    public Func<PermissionRequest, bool> Granted { get; set; } = _ => true;

    public ContentOperationService Service => new(
        Registry, new ContentRelationRegistry(new WriteRegistryOver(Registry)), ContentTypes, Registrations, Lifecycle, Scope, Site, Axes,
        Items, Fields, Permissions, Filters, Bin);

    /// <summary>The service with nothing but its handlers (and the gate): every optional part missing.</summary>
    public ContentOperationService Bare => new(Registry, lifecycle: Lifecycle);

    public static JsonElement Json(string raw) => JsonSerializer.Deserialize<JsonElement>(raw);

    private static IAdminCrudHandler Handler(string type, Func<object> form)
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns(type);
        handler.DisplayName.Returns(type.ToUpperInvariant());
        handler.IsContentType.Returns(true);
        handler.SecondaryApiListKeys.Returns([]);
        handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);
        handler.CreateEmptyUpsertViewModel().Returns(_ => form());
        handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>()).Returns((object?)null);
        handler.GetVariantsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        return handler;
    }
}
