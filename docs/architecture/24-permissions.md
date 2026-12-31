# Area 24: Permissions

**Namespaces:**
- `WebWayCMS.Data.Models` — `PermissionRuleDTO`, `PermissionEffect`, `PermissionRuleScope`, `PermissionTargetKind`,
  `PermissionItemCoverage`
- `WebWayCMS.Data.Services.Permissions` — `IPermissionService` / `PermissionService`, `PermissionRuleSet`, `PermissionRequest`,
  `PermissionSubject`, `PermissionDecision`, `IPermissionRuleService` / `PermissionRuleService`, `PermissionDefinition`,
  `PermissionKind`, `PermissionDefaultRule`, `ContentPermissions`, `KernelPermissions`, `PermissionHolders`,
  `IItemPermissions` / `ItemPermissions`, `PermissionEvaluator`, `IContentPermissionFilters` / `ContentPermissionFilters`,
  `ContentPermissionFilter`, `ContentPermissionGrant`, `IAccessChangeHandler`, `AccessChangeEvent`, `AccessChange`,
  `AccessChangeKind`, `IAccessChangeRecorder` / `AccessChangeRecorder` (§13)
- `WebWayCMS.Services.Permissions` — `IPermissionCatalogue` / `PermissionCatalogue`, `PermissionTarget`,
  `RequirePermissionAttribute`, `PermissionPolicyProvider`, `PermissionRequirement`, `PermissionAuthorizationHandler`,
  `IContentFieldAccess` / `ContentFieldAccess`, `ContentFormFieldAccess`, `IContentComponentDescriber`, `ContentComponent`,
  `ComponentSettings`
- `WebWayCMS.Models.ContentZone` — `ZoneItemComponentDescriber`; `WebWayCMS.Models.Page` — `PageComponentDescriber`
- `WebWayCMS` — `CmsPermissionBuilderExtensions` (`AddPermission`, `AddDefaultPermissionRule`)

**Depends on:** Data (the catalog and content contexts, `TenantMirror`), Core (the content type and write handler
registries), ContentZones and Routing (the widget and page type registries)
**Consumed by:** Accounts (role rename and delete; `WebWayCMS.Accounts.Permissions` — `IPermissionRuleAdmin` /
`PermissionRuleAdmin` and its records, §11, `PermissionSeedBlockHandler`, §12), UserManagement (the role matrix, the rule MCP
tools), Admin (the item rules screen), Mcp (token limits), every module that declares or checks permissions; access change
handlers (§13)

---

## 1. Overview

Admins give roles permissions with **rules**. A rule allows or denies one permission to one role, on a target, in a scope,
under optional conditions. Every content write is checked against them (§5), and so is every screen, tool and preview (§6),
and the admin and MCP show only the content a user may view (§7): no code checks a role by name.

## 2. The catalogue

`IPermissionCatalogue` (scoped, both modes) lists what a rule can name.

**Permissions** have a stored key. Never change one.

| Kind | Keys | Declared by |
|---|---|---|
| Content actions (`ContentPermissions`) | `content.view`, `.create`, `.edit`, `.delete`, `.publish`, `.unpublish`, `.restore`, `.move`, `.submit`, `.approve`, `.reject`, `.approve-own`, `.restore-deleted`, `.purge`, `.redact` | the kernel |
| Named | `settings.manage`, `admin.use` and `recyclebin.empty` (kernel), `users.manage`, `users.export`, `users.purge` and `roles.manage` (Accounts), `mcp.use` (Mcp), `api.use` (ContentApi), `logs.view` (Logging) | the kernel (`KernelPermissions`); each module, with `cms.AddPermission(key, displayName, module)` |

A rule may also name `*`, every permission. Two declarations of one key (case-insensitive) stop the startup, and so does a
module declaring a content action.

**Targets** (`GetTargetsAsync`): everything; each content type, followed by its fields (the visible `[FormProperty]` and
`[ContentRelation]` properties of its form, keyed `{contentType}/{field}` in camelCase); each widget and each page type,
followed by its settings (the fields of its configuration type, keyed `{widget}/{setting}`, §8). Items are not listed: an item
rule names any node.

**Default rules** (`PermissionDefaultRule`, declared with `cms.AddDefaultPermissionRule`) are system-wide role rules that
installations start with: Admin gets `*`; Editor gets view, create, edit, publish, unpublish, restore, move, submit and restore-deleted, and
`admin.use`, and is denied every content permission on the registry types (`KernelPermissions.RegistryContentTypes`: content
types, widgets, page types, form components, CMS routes), so an Editor neither sees nor changes them until an admin allows it. A default rule naming a permission nothing declares stops the startup.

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
  named in the answer, which the Roles screen and the MCP role tools show after "Role renamed" or "Role deleted"
  (`UserAdminResult.Warning`; the role itself is changed); its copy of the role rules follows at its next mirror, its item rules do not.

## 4. Deciding

`IPermissionService` (scoped, both modes) answers a `PermissionRequest` (a permission, plus what is known: the content type,
the item and its parents, a field, a widget or page type, the variant, the version state, the item's creator) with a
`PermissionDecision`: allowed or not, why, and the rule that decided. `CheckManyAsync` answers many requests from one read
of the rules. It checks the current actor; `CheckAsync(subject, …)` checks someone else. `EvaluatorAsync` gives the current
actor's subject, rules, tenant and site as one `PermissionEvaluator`, for code that decides many requests in memory (§7).

- **The system** (seeder, scheduler, registrations) is always allowed and reads no rules.
- **A system Admin** (the `wwc:system_admin` claim) is never checked. Admins of a tenant or site get `*` from the default
  rules and can be restricted.
- **A limited API token** (the `wwc:token_permissions` claim, §12) is refused every permission outside its list first
  (`PermissionDecisionReason.TokenLimit`), before any rule and even for a system Admin; inside the list the user's rules
  decide.
- **The subject** is the principal's roles on the current site (the role claims [Area 8](08-identity-auth.md) sets per
  request). A visitor holds only `Everyone`; a signed-in user also `Signed-in users`.

`PermissionRuleSet.Evaluate` decides:

1. **The most specific target with an applying rule decides:** the field (`{type}/{field}`, or `{component}/{setting}` for
   a setting of the item's widget or page type), the item, its parents nearest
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
catalog stamp), so it applies at once on every host. A request builds the rule set once and reuses it while the tenant's
generation stays the same (a read from the cache deserializes every rule). Inside an open transaction the rules are read
from the database.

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
| Submit, Approve, Reject | themselves; approving one's own change also approve-own (§10) |
| Restore a recycle bin entry | restore-deleted |
| Redact personal data | redact |
| Purge a recycle bin entry | purge, or `recyclebin.empty`, or being the creator of every content item in the entry (zones and zone items count as their page's; a translation's entry checks its item) |

The request carries the item's creator, its current draft's state in the variant (and, for the guard, the draft's author), and
its containment parents nearest first
(`IContentAncestry`: a zone item's zone, the zone's page or container item, a page's parent page, an article's list), plus the
page or layout a zone item belongs to. A create's creator is the actor; a new item's parents are the one it is put under
(`ContentOperation.ParentNodeId`) and that one's own, so a rule on a page, list, zone or container widget says who may add items there.

**A new parent.** Putting an existing item under another parent (a move, another parent on its form, a widget dragged to another
zone, a restore from the recycle bin under another parent) also needs Create under that parent. The operation then has both `NodeId` and `ParentNodeId`.
Reordering under the same parent needs only Move. An item placed under several parents at once is asked about each.

**Cascades.** The gate asks the guard again for each nested write of a user's action on another item, and one refusal
refuses and rolls back the whole action ([Area 20](20-content-lifecycle.md#3-runs-one-check-per-user-action)). Publishing a
page needs Publish on each widget that goes live with it; deleting it needs Delete on its widgets and child pages; a
page-history revert or a discard needs its own permissions on each widget it changes. Zones and page route items follow
their page's rights, so a role needs no rule for them. Unpublishing needs Unpublish on the page only: a translation's
widgets go down with it unchecked.

**A widget change on an approved page** also saves a new page draft, which re-opens the page's review. That draft needs no
Edit on the page: the widget write is what is checked.

**Fields.** `IContentFieldGuard` (`ContentFieldGuard`) compares the old and new value of each form field of the type
(`PermissionCatalogue.Fields`, read by name from a form, a stored row, or its version) and asks `content.edit` on each changed
field. A refusal names the fields: "You are not allowed to change Title, Answer." It is asked by the write handler before a
save (the current draft's form, or a new item's empty form, against the posted one) and a restore (the current draft against
the restored version), and by the page-history revert for the page or layout and each zone item it rewrites. So the admin,
MCP and the history screens share it. It also compares the settings of the item's component (§8). The system is never
checked.

## 6. Screens, tools and previews

| What | Needs |
|---|---|
| Every admin controller and `/wadmin` page (`GenericAdminPageController`), the zone editor and its API, media, editing presence, page layout preview | `admin.use` |
| User management (`AdminUserManagementController`, the Users widget, the user MCP tools), every user's API tokens (`/wadmin/apitokens`) | `users.manage` |
| Exporting a user's personal data (the user screen's "Export data" action, MCP `export_user_data`) | `users.manage`, and `users.export` on every site the user's data spans |
| Purging a user (the user screen, MCP `purge_user`) | `users.purge` on every site the user's data spans (a system Admin holds it everywhere) |
| The User Roles widget, its role matrix and its create, rename and delete posts (`AdminUserManagementController` `roles/*`), the role MCP tools | `roles.manage` |
| An item's permission rules (`/wadmin/{type}/permissions/{id}` and its `/grid`), its row-menu and page-header links, the zone editor's Permissions tab and zone cog | `roles.manage`, and `content.view` on the item (404 otherwise) |
| The Log Viewer widget, `list_logs`/`get_log` | `logs.view` |
| The MCP endpoint | `mcp.use` |
| The management API (`/api/content`), by token and by cookie | `api.use` |
| The account's own API tokens page and its menu link | the permission of any use of tokens (`ApiTokenUse`): `mcp.use`, `api.use` |
| The Dashboard widgets, MCP `list_active_editors` | `admin.use` |
| MCP `describe_content_type` | `content.view` or `content.create` on the type, as for the caller's own item |
| MCP `list_registry`, `get_registry_properties` | the widgets or page types the caller may view or use (`IContentFieldAccess.KnownComponentsAsync`); another registry: `content.view` on its type |
| The media picker's list and MCP `list_media` | shows the files the user is served (§9) |
| A draft preview (`/_preview/{node}`) | `content.view` on that page or layout's draft |
| Page history: its screens, its preview frame, its MCP tools | `content.restore` on the page or layout |
| "New …" on a children panel, in the reference picker, a list's page header or empty state | a create of the target type (on a children panel: under that parent), asked of the lifecycle gate (`ContentCreateAccess`) |
| The admin's create form | a create of the type: 403 |
| An item's edit form, version history and historical version; `get_content`, `get_content_state`, `list_versions`, `get_version` and their child tools | `content.view` on the item (a version: on its item, in its state): 404, as if it did not exist. A container widget's history leaves out the nested widgets the user may not view |
| The zone editors (`/wadmin/contentzones/page/{id}`, `layout/{id}`, `zone-edit/{id}`) | `content.view` on the page or page layout (a zone follows it): 404 |
| A type that is not content (CMS routes, form components): its list, form and picker lists; `list_content`, `get_content` | `content.view` on the type: 403 |
| A list row's Publish/Unpublish toggle and its Delete; a version history's Restore and Delete | that permission on the item (`AdminRowRights`); the action is still checked when posted |

The ways to check: `[RequirePermission(key)]` on a controller, action or Razor page (a signed-in user holding the
permission on the request's site; `PermissionPolicyProvider` builds the policy `wwc.permission:{key}` and
`PermissionAuthorizationHandler` asks `IPermissionService`); `WidgetViewComponent.IsAllowedAsync(key)` in a widget;
`IItemPermissions.AllowsAsync(user, permission, nodeId)` for one existing item in the selected language and segment (its type,
creator, state, parents and component looked up, false for an unknown item; `AllowsVersionAsync` asks with the version's own
language, segment, state and component); `McpToolHelpers.RequirePermissionAsync`/`RequireOnItemAsync` in a tool. A host without the
permission rules refuses all of them.

`NoHardCodedRoleChecksTests` (Host tests) fails on `IsInRole`, `[Authorize(Roles = …)]` or `RequireRole` anywhere in a CMS
package. A host's own code may check what it likes.

## 7. Reads

**Lists.** `IContentPermissionFilters` (scoped, both modes) narrows what a user's reads list and count to the items they may
view. It filters only inside `Use()`, which the admin opens for a signed-in user's GET and HEAD requests
(`ContentReadFilterMiddleware`) and MCP for each read-only tool (`McpReadToolFilter`); a write, its cascades and anything else
(the seeder, the scheduler) see every item. The public site's reads are checked another way (§9). Inside a gated action (`ContentLifecycle.IsRunning`) nothing is
filtered either.

`ContentStore` applies the filter to its lists, pages, chains and counts (`GetCurrentDraftsPageAsync`, `GetAllCurrentDraftsAsync`,
`FindCurrentDraftsAsync`, `CountCurrentDraftsByAsync`, …), so the admin's lists, pickers, children panels and MCP's
`list_content` show only what the user may view, and their totals count only that. A read of one item by id is not filtered:
the screens and tools that show one item check it (§6). The recycle bin's list (`IRecycleBinService.ListAsync`, the admin page
and MCP `list_deleted_content`) shows an entry when the user may restore it or purge it (restore-deleted or purge on its item,
by `ForAsync`, or they created it), and every entry to a holder of `recyclebin.empty`.

**Zones.** The zone service's items (`GetItemsAsync`) are narrowed inside `Use()` too, each decided with its widget
(`VisibleAsync`, as on the public site), so the zone editor, a draft preview and MCP's zone reads leave out a widget the user
may not view, and the Unplaced panel its nested zones. The editor does not say that one is hidden. A hidden widget is never
moved by accident: a reorder keeps the place of every item it does not name, and a move's position counts only the items the
user may view.

**How a filter is built.** Once per request, type, permission and variant (`ForAsync`), from the rules in memory
(`PermissionEvaluator`): for each version state, whether the user's role rules allow the permission on the type for any item,
for their own items only (the item's creator), or for others' only. That becomes one query predicate on the version's state
and creator (`ContentPermissionFilter`). Item rules can't be decided that way: the items they touch (their node, and its
descendants of the type for a rule that covers them) are described in one batch (`IContentAncestry.DescribeManyAsync`) and
decided exactly, and the predicate lists them as allowed or refused. The items whose widget or page type has a rule for the
permission (§8) are decided the same way, so a rule on a very common component makes a long list. A system admin and the system get no filter. The items a
user's item rules for a permission touch are walked once per request, for every type.

`AllowsAsync(type, permission, nodeId)` decides one item from the same filter (the row buttons), looking up its state and
creator only when they matter; `AllowedAsync(permission, nodeIds)` decides items of any type (editing presence);
`ReadPredicateAsync(types)` gives one predicate over several types (the Dashboard).

**Elsewhere.** Editing presence ([Area 21](21-editing-awareness.md)) records and shows editors only on items the user may view.
The Dashboard's counts and Recent Changes count only them. The admin navbar
(`RouteNavigation` with `AdminRoutes`) is not filtered; any other RouteNavigation menu leaves out the routes of a page the user
may not view, and those of the widgets on it (and hidden pages, [Area 9](09-cms-presentation.md#routenavigationviewcomponent)).

**Fields.** `IContentFieldAccess.ForFormAsync(type, nodeId, formType)` (Core, scoped) asks `content.view` and `content.edit`
on each field of a form (`PermissionCatalogue.Fields`) for the item, or for a new item as the user's own. A field the user may
not view is not rendered (the admin's edit and create forms) and is emptied in what MCP's read tools return; when the admin
form is posted, its stored value is put back, so the save keeps it. A field they may view but not edit is rendered locked, and
the save's field guard (§5) refuses a change to it. The form of an old version follows the same rules, and shows the current
value of a locked field: its old value would be refused as a change.

## 8. Components

A zone item's component is its widget, a page's is its page type. Their rights are the content actions on the component as
a target (a `Widget` or `PageType` rule):

| Right | Permission | Where it is asked |
|---|---|---|
| Use (add the widget, create a page of the type, switch an item to it) | `content.create` | the guard; the zone editor's widget list and the page form's page type list show only the components the user may use (`IContentFieldAccess.UsableComponentsAsync`), plus a page's current one |
| Configure | `content.edit` | the guard, on the item's component |
| Delete | `content.delete` | the guard, on each page of the type or widget a delete takes along (removing a widget from a zone is an edit) |
| View | `content.view` | every read, on the public site (§9), in the admin and in MCP (§6, §7): a page of the type, or a widget, the user may not view is left out of lists and zones, and is 404 by id |

Removing a widget saves an inactive version, so it needs Edit. Adding, removing, moving and reordering in a zone are the
create, edit and move of zone items under their page or layout (§5).

**The guard** (`PermissionLifecycleGuard`) asks every check of an action with the item's component: the one its current draft
has, else the one the write names (`ContentOperation.ComponentKey`, set by the zone service and by a write handler that
overrides `ComponentKeyOf`, such as the page handler). A save that gives the item another component also needs Create on
the new one. A reorder names none.

**Settings.** Each component's settings are fields too, keyed by the component (`Hero/heading`). A rule on one is asked with
the component (`PermissionRequest.ComponentKind`/`ComponentKey`), never as a field of the item's type. `IContentComponentDescriber`
(one per type with components: `ZoneItemComponentDescriber`, `PageComponentDescriber`) gives an item's component, its
settings JSON (relation settings included) and the settings type; `ComponentSettings` compares, keeps and strips settings
by name.

- **Writes.** The field guard compares the settings when the component is unchanged, against the settings type's defaults
  when it is new or another one (a new item with the rules of the parents its version is placed in), and refuses a changed setting the user may not edit. The admin's page and zone item forms,
  the zone editor's writes (`/api/contentzones/items`, 403 `{ error }`) and MCP are all checked.
- **Reads.** `ForSettingsAsync(type, nodeId, componentKey)` says which settings the user may not view or edit. A component's
  settings form (`/wadmin/{widgets|pages}/registry/{name}/form?itemId=`, or `?zoneId=` for a new widget:
  `ForNewItemSettingsAsync`) leaves the hidden ones out and locks the read-only
  ones; the zone editor's item read and the page form's stored settings never carry a hidden one (`HideSettingsAsync`), nor do
  MCP's read tools. On a save the hidden settings keep their stored values (`KeepHiddenSettingsAsync`).

## 9. The public site

**Reads.** `PublicContentReadMiddleware` (Kernel, both modes) opens `IContentPermissionFilters.UsePublic()` for every request
but the admin's (`AdminPathOptions`: `/wadmin`, `/Identity`, `/api`, MCP, …); the draft preview is checked too. Inside it,
what the content store reads in the read context (`GetAsync`, `GetAllAsync`, `GetBySlugAsync`, `FindAsync`, `FindRelatedAsync`)
and the zone service's items (`GetItemsAsync`) are narrowed to what the visitor may view (`VisibleAsync`). The shared data cache
keeps every item: the check runs after it, per request. Each item is decided with its own version's state, culture and segment,
its creator, its containment parents when an item rule may reach it, and its component (`IComponentContent`: a page's page
type, a zone item's widget), so a rule on a page type or a widget hides its pages or widgets. With no rule, a published item is
public (§4). The system, a system Admin and a gated action see everything.

The output cache stores only anonymous responses, and every anonymous visitor gets the same answer (the `Everyone` rules), so
the public site stays cacheable; a rule change moves the generation, which evicts it (§4).

**A page the visitor may not view** is not found. The route transformer marks the request (`CMSRouteTransformer.RefusedPageItemKey`,
from `WasRefused`), and the middleware asks an anonymous visitor to sign in instead (a challenge of the default scheme, the
login page with a return URL) when the host has one; a signed-in visitor gets the 404.

**Media** ([Area 16](16-media-and-images.md)). `/media/{hash}` asks `IMediaAccess` (Media) before it answers, a 304 included.
A file no image item uses (no live image's current draft or published version carries it: an orphan, a file only a rich-text
field embeds) is public. A file images use is served when the visitor may view at least one of those images; it is cached
publicly (`public, max-age=31536000, immutable`) when an anonymous visitor may view one (`AnyVisibleToEveryoneAsync`), and is
`private, no-store` otherwise. A browser or CDN may still hold a copy of a file that was public before a rule restricted it.

## 10. Review

A draft can go through review before it is published. The review actions change the **current draft's state in place**
(`IContentStore.ReviewAsync`, like a publish, no new version), each through the gate as its own action
([Area 20](20-content-lifecycle.md#2-actions-and-operations)) and recorded as its own change kind (`Submitted`, `Approved`,
`Rejected`):

| Action | From | To |
|---|---|---|
| Submit | Draft | InReview |
| Approve | Draft or InReview | Approved |
| Reject | InReview or Approved | Draft, the optional reason added to the draft's change note ("… — Rejected: reason") |

Any save starts a new Draft version, so an edit after a submit or an approval is reviewed again; a superseded version keeps
the state it had. A draft in review or approved is still the item's unpublished draft: publishing, scheduling, the variant
summaries and MCP's `hasDraft` treat it like a Draft (`ContentVersionStates.IsPending`).

**Who.** Submit, Approve and Reject need `content.submit`, `content.approve` and `content.reject` on the item. Approving a
draft whose author (the version's `CreatedBy`, `ContentItemFacts.Author`) is the actor also needs `content.approve-own`. By
default the Editor may submit; only Admin (`*`) may approve or reject.

**Types that need approval.** The site setting `Review:ApprovalTypes` (a comma-separated list of content type keys, e.g.
`pages,articles`; set with MCP `set_site_setting`) names the types whose items are published only from an **approved** draft
(`IContentReviewPolicy`). For them the guard refuses a publish of a Draft or InReview draft, and of an item not saved yet,
with "This draft must be approved before it is published.", whatever the rules say; a system Admin may publish anyway. The
refusal covers the admin, MCP and a scheduled publish (which keeps retrying until the draft is approved). Other types may
still be reviewed, but nothing waits on it.

**Widgets.** A widget edit on a page or page layout whose type needs approval reopens the page's review: the zone service
asks `IContentDraftOpener` (`ContentDraftOpener`, through the type's write handler, `OpenDraftForReviewAsync`) before it
records the page's history entry. A page whose current draft is in review, approved or live gets a new Draft (a copy, noted
with the widget change); a page already in Draft is left as it is.

**Screens.** For a type that needs approval, or a draft already in review, the edit form (`_UpsertPublishActions`, from
`ContentReviewActions`) offers each review action the gate would allow: **Save and Submit** (`submitAction=submit`),
**Approve**, and **Reject** with an optional reason (`POST /wadmin/{type}/review/{nodeId}`, `reviewAction` =
submit/approve/reject), and hides **Save and Publish** unless the user may publish the new Draft a save starts (a system Admin). A publish refused for want of
approval is a flash, not a 403. List rows and the version history show **In review** and **Approved** (`IContentReviewLookup`,
one query per request). The Dashboard's **Awaiting Review** widget lists the drafts in review the user may approve, longest
waiting first. MCP's `review_content` takes the same actions ([Area 12](12-mcp-server.md)). The open editors are told of a
submit, approval or rejection ([Area 21](21-editing-awareness.md)); none of them makes an open form stale.

## 11. Permission screens

Rules are edited on two screens and in the zone editor, all through **`IPermissionRuleAdmin`** (`PermissionRuleAdmin`, Accounts), which checks every
change before it saves it. MCP's rule tools use the same service.

**The role matrix** (`/wadmin/roles?role={name}`, the User Roles widget; `_RolePermissions`). Each role row on the Roles page links
to it, and so do **Signed-in users** and **Everyone**. It has five tabs (`PermissionMatrixTab`):

| Tab | Rows | Columns |
|---|---|---|
| Content types | Everything, then each content type | the content actions (`ContentPermissions.Definitions`) |
| Widgets | each widget | View, Use (create), Configure (edit), Delete |
| Page types | each page type | View, Use (create), Configure (edit), Delete |
| Fields | each content type's fields, grouped by type | View, Edit |
| Named permissions | each named permission, grouped by module | one cell |

A row is added for any target or named permission that one of the role's rules names but the catalogue does not list (a
registry type that is not content, a removed module), so every rule shows somewhere. A cell is the rule for that permission on
that target at the chosen **scope**: Allow, Deny or Inherit (no rule). Beside it, in grey, is what the role gets without the
cell's rule, from wider targets and from scopes no narrower than the chosen one. The scope selector offers **Site** (the
default), **Tenant** (for an Admin of the whole tenant) and **Global** (for a system Admin); the default rules are Global.
**Save changes** posts only the cells that changed (`POST /wadmin/usermanagement/roles/permissions`, `cells` and `was`, each
`permission|kind|key|effect`). Rules with a condition (own content only, a language, a segment, a version state) cannot be a
cell: they are listed below the grid, where one can be added or removed (`roles/rules/add`, `roles/rules/remove`).

**An item's rules** (`/wadmin/{type}/permissions/{id}`, `AdminContentPermissionsController`, linked from the row menu and the
edit page header for a user holding `roles.manage`). It lists the rules set on the item, adds one (role, permission, Allow or
Deny, coverage: this item only, this item and the items below, only the items below, and the optional conditions: own content only, language, segment, version
state) and removes one.

**In the zone editor** (`/wadmin/{type}/permissions/{id}/grid`, the same controller; `_ItemPermissionGrid`). The widget settings
dialog (cog) has a **Permissions** tab, and each zone a cog of its own, with the item's rules as a grid: a row per role, then
Signed-in users and Everyone; the columns (`ItemPermissionColumns`) All permissions, View, Edit, Move and reorder, Publish, Restore a
version, and for a zone or a widget that holds zones **Add widgets** (`content.create`). A cell (Inherit, Allow, Deny) is the role's
unconditional Site rule on the item and everything inside it; the grey result is what the role gets without it (View: of published
content). A zone's columns are asked for the widgets in it, since the zone itself is never checked. The item's other rules
(conditions, another coverage or scope, other permissions) are counted, with a link to the full screen. **Save permissions** posts the
changed cells (`SetItemCellsAsync`); each is checked and refused on its own. Rules are not versioned: a change is live at once, not
with the page's publish.

**Who may change what.** Every change needs `roles.manage` and a role that exists. Then:

- An **Allow**, or removing a **Deny**, needs the user to hold that permission on that target themselves (an item rule: on the
  item; Everything: on every content type, widget and page type; `*`: every permission in the catalogue). Otherwise "You can't
  grant '{0}' there: you don't hold it yourself."
- A rule that **widens a role the user has** (Everyone and Signed-in users count) needs a system Admin: "You can't widen the
  rights of '{0}': it applies to you."
- Adding a Deny or removing an Allow needs only `roles.manage`.
- A **Global** rule needs a system Admin; a **Tenant** rule an Admin of the whole tenant (`ISiteGrantService.IsTenantAdminAsync`);
  a Site rule is on the current site.

**Copy.** "Copy as…" on a role creates a new role with the rules of the original that the user may grant (`roles/copy`), and no
members. A rule on an item the user may not view is left out. The flash says how many rules were left out.

**Explain.** Both screens explain a decision: for a role or a user (by email), a permission and a target (an item, on the item
screen), it shows Allowed or Denied and the rule that decided it, with its target, its scope and whether it was set on a parent
item (`ExplainAsync`, `PermissionExplanation`). A user who can't sign in is reported as such. The explanation is that of
`IPermissionService`, so it matches what the CMS enforces.

## 12. Tokens, MCP and seeding

**A token can be limited to permissions** (`ApiTokens.Permissions`, Accounts). Its user picks, on the API tokens page, **Full
access** (null: the user's rights), **Read only** (`content.view`) or a list from the catalogue. The token's principal carries
`wwc:token_permissions` (the list, plus the permission of every `ApiTokenUse`), and `PermissionSubject.Limit` makes every check ask both: the user's rules
and the token's list (§4). A limited token is never an Admin: `PermissionSubject.HasAllRights` is false, so the system-Admin
bypass, `ISiteGrantService`'s Admin checks (which guard the catalogue tools: sites, tenants, settings) and the review bypass
(§10) all treat it as a user. A token cannot widen its own list: there is no MCP tool for tokens.

**MCP rule tools** (UserManagement, `PermissionToolset`), each needing `roles.manage` and going through `IPermissionRuleAdmin`
(§11), so they refuse what the screens refuse:

| Tool | Does |
|---|---|
| `list_permissions` | The catalogue: permissions (key, name, kind, module) and targets (kind, key, name, group) |
| `list_permission_rules(role?, nodeId?)` | A role's rules (and its rules on items the caller may view), or an item's rules |
| `set_permission_rule(role, permission, effect, target?, targetKey?, nodeId?, coverage?, scope?, ownContentOnly?, culture?, segment?, versionState?)` | Sets a rule: one that says the same but for its effect is replaced, keeping its id (`IPermissionRuleAdmin.SetRuleAsync`) |
| `remove_permission_rule(ruleId, nodeId?)` | Removes a rule (`nodeId` for an item rule) |
| `explain_permission(permission, role? / userEmail?, target?, targetKey?, nodeId?)` | The decision and the rule that made it, as on the screens |

**Seeded rules.** A content seed document's `permissions` block seeds rules, each like a seed item: applied again only when
its JSON changes, so an admin's change stays until then. The format and its ledgers are in
[Area 15 §12](15-content-seeding.md#12-other-top-level-blocks-icontentseedblockhandler).

## 13. Access change events

An add-on (an audit log, for one) learns of every change to who may do what through **`IAccessChangeHandler`** (Data),
registered with `cms.AddAccessChangeHandler<T>()`. The core stores no record of these changes itself.

**What is told.** An `AccessChangeEvent` lists the `AccessChange`s of one action, in order, with the actor's user id (null for
the system: the seeder, a boot step), the API token they called through (MCP), the site and tenant, and the time of the first
change. A change's `Kind`:

| Kind | Raised by | Carries |
|---|---|---|
| `RoleCreated`, `RoleRenamed`, `RoleDeleted` | `UserAdminService` (the Roles screen, MCP role tools, a seeded rule's missing role) | `RoleName`, `NewRoleName` |
| `UserRolesChanged` | an invite with roles and a role change (scope: the site, else the tenant); `SiteGrantService.SetGrantsAsync` (its scope; at the system scope with the user's memberships); a delete, purge, restore or self-delete (scope `System`: every role to none, or back) | `UserId`, `Scope`, `ScopeId`, `RolesBefore`, `RolesAfter` |
| `RuleAdded`, `RuleRemoved`, `RuleChanged` | `PermissionRuleService`: every screen, tool, default rule and seeded rule; a role's rename (each rule changed) or delete (each removed) | `RuleBefore`, `RuleAfter` |
| `TokenCreated`, `TokenRevoked` | `ApiTokenService` and `ApiTokenCredentialSource`, for a token limited to permissions (§12) | `TokenId`, `UserId`, `TokenPermissions` |

`TenantMirror`'s copies of role rules into tenant databases are replication and raise nothing.

**When.** Each service records a change on the scoped **`IAccessChangeRecorder`** (`AccessChangeRecorder`, both modes) only after
committing it. The recorder tells the handlers when its DI scope ends (the request, the MCP tool call or the boot step), so an
action is one event: a matrix save of twenty cells is one event of twenty changes. A rule removed and added again under the
same id in one action (`set_permission_rule`, a changed seeded rule) is one `RuleChanged`. Handlers run in registration order on
a fresh scope in the site of the changes; a handler that throws is logged (Error) and skipped, and never fails the action.
Nothing is stored or retried: a handler that must not lose an event keeps its own outbox.

