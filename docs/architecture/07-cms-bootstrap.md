# Area 7: CMS Bootstrap & Application Startup

**Namespaces:**
- `WebWayCMS` — `ServiceCollectionExtensions`, `WebWayCmsApplicationBuilderExtensions`, `IWebWayCmsBuilder`, `IWebWayCmsModule`, `CspOptions`, `CspPolicyBuilder`
- `WebWayCMS.Startup` — `CmsHostSetup` (how every host is put together), `CmsModuleDiscovery`, `CmsModuleOrder`, `CmsMiddlewarePipeline`, `CmsMigrationRunner`, `CmsSiteSeeder`, `CmsRegistrationSync`, `CmsWidgetRegistrationSeeder`, `CmsPageControllerSeeder`, `CmsFormComponentSeeder`, `CmsContentTypeRegistrationSeeder`, `CmsRouteSeeder`, `CmsContentSeedRunner`, `CmsStartupHelpers`, and the DI registrations `CmsDatabaseRegistration`, `CmsRenderingRegistration`, `CmsHttpInfrastructureRegistration`, `CmsCachingRegistration`, `CmsDataProtectionRegistration`, `CmsHealthCheckRegistration`, `CmsLocalizationRegistration`, `CmsSiteRegistration`
- `WebWayCMS.Logging` — `SerilogExtensions`

All of it is in `WebWayCMS.Kernel`, except the admin entry points (`WebWayCmsAdminExtensions`), which are in
`WebWayCMS.Admin`: a host without that package can only be rendering-only. A module's own startup code is in the module (`AccountsModule`, `AdminModule`, …).

**Depends on:** the other kernel libraries
**Consumed by:** Web project `Program.cs` exclusively

---

## 1. Entry Points

The CMS exposes two bootstrap pairs plus a pair of aliases. A host calls one `Add*` in
`Program.cs` before `builder.Build()`, and the matching `Use*` after it.

| DI method | Pipeline method | Mode |
|---|---|---|
| `AddWebWayCmsRendering(services, config)` | `UseWebWayCmsRendering(app)` | Render published content only |
| `AddWebWayCmsAdmin(services, config)` | `UseWebWayCmsAdmin(app)` | Every installed module, the admin ones included |
| `AddWebWayCms(services, config)` | `UseWebWayCms(app)` | Aliases that delegate to the admin pair |

Each `Add*` also has a third overload taking `Action<IWebWayCmsBuilder>? configure`, which is the
host-extensibility seam: the callback runs after the modules and can contribute EF model extensions, host
assemblies, mapping profiles, content stores, and migrations-only contexts. See
[14-host-extensibility](14-host-extensibility.md).

There is also a parameterless `AddWebWayCms(services)` overload used by tests: it registers the core
types and the modules, but **skips the database** — it is not a host entry point.

See [11-deployment-modes](11-deployment-modes.md) for what the split does and does not buy you.

---

## 2. `AddWebWayCmsRendering` — DI Registration Catalog

Runs in this order:

**Database** (`ConfigureDatabaseServices`):
- Reads `ConnectionStrings:DefaultConnection`; throws `InvalidOperationException` if absent
- `AddDbContext<…>` over Npgsql for `CmsDbContext`, `AccountsDbContext`, `LoggingDbContext` and each migrations-only
  context (see [Area 1](01-data-tier.md#1-the-contexts)), the first two with a `ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()` — so two
  instances carrying different `ICmsModelExtension` sets don't share a stale cached model
- `AddDatabaseDeveloperPageExceptionFilter()` in `DEBUG` builds only

**Modules, then the host's builder callback** (`CmsModuleDiscovery.Apply`, then `configure`): every referenced
self-registering module (`[assembly: WebWayCmsModule]`, e.g. `WebWayCMS.Articles`) is configured on the builder, then
the host's callback runs; `RegisterCatalogs()` follows, so both reach every seeder and the MVC part list. See
[Host Extensibility → Modules](14-host-extensibility.md#modules).

**Forwarded headers** (`ConfigureForwardedHeaders`):
- Honours `X-Forwarded-For` and `X-Forwarded-Proto` from loopback only by default; a host widens the
  trust list with `ForwardedHeaders:KnownProxies` / `KnownIPNetworks`, or `TrustAllProxies`. See [Area 13](13-security.md#forwarded-headers)

**Core types** (`AddRenderingCoreTypes`):

| Registration | Lifetime |
|---|---|
| `IHttpContextAccessor` | — |
| `IAuthorizationPolicyProvider` → `PermissionPolicyProvider`, `IAuthorizationHandler` → `PermissionAuthorizationHandler` (`[RequirePermission]`, [Area 24](24-permissions.md)) | singleton / scoped |
| `IViewDiscoveryService` → `ViewDiscoveryService` | scoped |
| `IWidgetRegistry` → `WidgetRegistry` | **singleton** |
| `IPageControllerRegistry` → `PageControllerRegistry` | **singleton** |
| `IContentStore<T>` for `PageDTO`, `PageLayoutDTO`, `ContentZoneDTO`, `ContentZoneItemDTO`, `RouteDTO`, `WidgetRegistrationDTO`, `PageControllerRegistrationDTO`, `ContentTypeRegistrationDTO` | scoped |
| `IContentZoneService` → `ContentZoneService` | scoped |
| `IWidgetRegistrationService` → `WidgetRegistrationService` | scoped |
| `IPageControllerRegistrationService` → `PageControllerRegistrationService` | scoped |
| `IFormComponentRegistrationService` → `FormComponentRegistrationService` | scoped |
| `ICMSRouteService` → `CMSRouteService` | scoped |
| `IRouteRegistrationService` → `RouteRegistrationService` | scoped |
| `CMSRouteTransformer` | scoped (it injects scoped services) |
| One write handler per content type (`PageModel`, `PageLayoutModel`, …), as itself and as `IContentWriteHandler`; `IContentWriteHandlerRegistry`; `ContentWriteServices` | scoped |
| `IPageReader`, `IContentZoneReader` | scoped (what rendering reads through) |
| `ContentRelationRegistry`, `IJsonContentSeeder`, `IContentSeedRecordService` | scoped |
| `ICmsTransaction` → `CmsTransaction` | scoped (runs multi-store writes, e.g. an article list delete, in one transaction) |
| `IMapper` from `new MapperConfiguration(cfg => cfg.AddProfile(new MappingProfile()))` | singleton |

A module registers the same kinds of services for what it brings: its stores, write handlers, readers and routable
widgets. The write handlers are registered in both modes. Without the admin no authorization guard is registered, so
only the system may write (see [Area 20](20-content-lifecycle.md#4-guards)). The Admin module (§3) adds the admin
handlers over them.

**MVC application parts** added by `AddRenderingCoreTypes`:
- `AssemblyPart(WebWayCMS.Core)` — controllers and ViewComponents
- `AssemblyPart(WebWayCMS.Forms)` — tag helpers (`FormFieldsTagHelper`)
- `AssemblyPart(WebWayCMS.Presentation)` + `CompiledRazorAssemblyPart(WebWayCMS.Presentation)`
- `AssemblyPart` + `CompiledRazorAssemblyPart` for each `AddApplicationAssembly` assembly (the host's and every
  module's)

**Data Protection** (`CmsDataProtectionRegistration.ConfigureDataProtection`) — the key ring is persisted to the
main database (`DataProtectionKeys`, through `CmsKeyRepository`, also during a tenant's work: the tenants' stored connection
strings are protected with it) under one application name
(`DataProtection:ApplicationName`, default `WebWayCMS`), so every host on the database shares cookies, antiforgery
tokens and emailed account tokens. `DataProtection:Certificates` encrypts the keys. See [Area 8](08-identity-auth.md#data-protection-key-ring).

**Health checks** (`CmsHealthCheckRegistration.ConfigureHealthChecks`) — `AddHealthChecks()` with a
`database` check (`CmsDatabaseHealthCheck`, tag `ready`); the endpoints are mapped by
`MapCmsEndpoints` (§8). Config section `HealthChecks` (`CmsHealthCheckOptions`, `ValidateOnStart`):

| Key | Default | Description |
|---|---|---|
| `HealthChecks:Enabled` | `true` | Map the two endpoints. |
| `HealthChecks:LivePath` | `/healthz/live` | Liveness: answers `Healthy` (200) whenever the process serves requests; runs no checks. |
| `HealthChecks:ReadyPath` | `/healthz/ready` | Readiness: runs the `ready` checks; `Healthy` or `Degraded` 200, `Unhealthy` 503. |

| `database` answers | When |
|---|---|
| `Unhealthy` | The main database can't be reached or has pending migrations; or there are tenants and the key ring is not encrypted; or, on an isolated host, none of its tenants' databases can be served |
| `Degraded` | A tenant's own database can't be reached or has pending migrations. The host still serves the others, so it stays in the load balancer |

A database that takes longer than 5 seconds to answer counts as unreachable.

Both are anonymous, plain text with no exception details, `Cache-Control: no-store`, and excluded from the output
cache. Migrations and seeding run before the host listens, so any answer also means startup finished (a host with
`Tenancy:Provision=false` does neither, and is ready once another host has migrated): point a
container/orchestrator readiness probe at `ReadyPath` and a liveness probe at `LivePath` (a liveness probe on the
database would restart every instance during a database outage).

**Options binding:**
- `services.Configure<CspOptions>(configuration.GetSection("Csp"))`

**What modules add in both modes:**
- **Accounts:** Identity, its cookie, email and account pages (see [Area 8](08-identity-auth.md)), and the rate limiter on
  the sign-in endpoints (`AuthRateLimiting.GetPartition`, 429). A kernel with no accounts has no authentication scheme.
- **Logging:** the `DatabaseLogging` options (`ValidateOnStart`), `ILogEntryStore` → `EfLogEntryStore` (scoped, `TryAdd`, so
  a host's own store wins) and, when `DatabaseLogging:Enabled`, the queue, the flush service and the Serilog sink. See §7.
- **Media, Articles, ContentBlocks, PageHistory:** their content types, widgets and services.

---

## 3. What `AddWebWayCmsAdmin` Adds

It puts the host together the same way; the modules that declare `CmsHostKinds.Admin` take part too, and the others add
their admin screens.

**The Admin module:**
- Route constraints `"notreserved"` → `NotReservedConstraint` and `"admincontenttype"` → `AdminContentTypeConstraint`
- `PreviewAwareReadContext` as the read context (drafts for a signed-in editor's preview)
- `IAdminHandlerRegistry` → `AdminHandlerRegistry` (scoped)
- One `IAdminCrudHandler` per kernel admin screen (`AddAdminCrudHandler<T>()`): a `…AdminHandler` over each content type's
  write handler (a content module registers its own), plus `CMSRouteModel` and `FormComponentRegistrationModel`, which edit no content type
- `PermissionLifecycleGuard` as the `IContentAuthorizationGuard`, and the "Default permission rules" boot step
- `AssemblyPart(WebWayCMS.Admin)` + `CompiledRazorAssemblyPart(WebWayCMS.Admin)`

> `AdminHandlerRegistry` builds its map with `handlers.ToDictionary(h => h.ContentType,
> StringComparer.OrdinalIgnoreCase)`, so two handlers registering the same `ContentType` key throw at
> first resolution. A host content type must pick a key that does not collide with the built-ins.

**The Scheduling module** (section `"Scheduling"`):
- `ScheduledPublishingOptions` (`Enabled` true, `PollInterval` 1 min, 5 s – 1 h; `ValidateOnStart`)
- `IContentScheduleStore` and `IContentScheduleLookup` (scoped), `IScheduledPublishingRunner` (singleton)
- `ScheduledPublishingService` (hosted) when enabled. See [Area 22](22-scheduled-publishing.md).

**The Mcp module:**
- `services.AddWebWayCmsMcp(configuration)` — binds `McpOptions` and registers the server and its content toolsets. Other
  modules add theirs with `AddMcpToolset<T>()`. See [Area 12](12-mcp-server.md).

**EditingAwareness, UserManagement and Dashboard** add their screens and widgets.

**Data retention** (kernel, `CmsRetentionRegistration`): `DataRetentionOptions` from the host-level `DataRetention` section
(`ValidateOnStart`), `IDataRetentionRunner` and, on an admin host that prepares databases, the hosted
`DataRetentionService`. A rendering-only host with no admin host beside it runs it when `DataRetention:Enabled` is `true`. Every `Interval` (default `06:00:00`) it takes the provisioning lock and runs each
`IDataRetentionRule` (registered with DI by the module that owns the data) whose days are above 0: per site of every active
tenant for a `PerSite` rule, once in the main database and once in each other tenant's for a `PerTenant` rule, else once, each as the system on a scope of its own. A rule that fails is logged and the
others still run. Each key but the first two sets a rule's days, `0` keeping forever:

| Key | Default | Rule |
|---|---|---|
| `DataRetention:Interval` | `06:00:00` | How often the rules run |
| `DataRetention:Enabled` | *(an admin host only)* | Whether this host runs them. An isolated host, or one with `Tenancy:Provision=false`, never does |
| `DataRetention:RecycleBin` | `30` | Recycle bin entries older than this are deleted for good ([17 §5](17-content-relations.md#recycle-bin)) |
| `DataRetention:Logs` | `30` | `LogEntries` older than this are deleted in batches through `ILogEntryStore.DeleteBeforeAsync` (Logging module), in every tenant's database |
| `DataRetention:DeletedUsers` | `30` | Soft-deleted users `DeletedUtc` days old are erased through `IPersonalDataService` (Accounts), using the last-Admin guard |
| `DataRetention:ExpiredInvitations` | `30` | Unaccepted invitations whose link expired this many days ago (after `UserManagement:InvitationLifetimeDays`) are erased through `IPersonalDataService` (Accounts) |

The first run on an existing database deletes rows older than these defaults. Each rule logs how many rows it removed.
`EditingAwarenessPruneService` keeps its own short interval instead (housekeeping, not policy). Serilog's file sink
(`Logs/log-.txt`) rolls daily and keeps its default of 31 files ([§7](#7-serilog-configuration)).

A key that is not a whole number of days 0 or more, or an interval that is not a positive time span, stops the startup.

---

## 4. `UseWebWayCms*` — Startup Task Sequence

```
1. ApplyCmsPendingMigrations, ProtectStoredKeys, the tenants' databases (§5)
2. EnsureSites
3. boot steps: BeforeRegistrations
4. EnsureContentTypeRegistrationsSeeded
5. EnsureWidgetRegistrationsSeeded
6. EnsureFormComponentRegistrationsSeeded
7. EnsurePageControllerRegistrationsSeeded
8. EnsureCodeBasedRoutesSeeded
9. boot steps: BeforeContent
10. EnsureJsonContentSeeded
11. boot steps: AfterContent
12. ConfigureCmsPipeline
```

A host with `Tenancy:Provision=false` or `Tenancy:Mode=Isolated` runs step 12 only ([Area 11](11-deployment-modes.md)).

`UseWebWayCms(app)` simply calls `UseWebWayCmsAdmin(app)`.

**Boot steps** are what features and modules add to this sequence (`IWebWayCmsBuilder.AddBootStep(position, name, run)`,
see [Area 14](14-host-extensibility.md#startup-and-pipeline-steps)). The modules', all in admin mode and all at
`BeforeRegistrations`: "Roles and first admin" (Accounts, `CmsIdentitySeeder`), "Content type and relation checks" (Admin,
`CmsRelationValidator`) and "MCP seed tokens" (Mcp, `McpTokenSeeder`).

Every step is idempotent — calling `UseWebWayCms*` on a fully-initialized database is safe and fast.

`EnsureSites` (both modes) creates and syncs the sites before anything writes a node or a route: from the content
seed's `site` blocks, else one generated default site (see [Area 19](19-sites.md)). Every later step runs **once per site**,
in that site's `ISiteScope`, except the form component sync and the boot steps added with `CmsBootStepScope.NoSite`.

The "Content type and relation checks" step checks the content type keys the code declares: every admin
handler with `IsContentType` (all but `cmsroutes` and `formcomponents`) must name a key registered with a
content store (`AdminHandlerContentTypeValidator` over `IContentTypeRegistry`), and every `[ContentRelation]`
target must have both a handler and a content store. A violation throws (subject to `throwOnError`).

The four **registry seeders** (content types, widgets, form components, page types) are one mechanism:
each declares its registrations (`RegistrationSyncItem<T>`: key, how to build a row, how to sync the
code-owned columns) and `CmsRegistrationSync.EnsureRegistrationsSynced` hands them to
`RegistrationSynchronizer` (Data, `Services/Registrations`). A declared key with no row gets a new
(published) row; a declared key with rows gets its **code-owned** columns set on every version row in place
(no new version, so an admin's pending draft is never published by a boot) and its admin-edited columns
left alone; a row the code no longer declares is logged as an orphan and never deleted. Code-owned columns:
content types `ClrTypeName`; widgets `SupportsList`, `ConfigurationTypeName` + `PropertyDefinitionsJson`; page types `ConfigurationTypeName` +
`PropertyDefinitionsJson`; form components `DataTypeNamesJson`, `EditorTypeAlias`, `IsDefaultForType`,
`ViewComponentName`. The content type seeder reads `IContentTypeRegistry` (the DI descriptors, no assembly
scan), starts each registration's names from the descriptor, else the type's admin handler, else the CLR
type name, and warns about `ContentNodes` whose key no registration covers. The code-based route seeder
only inserts. The JSON
content seeder (`EnsureJsonContentSeeded`) is the exception: it re-applies an item
when its content hash changes, so it is the one place where shipped content *updates* the database.
See [Area 15](15-content-seeding.md).

Each method takes `bool throwOnError = true`. Migrations honour it directly; the seeders log and
continue by default.

> There is no page seeder. The CMS's own pages (Home at `/`, the `/wadmin` Dashboard, and the users, roles and logs
> admin pages with their widgets) are ordinary JSON seed content, each in a seed file embedded in the module it belongs
> to. A new CMS page is a new entry in such a file, never a new seeder. See [Area 15](15-content-seeding.md) §11.

---

## 5. Provisioning: Lock, Retry and Migrations

**One host at a time.** Steps 1 to 11 of the sequence above run under one database-wide lock (`IProvisioningLock`), so
hosts that start together don't migrate or seed twice: the others wait, then find the work done. On PostgreSQL
(`PostgresProvisioningLock`) it is a session advisory lock on an open connection of its own, which the server releases if
the process dies. A connection pooler in transaction mode (PgBouncer) does not keep a session; point the CMS at the server
directly. A host that skips both migrations and the default site (§6) takes no lock.

**A database that is still starting.** Taking the lock retries up to 10 times with exponential backoff (starting at 3s,
capping at 30s) while a `SocketException` is in the exception chain. A missing database is created.

**A database from before the beta** (one `__EFMigrationsHistory` table with an `InitialCreate` migration, beside the CMS's
tables) stops the boot with a message, whatever `throwOnError` says, and nothing is changed. Use a new, empty database.

**Migrations.** `ApplyCmsPendingMigrations` applies the CMS's contexts in order (kernel, accounts, then the features), then
each context registered with `AddMigrationsContext`. The runner creates a context's history table
(`IHistoryRepository.CreateIfNotExists`) before reading it, so a first boot on an empty database logs no failed history
query. A failed migration stops the boot.

**The key ring.** `ProtectStoredKeys` encrypts the keys that were stored before `DataProtection:Certificates` was set. When there
are tenants and still no certificate, it stops the boot outside Development ([Area 19](19-sites.md#the-key-ring-must-be-encrypted)).

**Tenants with a database of their own.** After the main database, the boot provisions every such tenant that is not
disabled: it creates and migrates the database and copies the tenant's sites and settings into it. One that fails is marked `Unavailable`:
its hosts answer 503, the steps that run per site skip its sites, and the host starts. The same happens when a per-site step
fails for one of its sites and `throwOnError` is on; only the default tenant's failures stop the boot. An unavailable tenant is
tried again every `Tenancy:ReconcileInterval` (5 minutes), at the next start of a host, or at once by
`set_tenant_state(id, "Active")` or a new connection string. When it succeeds, its sites are prepared with steps 3 to 11
(`SitePreparer`), and so is a site created while the host runs. So a boot step that runs per site can also run later, for some sites
only; one that runs with `CmsBootStepScope.NoSite` runs at boot only.

---

## 6. Environment Variable Overrides

| Variable | Effect |
|----------|--------|
| `WEBWAYCMS_SKIP_MIGRATIONS=true` | Skip migration application entirely (read-only replicas, integration tests) |
| `WEBWAYCMS_SKIP_ROLESEED=true` | Skip role creation and admin user seeding |
| `WEBWAYCMS_SKIP_DEFAULTCONTENTTYPES=true` | Skip syncing content type registrations from `IContentTypeRegistry` |
| `WEBWAYCMS_SKIP_DEFAULTWIDGETS=true` | Skip seeding widget registrations from `[ContentZoneComponent]` |
| `WEBWAYCMS_SKIP_DEFAULTPAGECONTROLLERS=true` | Skip seeding page-type registrations from `[PageController]` |
| `WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS=true` | Skip seeding form component registrations from `[CMSFormComponent]` |
| `WEBWAYCMS_SKIP_CODEBASEDROUTES=true` | Skip seeding routes from `[CmsRoute]` |
| `WEBWAYCMS_SKIP_DEFAULTSITE=true` | Skip creating and syncing the sites (hosts with no database, e.g. tests) |
| `WEBWAYCMS_SKIP_CONTENTSEED=true` | Skip JSON content seeding, including the CMS's own pages |

To make a host prepare nothing at all, set `Tenancy:Provision=false` instead of all of them.

All comparisons are case-insensitive. These variables are read at startup, not cached.

A ninth variable applies to the EF design-time tooling rather than the running app:
`WEBWAYCMS_DESIGNTIME_CONNECTION` overrides the connection string the design-time context factories use when
scaffolding migrations.

### Assemblies each seeder scans

Each seeder scans its CMS core assemblies, then the host's entry assembly, then any assemblies
registered via `cms.AddApplicationAssembly` (`CmsAssemblyCatalog`; by the host and by every module), distinct and
null-free:

| Seeder | Assemblies |
|---|---|
| Content type registrations | none: `IContentTypeRegistry` (every `AddContentStore`/`AddContentType` call) |
| Widget registrations | `WebWayCMS.Presentation`, entry assembly, `CmsAssemblyCatalog` |
| Page-controller registrations | `WebWayCMS.Core`, entry assembly, `CmsAssemblyCatalog` |
| Code-based routes | `WebWayCMS.Core`, `WebWayCMS.Presentation`, entry assembly, `CmsAssemblyCatalog` |
| Form component registrations | `WebWayCMS.Presentation`, `WebWayCMS.Core`, entry assembly, `CmsAssemblyCatalog` (skipped by `WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS`) |
| JSON content seeding | entry assembly + `CmsAssemblyCatalog` + `CmsContentSeedCatalog` (embedded `*.contentseed.json` resources), plus the configured disk directory and `AddContentSeedFile` paths (admin mode only; skipped by `WEBWAYCMS_SKIP_CONTENTSEED`) |

---

## 7. Serilog Configuration

`builder.Host.UseCmsSerilog()` configures Serilog via `SerilogExtensions.UseCmsSerilog`:

```csharp
loggerConfig
    .ReadFrom.Configuration(context.Configuration)  // Serilog overrides from appsettings.json
    .ReadFrom.Services(services)                     // Enrichers and sinks from DI (the Logging module's database sink)
    .Enrich.FromLogContext();

// Defaults (overridable via config)
loggerConfig.MinimumLevel.Override("Microsoft", LogEventLevel.Information);
loggerConfig.MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning);
loggerConfig.WriteTo.Console();

// File sink only outside containers
if (!runningInContainer)
    loggerConfig.WriteTo.File("Logs/log-.txt", rollingInterval: RollingInterval.Day);
```

Container detection: `DOTNET_RUNNING_IN_CONTAINER == "true"` (set automatically by the .NET Docker
base image). In containers, stdout logging is preferred and file sinks are skipped.

The CMS reads configuration **first** (`ReadFrom.Configuration`), then applies its own defaults on
top: `MinimumLevel.Override("Microsoft", Information)` and `WriteTo.Console()`. So config-supplied
sinks are **additive** (a host that also configures a console sink gets two), and the Microsoft-level
override wins over config rather than losing to it. Use `Serilog:` keys in `appsettings.json` to
change the minimum level or add sinks.

### Database logging

With the `WebWayCMS.Logging` package, log events are also written to the database (table `LogEntries`), in both deployment
modes, so the admin host and rendering-only hosts log into one place (each row carries its `MachineName`). A tenant's entries
are in the tenant's own database ([Area 19 §10](19-sites.md#logs)). Without the package a
host logs to the console and the file only. Nothing in the pipeline depends on
Serilog or on the database provider:

```
Serilog ──► SerilogLogEntrySink ──► ILogEntryQueue ──► LogEntryFlushService ──► ILogEntryStore ──► LogEntries
(adapter: LogEvent → CmsLogEntry)   (level filter,     (batches every              (EfLogEntryStore,
                                     bounded buffer)    FlushInterval)              portable EF)
```

- **`CmsLogEntry`** is the framework-neutral record: time, `LogLevel` (the
  `Microsoft.Extensions.Logging` scale), rendered message (strings unquoted, like the console's `{Message:lj}`),
  template, exception text, category, request path, trace id, machine name and the remaining properties as strings.
- **`SerilogLogEntrySink`** is the only Serilog-aware piece. The module registers it as an `ILogEventSink`, which
  `UseCmsSerilog` picks up through `ReadFrom.Services`. Replacing Serilog means writing another adapter that
  feeds `ILogEntryQueue` (e.g. a `Microsoft.Extensions.Logging` `ILoggerProvider`).
- **`LogEntryQueue`** applies `DatabaseLogging:MinimumLevel` and holds at most `QueueLimit` entries; more are dropped
  (never blocks the logging call). Entries logged before the host starts (startup, migrations) wait in it and are
  written once the flush service runs, after the migrations created the table.
- **`LogEntryFlushService`** writes the queue every `FlushInterval`, `BatchSize` entries per write, each write in its
  own scope and inside **`LogWriteScope`**: anything logged on that flow (EF Core's own command or error logs) is
  refused by the adapter and the queue, so a log write never produces another one. A failed write drops its batch
  and is reported once per failure streak on stderr (not through the logger); logging never fails the app. On
  shutdown the queue is drained.
- **`ILogEntryStore`** (`WriteAsync`, `ListAsync(LogEntryQuery)`, `GetAsync(id)`) is the storage seam;
  `EfLogEntryStore` uses only portable LINQ (no provider functions or column types). It also decides which database an entry is
  written to and read from, by the entry's `TenantId`. A host keeps logs elsewhere by registering its own `ILogEntryStore`
  (the default is `TryAdd`).
- **Reading:** the MCP `list_logs` / `get_log` tools and the seeded `/wadmin/logs` page (Log Viewer widget), both
  through `ILogEntryStore`, for who holds `logs.view`. A system Admin sees every entry the current tenant's site can show;
  anyone else only those logged for the current site.
- **Retention:** the `DataRetention:Logs` rule deletes rows older than 30 days by default ([GDPR guide](../gdpr-guide.md)).

Config section `DatabaseLogging` (`DatabaseLoggingOptions`, `ValidateOnStart`):

| Key | Default | Description |
|---|---|---|
| `DatabaseLogging:Enabled` | `true` | Write log events to the store. When false, nothing is queued or written (the viewer still reads older rows). |
| `DatabaseLogging:MinimumLevel` | `Warning` | Lowest level written (`Trace` … `Critical`). Serilog's own minimum level and overrides apply first, so a level below them never arrives. |
| `DatabaseLogging:BatchSize` | `100` | Most entries per write (1–10 000). |
| `DatabaseLogging:FlushInterval` | `00:00:02` | Time between writes (100 ms – 1 min). |
| `DatabaseLogging:QueueLimit` | `10000` | Most entries waiting to be written; more are dropped and counted (1 – 1 000 000). |

Request logging is separate from the logger configuration: `CmsMiddlewarePipeline` calls
`UseSerilogRequestLogging()` only when a `DiagnosticContext` is present in DI — which is registered
by `UseCmsSerilog()` (or any `AddSerilog` setup). A host that stays on the default MS logging
providers therefore gets no summary line, and no startup crash. The `Microsoft.AspNetCore` →
`Warning` override above silences ASP.NET Core's own "Request starting"/"Request finished" pair so
that a Serilog-configured host emits exactly one summary line per request (see §8).

---

## 8. Middleware Pipeline Order

The middleware, in both modes:

```
UseForwardedHeaders()          — must be first; rewrites Request.Scheme/IP from proxy headers
UseHsts()                      — adds Strict-Transport-Security header
UseHttpsRedirection()          — redirect HTTP → HTTPS
UseSerilogRequestLogging()     — (conditional) one summary line per request, only when the host has
                                  configured Serilog (UseCmsSerilog()/AddSerilog); otherwise skipped
SiteHostMiddleware             — 404 for a host name no site declares (Sites:UnknownHost=NotFound) and for the admin paths on a
                                 Public host name; health checks always answer (see Area 19)
                               — custom security headers middleware:
                                   X-Content-Type-Options: nosniff
                                   X-Frame-Options: DENY (SAMEORIGIN under /_preview)
                                   Referrer-Policy: strict-origin-when-cross-origin
                                   Permissions-Policy: geolocation=(), microphone=(), camera=()
                                   Content-Security-Policy (see below)
UseStaticFiles()               — serve wwwroot and _content files by their plain names (the fallback for
                                 files not in the build-time manifest; fingerprinted URLs are not on disk
                                 and fall through to MapStaticAssets)
pipeline steps: Authentication — UseAuthentication(), added by Accounts: populate HttpContext.User BEFORE UseRouting: the route transformer
                                 resolves the draft-vs-published read context from the user's role
                                 + the /_preview draft-read mark during endpoint matching (inside UseRouting)
pipeline steps: BeforeRouting  — AdminCultureMiddleware, added by Admin, reads the selected-culture cookie for
                                 /wadmin, /api and /Identity; validates it against the site's cultures and,
                                 on /wadmin and /api, sets CmsRequestCulture and the write variant before routing
UseOutputCache()               — (conditional on Caching:Enabled) anonymous public output cache
UseRouting()                   — match routes
UseRequestLocalization()       — after routing, so CmsRouteCultureProvider can read the culture the route
                                 transformer recorded (public views) or the admin selected culture (UI culture only,
                                 formatting invariant); it also registers those cultures with the framework's
                                 SupportedCultures/SupportedUICultures so the middleware applies them
pipeline steps: AfterRouting   — UseRateLimiter(), added by Accounts: per-IP throttling on the Identity auth endpoints
UseAuthorization()
```

The documented host template (`docs/getting-started.md`) installs `UseDeveloperExceptionPage` /
`UseExceptionHandler` **before** `app.UseWebWayCms()`, so unhandled exceptions are swallowed above the
request-logging middleware — the summary line reports a bare `500`, and the stack trace comes from
ASP.NET Core's own error logging, not from Serilog's request log.

The CSP header name and value are computed **once at startup** from `IOptions<CspOptions>` via
`CspPolicyBuilder.HeaderName` / `CspPolicyBuilder.Build`, then written on every response. An empty
built value (i.e. `Csp:Enabled = false`) means no header is emitted. See [Area 13](13-security.md).

Both modes run this one pipeline (`CmsMiddlewarePipeline`). What differs between hosts is which pipeline steps were
registered (`IWebWayCmsBuilder.AddPipelineStep`). `MapCmsEndpoints` then maps:

```
MapCmsHealthChecks()           — /healthz/live + /healthz/ready (unless HealthChecks:Enabled = false)
MapStaticAssets()              — build-time static assets, fingerprinted (only when the manifest exists)
MapRazorPages().WithStaticAssets()   — Identity UI pages
MapControllers().WithStaticAssets()  — attribute-routed controllers (incl. all /wadmin routes)
MapDynamicControllerRoute<CMSRouteTransformer>("{**slug}")  — database-backed CMS routing
pipeline steps: Endpoints      — MapPasskeyEndpoints() (passkey minimal-API endpoints), MapWebWayCmsMcp() (admin mode only)
```

**Static assets are fingerprinted at build time.** `MapStaticAssets()` reads the host's
`{ApplicationName}.staticwebassets.endpoints.json` (written by the SDK on build and publish; it covers the host's
`wwwroot` and every referenced RCL's `_content/**`) and maps each asset at a content-hashed URL
(`admin.{hash}.css`). It sends `Cache-Control: max-age=31536000, immutable`, an ETag, and on publish a
precompressed gzip/brotli variant by `Accept-Encoding`; in Development the SDK's dev handler serves `no-cache`.
`WithStaticAssets()` puts the asset collection on the Razor Page and controller endpoints, so a `<link>`/`<script>`
`~/…` URL with `asp-append-version="true"` renders as the fingerprinted name. CMS pages on the dynamic route get it
too. A new build of a changed file gets a new URL, so a browser never serves a stale admin script or stylesheet. A host
without the manifest (e.g. a test host) skips `MapStaticAssets`/`WithStaticAssets` (`MapStaticAssets` throws on
a missing manifest; a startup log line records it) and `asp-append-version` falls back to a runtime `?v=` hash.

Order matters: attribute-routed controllers are mapped **before** the dynamic catch-all, so
`AdminContentController`'s `wadmin/{contentType}` out-ranks it. If `CMSRouteTransformer` returns
`null!`, the request is a 404. There is no conventional `{controller}/{action}` route: page controllers
(no attribute routes) are reachable only through the CMS route table, so a page controller can never be
requested directly around the transformer's published, visibility and preview checks. Keeping these
registrations inside the CMS makes the package self-contained — the Web project only calls
`UseWebWayCms()`.

---

## 9. Minimal `Program.cs` Template

```csharp
var builder = WebApplication.CreateBuilder(args);

// Web-project-specific service registrations go here, before AddWebWayCms:
// services.AddScoped<MyService>();
MapTypes(builder.Services);

builder.Services.AddWebWayCms(builder.Configuration);  // CMS DI (admin + rendering)

builder.Host.UseCmsSerilog();                          // Serilog

var mvc = builder.Services.AddControllersWithViews();
if (builder.Environment.IsDevelopment())
    mvc.AddRazorRuntimeCompilation();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseStatusCodePagesWithReExecute("/Error/{0}");
}

app.UseWebWayCms();  // Migrations, seeding, middleware, route mapping

// Web-project-specific route mappings (optional) go here. The CMS dynamic route
// and the conventional fallback route are already registered inside UseWebWayCms().

app.Run();
```

Do not call `AddControllersWithViews` before `AddWebWayCms` — the CMS extension also calls it and
merges the application parts.

A working version of this file is in the
[WebWayCMS.TestHost](https://github.com/MrSpicer/WebWayCMS.TestHost) repo (`Program.cs`).
