using System.Reflection;

using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Mapping;
using WebWayCMS.Startup;

namespace WebWayCMS;

/// <summary>
/// Fluent builder for extending a WebWayCMS host with its own EF-backed content types, mapping
/// profiles, and migrations — entirely from the host's own project, with no CMS source changes.
/// </summary>
public interface IWebWayCmsBuilder
{
    /// <summary>The service collection being configured. Escape hatch for advanced registration.</summary>
    IServiceCollection Services { get; }

    /// <summary>The host's configuration, for a module to bind its own sections.</summary>
    IConfiguration Configuration { get; }

    /// <summary>The kind of host being built, for a module that registers more on one kind than on the other.</summary>
    CmsHostKinds HostKind { get; }

    /// <summary>
    /// Registers the assembly's entity configurations into the EF model (when it has any), enrolls it in the
    /// registration seeders, and adds it as an MVC application part (controllers, view components,
    /// compiled Razor views). One call covers all three.
    /// </summary>
    IWebWayCmsBuilder AddApplicationAssembly(Assembly assembly);

    /// <summary>
    /// Registers a theme package (a Razor class library with an embedded <c>theme.json</c>). Only its compiled
    /// views become an MVC application part: its controllers and view components are never registered.
    /// </summary>
    IWebWayCmsBuilder AddTheme(Assembly assembly);

    /// <summary>Registers a custom model extension type into the EF model.</summary>
    IWebWayCmsBuilder AddModelConfiguration<TConfig>() where TConfig : class, ICmsModelExtension;

    /// <summary>Registers a model extension instance into the EF model.</summary>
    IWebWayCmsBuilder AddModelConfiguration(ICmsModelExtension extension);

    /// <summary>Registers an inline model contribution into the EF model.</summary>
    IWebWayCmsBuilder ConfigureModel(Action<ModelBuilder> configure);

    /// <summary>
    /// Registers the generic content store for a host-defined content type, and the content type itself: it joins
    /// <c>IContentTypeRegistry</c> and gets a content type registration (<c>/wadmin/contenttypes</c>) at boot.
    /// <paramref name="displayName"/> / <paramref name="pluralDisplayName"/> are the registration's starting
    /// names; when omitted they come from the type's admin handler, else from <typeparamref name="T"/>'s name.
    /// A host that turns the content delivery API on returns the type's published items to anyone, unless
    /// <paramref name="delivered"/> is false.
    /// </summary>
    IWebWayCmsBuilder AddContentType<T>(string contentTypeKey, string? displayName = null, string? pluralDisplayName = null,
        Data.Services.ContentTypes.ContentTypeScope scope = Data.Services.ContentTypes.ContentTypeScope.Site, bool delivered = true)
        where T : class, IVersionedContent;

    /// <summary>Contributes a mapping profile to the shared <see cref="IMapper"/> singleton.</summary>
    IWebWayCmsBuilder AddMappingProfile(Profile profile);

    /// <summary>
    /// Registers a module's or host's context with Npgsql and the given history table, and enrolls it in the startup
    /// migration runner: a migrations-only context over content tables (<see cref="CmsExtensionDbContext{TSelf}"/>),
    /// or a context of its own that the code also uses at runtime.
    /// </summary>
    IWebWayCmsBuilder AddMigrationsContext<TContext>(string historyTable) where TContext : DbContext;

    /// <summary>
    /// Registers a JSON content seed file to be applied at startup (path resolved against the host's
    /// content root when not rooted).
    /// </summary>
    IWebWayCmsBuilder AddContentSeedFile(string path);

    /// <summary>
    /// Registers an assembly whose embedded <c>*.contentseed.json</c> resources are applied at startup.
    /// </summary>
    IWebWayCmsBuilder AddContentSeedAssembly(Assembly assembly);

    /// <summary>
    /// Adds an authorization guard (scoped): decides who may write content. Without one (a host with no admin) only
    /// the system may write, so such a host registers its own before it saves content from a public form. With
    /// several, all must allow the action. A type is added once.
    /// </summary>
    IWebWayCmsBuilder AddAuthorizationGuard<TGuard>() where TGuard : class, IContentAuthorizationGuard;

    /// <summary>
    /// Adds a content lifecycle guard (scoped): asked before every content action whether it may run, after the
    /// authorization guards; it can only refuse, never open writes by itself. A type is added once.
    /// </summary>
    IWebWayCmsBuilder AddLifecycleGuard<TGuard>() where TGuard : class, IContentLifecycleGuard;

    /// <summary>
    /// Adds a content lifecycle handler (scoped): told after every content action committed, in registration
    /// order, on a fresh scope; its failures are logged and never fail the action. A type is added once.
    /// </summary>
    IWebWayCmsBuilder AddLifecycleHandler<THandler>() where THandler : class, IContentLifecycleHandler;

    /// <summary>
    /// Adds an access change handler (scoped): told after each action that changed roles, users' roles, permission rules or
    /// limited API tokens, on a fresh scope; its failures are logged and never fail the action. A type is added once.
    /// </summary>
    IWebWayCmsBuilder AddAccessChangeHandler<THandler>() where THandler : class, IAccessChangeHandler;

    /// <summary>
    /// Adds a personal data contributor (scoped): a package's part of a user's export and erasure. A type is added once.
    /// </summary>
    IWebWayCmsBuilder AddPersonalDataContributor<TContributor>() where TContributor : class, PersonalData.IPersonalDataContributor;

    /// <summary>Declares a first-party cookie for the cookie registry (name, purpose, lifetime and consent category).</summary>
    IWebWayCmsBuilder AddCookie(Cookies.CookieDeclaration cookie);

    /// <summary>
    /// Adds work to run at startup, at a named position in the boot sequence. It gets its own DI scope. A failure is
    /// logged under <paramref name="name"/> and stops the startup unless the host turned <c>throwOnError</c> off.
    /// Several hosts may boot at once and every boot runs it again, so it must be idempotent. It runs once per site, in
    /// that site, unless <paramref name="scope"/> declares that it belongs to none.
    /// </summary>
    IWebWayCmsBuilder AddBootStep(CmsBootPosition position, string name, Func<IServiceProvider, CancellationToken, Task> run,
        CmsBootStepScope scope = CmsBootStepScope.EachSite);

    /// <summary>Adds middleware or endpoints at a named position of the request pipeline.</summary>
    IWebWayCmsBuilder AddPipelineStep(CmsPipelinePosition position, Action<WebApplication> configure);

    /// <summary>
    /// Configures a self-registering module (<see cref="IWebWayCmsModule"/>) once: a module type already added,
    /// explicitly or by startup discovery of <see cref="WebWayCmsModuleAttribute"/>, is skipped, and so is one that
    /// does not apply to this <see cref="HostKind"/>. The modules it depends on must have been added before it.
    /// </summary>
    IWebWayCmsBuilder AddModule<TModule>() where TModule : IWebWayCmsModule, new();

    /// <summary>Configures the given module instance once per module type (see <see cref="AddModule{TModule}"/>).</summary>
    IWebWayCmsBuilder AddModule(IWebWayCmsModule module);
}
