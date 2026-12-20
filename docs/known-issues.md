# Known Issues

Open defects and accepted limitations in WebWayCMS, by severity.

## High

**A tenant with a database of its own does not work yet.** Use several sites in the default tenant instead
([Area 19](architecture/19-sites.md)); those are not affected. T1 to T5 each stop such a tenant on their own.

| # | Issue | Location |
|---|-------|----------|
| T1 | Provisioning fails: the `CatalogTenant` migration's `UPDATE` reads `"Tenants"`, a table only the catalog database has. The statement fails to parse, so its `to_regclass` check never runs. The migration can't be edited once released: decide how to repair it before 0.0.7 ships | `WebWayCMS.Data/Migrations/Kernel/20261219173527_CatalogTenant.cs` |
| T2 | Mirroring fails: `TenantMirror` queries `CacheGenerationDTO` through a `CatalogDbContext`, which does not map it. `create_site` in that tenant then reports an error after it has stored the site | `TenantMirror.cs` |
| T3 | With such a tenant in the catalog, the host hangs or overflows the stack at its next start: the Data Protection key ring is read through `CmsDbContext`, which follows the current tenant, whose connection string needs the key ring. It belongs in `CatalogDbContext` | `CmsDataProtectionRegistration.cs` |
| T4 | Provisioning a tenant again (every boot) fails with a concurrency exception and marks it Unavailable: host names and cultures are cleared and added again under keys that are already set | `TenantMirror.cs`, `TenantProvisioner.cs` |
| T5 | `update_tenant` without a new connection string encrypts the stored one a second time, so a rename makes the tenant unreachable at the next start | `TenantToolset.UpdateTenant`, `TenantService.UpdateAsync` |
| T6 | One broken tenant stops the whole host. Provisioning isolates the failure, but the mirroring in `EnsureSitesAsync` and the boot steps of `ForEachSite` still run for the sites of an Unavailable or Disabled tenant, and throw. An Unavailable tenant is not tried again at boot | `SiteService.cs`, `CmsSiteBoot.cs`, `TenantProvisioner.cs` |
| T7 | `delete_site` looks for content in the database of the *request's* tenant, so a site of another tenant is deleted although it has content, which stays behind in the tenant's database | `SiteService.DeleteAsync` |
| T8 | `Tenancy:Provision=false` is never read, and an isolated host (`Tenancy:Mode=Isolated`) migrates and seeds: it creates the user tables in the tenant's database and adds the sites of its own seed files | `TenancyOptions`, `CmsHostSetup.UseCms` |

## Medium

| # | Issue | Location |
|---|-------|----------|
| T9 | Another host shows a publish in a non-default tenant only when its cache entry expires (up to 10 minutes): `CacheGenerationMonitor` polls the default tenant's stamp only | `CacheGenerationMonitor.cs` |
| T10 | Changes to sites, host names, cultures and settings do not advance the cache generation, since `CatalogDbContext` has no interceptor. Other hosts follow after 60 seconds, cached pages after up to 10 minutes | `CatalogDbContext` registration |
| T11 | `set_site_hostnames` and `update_site` do not refresh a non-default tenant's mirror, a deleted site is never removed from it, and nothing reconciles it periodically | `SiteService.EnsureSitesAsync`, `TenantMirror.cs` |
| T12 | A default page layout can't be set for a site of a non-default tenant: the catalog's `Sites` row references a node that is in the tenant's database | `SiteService.SetDefaultPageLayoutAsync` |
| T13 | A changed tenant connection string is neither provisioned nor picked up until a restart: `TenantConnectionResolver.Invalidate` is never called | `TenantService.UpdateAsync` |
| T14 | The readiness check covers the default tenant's content database only: no tenant databases and no pending migrations | `CmsDbContext` health check registration |
| T15 | Settings that can't be read (a database error) silently fall back to the host's configuration | `SiteSettings.Rows` |
| T16 | Every request, static files included, queries `SiteSettings` once, for the CSP header | CSP middleware, `SiteSettings` |
| T17 | An API token can be limited to sites in code only (`SetSitesAsync`): the token pages and MCP offer no way to choose them | `WebWayCMS.Mcp` token pages |
| T18 | No test uses a second tenant. The TestHost has one tenant, and the tenant classes are excluded from coverage (`TenantProvisioner`, `TenantMirror`, `TenantDataProtection`, `IsolatedSiteRegistry`), so a green build says nothing about T1 to T13 | `WebWayCMS.TestHost`, `tests/` |

## Low

| # | Issue | Location |
|---|-------|----------|
| T19 | The Users list and its role filter also show a role the user holds on another site (from the Identity membership). The user's own screen, and access, use the grants | `UserAdminService.ListAsync`, `RolesByUserAsync` |
| T20 | There is no limit on database connections per tenant, and a tenant has no `Provisioning` state, so an interrupted creation is not resumed | `WebWayCMS.Data/Data/Services/Tenancy` |
| T21 | Tenants, scoped settings, isolated hosts and the MCP catalog tools are documented only in the release notes; areas 11, 12, 14, 15, 18 and 19 and the README's comparison still describe one tenant | `docs/`, `README.md` |
| L9 | CSP `style-src 'unsafe-inline'`. Accepted: CKEditor sets style attributes at runtime, which nonces cannot cover, and every stored rich-text value is sanitized server-side | `CspPolicyBuilder.cs:24` |
