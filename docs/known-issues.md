# Known Issues

Open defects and accepted limitations in WebWayCMS, by severity.

## High

T8 concerns only an installation that has a tenant with a database of its own.

| # | Issue | Location |
|---|-------|----------|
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
| T18 | The second tenant is tested on one path only: boot, its content on both hosts, rename and provisioning again (`tenants.write.spec.ts`). The Playwright suite has no tenant that fails and no isolated host, and `TenantProvisioner`, `TenantDataProtection` and `IsolatedSiteRegistry` are excluded from coverage | `WebWayCMS.TestHost/e2e`, `tests/` |

## Low

| # | Issue | Location |
|---|-------|----------|
| T19 | The Users list and its role filter also show a role the user holds on another site (from the Identity membership). The user's own screen, and access, use the grants | `UserAdminService.ListAsync`, `RolesByUserAsync` |
| T20 | There is no limit on database connections per tenant, and a tenant has no `Provisioning` state, so an interrupted creation is not resumed | `WebWayCMS.Data/Data/Services/Tenancy` |
| T21 | Tenants, scoped settings, isolated hosts and the MCP catalog tools are documented only in the release notes; areas 11, 12, 14, 15, 18 and 19 and the README's comparison still describe one tenant | `docs/`, `README.md` |
| T22 | A site created over MCP, or of a tenant that was not active at boot, has no pages, not even Home, until the next start: seeding runs at boot only | `SiteToolset.CreateSite` |
| T23 | Provisioning a new tenant logs EF errors (no database yet, no migration history table yet) although it succeeds: unlike the boot's own migrations, it does not create the history tables first | `TenantProvisioner.cs` |
| T24 | The check that a new language is not already the first segment of a route reads the routes of the request's tenant, so a collision in another tenant's site is not found | `SiteService.RouteFirstSegmentsAsync` |
| L9 | CSP `style-src 'unsafe-inline'`. Accepted: CKEditor sets style attributes at runtime, which nonces cannot cover, and every stored rich-text value is sanitized server-side | `CspPolicyBuilder.cs:24` |
