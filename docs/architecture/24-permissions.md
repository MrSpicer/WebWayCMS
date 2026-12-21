# Area 24: Permissions

**Namespaces:**
- `WebWayCMS.Data.Models` — `PermissionRuleDTO`, `PermissionEffect`, `PermissionRuleScope`, `PermissionTargetKind`,
  `PermissionItemCoverage`
- `WebWayCMS.Data.Services.Permissions` — `IPermissionRuleService` / `PermissionRuleService`, `PermissionDefinition`,
  `PermissionKind`, `PermissionDefaultRule`, `ContentPermissions`, `KernelPermissions`, `PermissionHolders`
- `WebWayCMS.Services.Permissions` — `IPermissionCatalogue` / `PermissionCatalogue`, `PermissionTarget`
- `WebWayCMS` — `CmsPermissionBuilderExtensions` (`AddPermission`, `AddDefaultPermissionRule`)

**Depends on:** Data (the catalog and content contexts, `TenantMirror`), Core (the content type and write handler
registries), ContentZones and Routing (the widget and page type registries)
**Consumed by:** Accounts (role rename and delete), every module that declares permissions

---

## 1. Overview

Admins give roles permissions with **rules**. A rule allows or denies one permission to one role, on a target, in a scope,
under optional conditions. The rules are stored and listed here. **Nothing checks them yet**: writes are still decided by
`RoleLifecycleGuard` and the role checks of [Area 8](08-identity-auth.md).

## 2. The catalogue

`IPermissionCatalogue` (scoped, both modes) lists what a rule can name.

**Permissions** have a stored key. Never change one.

| Kind | Keys | Declared by |
|---|---|---|
| Content actions (`ContentPermissions`) | `content.view`, `.create`, `.edit`, `.delete`, `.publish`, `.unpublish`, `.restore`, `.move`, `.submit`, `.approve`, `.reject`, `.approve-own` | the kernel |
| Named | `settings.manage` (kernel), `users.manage` and `roles.manage` (Accounts), `admin.use` (Admin), `mcp.use` (Mcp), `logs.view` (Logging) | each module, with `cms.AddPermission(key, displayName, module)` |

A rule may also name `*`, every permission. Two declarations of one key (case-insensitive) stop the startup, and so does a
module declaring a content action.

**Targets** (`GetTargetsAsync`): everything; each content type, followed by its fields (the visible `[FormProperty]` and
`[ContentRelation]` properties of its form, keyed `{contentType}/{field}` in camelCase); each widget; each page type. Items
are not listed: an item rule names any node.

**Default rules** (`PermissionDefaultRule`, declared with `cms.AddDefaultPermissionRule`) are system-wide role rules that
installations start with: Admin gets `*`; Editor gets view, create, edit, publish, unpublish, restore, move and submit, and
`admin.use`. A default rule naming a permission nothing declares stops the startup.

## 3. Rules

One kernel table, `PermissionRules`, in the main database and in every tenant database:

| Column | Meaning |
|---|---|
| `RoleName` | The role, by name, or a reserved holder: `Everyone` or `Signed-in users` (`PermissionHolders`). No role may take those names |
| `Permission` | A permission key, or `*` |
| `Effect` | `Allow` or `Deny` |
| `Scope`, `ScopeId` | `System` (no id), `Tenant` or `Site` |
| `TargetKind`, `TargetKey` | `Everything` or `Item` (no key); `ContentType`, `Field`, `Widget`, `PageType` (their key) |
| `NodeId`, `Coverage` | An item rule's node, and whether it covers the item, its descendants, or both |
| `OwnContentOnly`, `Culture`, `Segment`, `VersionState` | Conditions; null or false means any |

**Where a rule is kept.** A role rule (no node) is kept in the main database and copied by `TenantMirror` to each tenant
database it applies to (system rules, the tenant's own, its sites'), so an isolated host can read them. An item rule is kept in
the database of its item. A change of a role rule moves the catalog stamp ([Area 18](18-caching.md)).

**`IPermissionRuleService`** (scoped):
- `ListRoleRulesAsync`, `ListItemRulesAsync(nodeId)`;
- `AddAsync(rule)` checks the rule (`PermissionRuleService.Validate`) and refuses one that is not well formed; `RemoveAsync(id)`;
- `RenameRoleAsync(old, new)` and `DeleteRoleAsync(role)` change the role's rules in the main database and in every tenant
  database. `UserAdminService` calls them when a role is renamed or deleted. A tenant database that can't be reached is
  named in the answer; its copy of the role rules follows at its next mirror, its item rules do not.
