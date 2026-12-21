# Area 24: Permissions

**Namespaces:**
- `WebWayCMS.Data.Models` — `PermissionRuleDTO`, `PermissionEffect`, `PermissionRuleScope`, `PermissionTargetKind`,
  `PermissionItemCoverage`
- `WebWayCMS.Data.Services.Permissions` — `IPermissionService` / `PermissionService`, `PermissionRuleSet`, `PermissionRequest`,
  `PermissionSubject`, `PermissionDecision`, `IPermissionRuleService` / `PermissionRuleService`, `PermissionDefinition`,
  `PermissionKind`, `PermissionDefaultRule`, `ContentPermissions`, `KernelPermissions`, `PermissionHolders`
- `WebWayCMS.Services.Permissions` — `IPermissionCatalogue` / `PermissionCatalogue`, `PermissionTarget`
- `WebWayCMS` — `CmsPermissionBuilderExtensions` (`AddPermission`, `AddDefaultPermissionRule`)

**Depends on:** Data (the catalog and content contexts, `TenantMirror`), Core (the content type and write handler
registries), ContentZones and Routing (the widget and page type registries)
**Consumed by:** Accounts (role rename and delete), every module that declares permissions

---

## 1. Overview

Admins give roles permissions with **rules**. A rule allows or denies one permission to one role, on a target, in a scope,
under optional conditions. Every content write is checked against them (§5). Reads, the admin's own screens and named
permissions still follow the role checks of [Area 8](08-identity-auth.md).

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

The admin host's boot step "Default permission rules" (`PermissionDefaultsSeeder`) stores each default once, as a system
rule, and records its key in `PermissionDefaultsApplied` (main database). A default with a ledger row is never added again,
so one an admin changed or deleted stays as they left it; a new default (a module added later) is stored at the next boot.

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

## 4. Deciding

`IPermissionService` (scoped, both modes) answers a `PermissionRequest` (a permission, plus what is known: the content type,
the item and its parents, a field, a widget or page type, the variant, the version state, the item's creator) with a
`PermissionDecision`: allowed or not, why, and the rule that decided. `CheckManyAsync` answers many requests from one read
of the rules. It checks the current actor; `CheckAsync(subject, …)` checks someone else.

- **The system** (seeder, scheduler, registrations) is always allowed and reads no rules.
- **A system Admin** (the `wwc:system_admin` claim) is never checked. Admins of a tenant or site get `*` from the default
  rules and can be restricted.
- **The subject** is the principal's roles on the current site (the role claims [Area 8](08-identity-auth.md) sets per
  request). A visitor holds only `Everyone`; a signed-in user also `Signed-in users`.

`PermissionRuleSet.Evaluate` decides:

1. **The most specific target with an applying rule decides:** the field (`{type}/{field}`), the item, its parents nearest
   first, the content type or the widget or page type, then everything. An item rule's coverage says whether it counts for
   the item, for its descendants, or both.
2. On that target, **site beats tenant beats system**; then **a role beats Signed-in users beats Everyone**; then **Deny
   beats Allow**. A rule for `*` counts as a rule for the permission. Equal rules: the oldest.
3. A rule applies only when its holder, scope and conditions match: own content (the item's creator), culture, segment,
   version state. A rule whose condition fails is skipped, and a wider target may decide.
4. **No rule:** viewing published content is allowed, everything else is denied.

**Rules are read per request.** The service reads the current tenant's `PermissionRules` (role rules mirrored there, plus
its item rules) through the data cache (`IContentReadCache`, key `permissions:rules`), which keys by tenant and
generation. Any rule change moves that generation (item rules through the public change detector, role rules through the
catalog stamp), so it applies at once on every host. Inside an open transaction the rules are read from the database.

## 5. Writes

`PermissionLifecycleGuard` is the admin's authorization guard ([Area 20](20-content-lifecycle.md#4-guards)). It allows the
system, and asks every other actor's rules for the content permissions of the action, on the item:

| Action | Needs |
|---|---|
| Save | create (a new item) or edit |
| Publish, Unpublish, Delete | themselves |
| Restore a version | restore |
| Delete version, Delete variant | delete |
| Move, Reorder | move (a reorder: on the children of the parent) |
| Create variant | create |
| Page-history Revert | restore and publish |
| Discard unpublished changes | edit and publish |

The request carries the item's creator, its current draft's state in the variant, and its containment parents nearest first
(`IContentAncestry`: a zone item's zone, the zone's page or container item, a page's parent page, an article's list), plus the
page or layout a zone item belongs to. A create's creator is the actor.

**Cascades.** The gate asks the guard again for each nested write of a user's action on another item, and one refusal
refuses and rolls back the whole action ([Area 20](20-content-lifecycle.md#3-runs-one-check-per-user-action)).

**Fields.** `IContentFieldGuard` (`ContentFieldGuard`) compares the old and new value of each form field of the type
(`PermissionCatalogue.Fields`, read by name from a form, a stored row, or its version) and asks `content.edit` on each changed
field. A refusal names the fields: "You are not allowed to change Title, Answer." It is asked by the write handler before a
save (the current draft's form, or a new item's empty form, against the posted one) and a restore (the current draft against
the restored version), and by the page-history revert for the page or layout and each zone item it rewrites. So the admin,
MCP and the history screens share it. The system is never checked.
