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
using WebWayCMS.Mapping;
using WebWayCMS.Startup;

namespace WebWayCMS;

internal sealed class WebWayCmsBuilder : IWebWayCmsBuilder
{
    private readonly IConfiguration _configuration;
    private readonly List<Assembly> _assemblies = new();
    private readonly List<Type> _migrationContextTypes = new();
    private readonly List<Profile> _profiles = new();
    private readonly List<string> _contentSeedFiles = new();
    private readonly List<Assembly> _contentSeedAssemblies = new();
    private readonly HashSet<Type> _moduleTypes = new();
    private readonly HashSet<Type> _otherHostModuleTypes = new();

    public WebWayCmsBuilder(IServiceCollection services, IConfiguration configuration, CmsHostKinds hostKind = CmsHostKinds.Admin)
    {
        HostKind = hostKind;
        Services = services ?? throw new ArgumentNullException(nameof(services));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    public IServiceCollection Services { get; }

    public CmsHostKinds HostKind { get; }

    internal IReadOnlyList<Assembly> Assemblies => _assemblies;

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

    public IWebWayCmsBuilder AddContentType<T>(string contentTypeKey, string? displayName = null, string? pluralDisplayName = null)
        where T : class, IVersionedContent
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentTypeKey);
        CmsRenderingRegistration.AddContentStore<T>(Services, contentTypeKey, displayName, pluralDisplayName);
        return this;
    }

    public IWebWayCmsBuilder AddMediaStore<TStore>() where TStore : class, IMediaBlobStore
    {
        // The default is registered with TryAdd, so an explicit host choice registered here wins
        // regardless of the order the two registrations happen in.
        Services.AddScoped<IMediaBlobStore, TStore>();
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

    public IWebWayCmsBuilder AddMappingProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profiles.Add(profile);
        return this;
    }

    public IWebWayCmsBuilder AddMigrationsContext<TContext>(string historyTable) where TContext : DbContext
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(historyTable);
        var connectionString = _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
        Services.AddDbContext<TContext>(options =>
            options.UseNpgsql(connectionString, b => b.MigrationsHistoryTable(historyTable)));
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
        if (!module.HostKinds.HasFlag(HostKind))
        {
            _otherHostModuleTypes.Add(type);
            return this;
        }

        foreach (var dependency in module.DependsOn)
        {
            if (_moduleTypes.Contains(dependency))
                continue;
            throw new InvalidOperationException(
                $"WebWayCMS module '{type.FullName}' needs module '{dependency.FullName}', which "
                + (_otherHostModuleTypes.Contains(dependency)
                    ? $"does not apply to this kind of host ({HostKind})."
                    : "is not installed. Reference its package, or add it before this module."));
        }

        _moduleTypes.Add(type);
        module.Configure(this);
        return this;
    }

    public IWebWayCmsBuilder AddBootStep(CmsBootPosition position, string name, Func<IServiceProvider, CancellationToken, Task> run)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(run);
        Services.AddCmsBootStep(position, name, run);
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
