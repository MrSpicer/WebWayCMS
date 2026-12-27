using System.Reflection;

using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Mapping;
using WebWayCMS.Startup;

namespace WebWayCMS;

internal sealed class WebWayCmsBuilder : IWebWayCmsBuilder
{
    private readonly bool _withDatabase;
    private readonly bool _isIsolated;
    private readonly HashSet<string> _skippedAssemblies = new(StringComparer.Ordinal);
    private readonly List<Assembly> _assemblies = new();
    private readonly List<Assembly> _themeAssemblies = new();
    private readonly List<InstalledTheme> _themes = new();
    private readonly List<Type> _migrationContextTypes = new();
    private readonly List<Profile> _profiles = new();
    private readonly List<string> _contentSeedFiles = new();
    private readonly List<Assembly> _contentSeedAssemblies = new();
    private readonly HashSet<Type> _moduleTypes = new();
    private readonly HashSet<Type> _otherHostModuleTypes = new();

    /// <param name="withDatabase">False when the caller registers the database contexts itself: none is added here then.</param>
    public WebWayCmsBuilder(
        IServiceCollection services, IConfiguration configuration, CmsHostKinds hostKind = CmsHostKinds.Admin, bool withDatabase = true)
    {
        HostKind = hostKind;
        Services = services ?? throw new ArgumentNullException(nameof(services));
        _withDatabase = withDatabase;
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _isIsolated = configuration.GetSection(TenancyOptions.SectionName).Get<TenancyOptions>() is { IsIsolated: true };
    }

    public IServiceCollection Services { get; }

    public IConfiguration Configuration { get; }

    public CmsHostKinds HostKind { get; }

    /// <summary>Names of the assemblies of modules that do not apply to this kind of host, or need the catalog an isolated one lacks.</summary>
    internal IReadOnlyCollection<string> SkippedAssemblies => _skippedAssemblies;

    internal IReadOnlyList<Assembly> Assemblies => _assemblies;

    internal IReadOnlyList<Assembly> ThemeAssemblies => _themeAssemblies;

    internal IReadOnlyList<InstalledTheme> Themes => _themes;

    internal IReadOnlyList<Type> MigrationContextTypes => _migrationContextTypes;

    internal IReadOnlyList<Profile> Profiles => _profiles;

    internal IReadOnlyList<string> ContentSeedFiles => _contentSeedFiles;

    internal IReadOnlyList<Assembly> ContentSeedAssemblies => _contentSeedAssemblies;

    public IWebWayCmsBuilder AddApplicationAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        if (_assemblies.Contains(assembly))
            return this;

        _assemblies.Add(assembly);
        // Only an assembly that has entity configurations joins the EF model: EF warns on every model build about
        // a scanned assembly without any (e.g. a widgets-only package).
        if (HasEntityConfigurations(assembly))
            foreach (var extension in AssemblyModelExtension.ForEveryContext(assembly))
                Services.AddSingleton<ICmsModelExtension>(extension);
        return this;
    }

    public IWebWayCmsBuilder AddTheme(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        if (_themeAssemblies.Contains(assembly))
            return this;

        return AddThemeCore(assembly, ThemeManifestReader.Read(assembly));
    }

    internal IWebWayCmsBuilder AddThemeCore(Assembly assembly, InstalledTheme theme)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(theme);
        if (_themes.Any(t => t.Name.Equals(theme.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"A theme named '{theme.Name}' is already registered.");

        _themeAssemblies.Add(assembly);
        _themes.Add(theme);
        return this;
    }

    /// <summary>Whether the assembly declares a concrete <c>IEntityTypeConfiguration&lt;T&gt;</c>, as EF's scan looks for.</summary>
    internal static bool HasEntityConfigurations(Assembly assembly)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types;
        }

        return types.Any(t => t is { IsAbstract: false, IsGenericTypeDefinition: false }
            && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>)));
    }

    public IWebWayCmsBuilder AddModelConfiguration<TConfig>() where TConfig : class, ICmsModelExtension
    {
        Services.AddSingleton<ICmsModelExtension, TConfig>();
        return this;
    }

    public IWebWayCmsBuilder AddModelConfiguration(ICmsModelExtension extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        Services.AddSingleton<ICmsModelExtension>(extension);
        return this;
    }

    public IWebWayCmsBuilder ConfigureModel(Action<ModelBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        Services.AddSingleton<ICmsModelExtension>(new DelegateModelExtension(configure));
        return this;
    }

    public IWebWayCmsBuilder AddContentType<T>(string contentTypeKey, string? displayName = null, string? pluralDisplayName = null,
        Data.Services.ContentTypes.ContentTypeScope scope = Data.Services.ContentTypes.ContentTypeScope.Site, bool delivered = true)
        where T : class, IVersionedContent
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentTypeKey);
        CmsRenderingRegistration.AddContentStore<T>(Services, contentTypeKey, displayName, pluralDisplayName, scope, delivered);
        return this;
    }

    public IWebWayCmsBuilder AddAuthorizationGuard<TGuard>() where TGuard : class, IContentAuthorizationGuard
    {
        Services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentAuthorizationGuard, TGuard>());
        return this;
    }

    public IWebWayCmsBuilder AddLifecycleGuard<TGuard>() where TGuard : class, IContentLifecycleGuard
    {
        Services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentLifecycleGuard, TGuard>());
        return this;
    }

    public IWebWayCmsBuilder AddLifecycleHandler<THandler>() where THandler : class, IContentLifecycleHandler
    {
        Services.TryAddEnumerable(ServiceDescriptor.Scoped<IContentLifecycleHandler, THandler>());
        return this;
    }

    public IWebWayCmsBuilder AddAccessChangeHandler<THandler>() where THandler : class, IAccessChangeHandler
    {
        Services.TryAddEnumerable(ServiceDescriptor.Scoped<IAccessChangeHandler, THandler>());
        return this;
    }

    public IWebWayCmsBuilder AddPersonalDataContributor<TContributor>() where TContributor : class, PersonalData.IPersonalDataContributor
    {
        Services.TryAddEnumerable(ServiceDescriptor.Scoped<PersonalData.IPersonalDataContributor, TContributor>());
        return this;
    }

    public IWebWayCmsBuilder AddCookie(Cookies.CookieDeclaration cookie)
    {
        ArgumentNullException.ThrowIfNull(cookie);
        Services.AddSingleton(cookie);
        return this;
    }

    public IWebWayCmsBuilder AddMappingProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profiles.Add(profile);
        return this;
    }

    public IWebWayCmsBuilder AddMigrationsContext<TContext>(string historyTable) where TContext : DbContext
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(historyTable);
        if (!_withDatabase)
            return this;

        CmsDatabaseRegistration.AddContext<TContext>(Services, Configuration, historyTable);
        _migrationContextTypes.Add(typeof(TContext));
        return this;
    }

    public IWebWayCmsBuilder AddContentSeedFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _contentSeedFiles.Add(path);
        return this;
    }

    public IWebWayCmsBuilder AddContentSeedAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        if (_contentSeedAssemblies.Contains(assembly))
            return this;

        _contentSeedAssemblies.Add(assembly);
        return this;
    }

    public IWebWayCmsBuilder AddModule<TModule>() where TModule : IWebWayCmsModule, new()
        => AddModule(new TModule());

    public IWebWayCmsBuilder AddModule(IWebWayCmsModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        var type = module.GetType();
        if (_moduleTypes.Contains(type))
            return this;
        if (!module.HostKinds.HasFlag(HostKind) || (_isIsolated && module.NeedsCatalog))
        {
            _otherHostModuleTypes.Add(type);
            _skippedAssemblies.Add(type.Assembly.GetName().Name!);
            return this;
        }

        foreach (var dependency in module.DependsOn)
        {
            if (_moduleTypes.Contains(dependency))
                continue;
            throw new InvalidOperationException(
                $"WebWayCMS module '{type.FullName}' needs module '{dependency.FullName}', which "
                + (_otherHostModuleTypes.Contains(dependency)
                    ? $"does not apply to this kind of host ({(_isIsolated ? "isolated" : HostKind)})."
                    : "is not installed. Reference its package, or add it before this module."));
        }

        _moduleTypes.Add(type);
        module.Configure(this);
        return this;
    }

    public IWebWayCmsBuilder AddBootStep(CmsBootPosition position, string name, Func<IServiceProvider, CancellationToken, Task> run,
        CmsBootStepScope scope = CmsBootStepScope.EachSite)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(run);
        Services.AddCmsBootStep(position, name, run, scope);
        return this;
    }

    public IWebWayCmsBuilder AddPipelineStep(CmsPipelinePosition position, Action<WebApplication> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        Services.AddCmsPipelineStep(position, configure);
        return this;
    }

    internal void RegisterCatalogs()
    {
        Services.AddSingleton(new CmsAssemblyCatalog(_assemblies));
        Services.AddSingleton(new CmsMigrationsContextCatalog(_migrationContextTypes));
        Services.AddSingleton(new CmsContentSeedCatalog(_contentSeedFiles, _contentSeedAssemblies));
    }
}
