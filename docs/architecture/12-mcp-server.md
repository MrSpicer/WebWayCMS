# Area 12: MCP Server

**Namespaces:**
- `WebWayCMS.Mcp` — `McpOptions`/`McpSeedToken`, `McpServiceCollectionExtensions`, `McpApplicationBuilderExtensions`, `McpTokenAuthenticationHandler`, `HttpMcpCaller`, `ContentToolset`, `VersionToolset`, `ChildContentToolset`, `SiteToolset` (package `WebWayCMS.Mcp`)
- `WebWayCMS.Mcp` — `AddMcpToolset<T>()`, `IMcpCaller`, `McpToolHelpers` (package `WebWayCMS.Mcp.Tools`, which a module references to offer tools without the server)
- `WebWayCMS.Mcp` — `MediaToolset`, `PageHistoryToolset`, `LogToolset`, `UserToolset`, `EditingToolset`, each in its feature's package
- `WebWayCMS.Services.ContentOperations` — `IContentOperations`, what the content tools do (package `WebWayCMS.Core`)
- The personal access tokens are the Accounts module's ([Area 8 §11](08-identity-auth.md#11-personal-access-tokens))

**Depends on:** Admin CRUD Framework (`IAdminHandlerRegistry`, `IAdminCrudHandler`), Form Generation Metadata, the official `ModelContextProtocol.AspNetCore` SDK
**Consumed by:** MCP clients (Claude Code, Claude Desktop, any MCP-capable agent)

---

## 1. What It Is

`WebWayCMS.Mcp` exposes the CMS admin feature set — content CRUD, child entities, version history,
and the registries — to AI agents over the Model Context Protocol.

The design point is that **there is no per-type tool code**. The content toolsets are thin calls
to `IContentOperations` ([Area 6 §12](06-admin-crud-framework.md#12-content-operations)), which drives exactly the same
`IAdminCrudHandler` methods the admin UI drives.
Every content type registered today, and every one added later, is covered automatically — including
the rich-text sanitization and the required-field validation that `ContentWriteHandler<T>.SaveUpsertAsync`
performs, since MCP writes go through the same save choke point. A field `describe_content_type`
advertises as `required` is actually enforced on the MCP write path (see [Area 13](13-security.md)),
so `create_content("contentblocks", fields={})` fails with an `errorField`/`errorMessage` instead of
silently storing an empty row. The same choke point runs the relation binder, so a relation field naming a
missing node or the wrong type (e.g. a bogus `articleListId`) comes back as a field error, not a 500.
A `fields` key the type's upsert view model does not have (compared case-insensitively, as binding is) is
refused before anything is saved: the tool fails with "Unknown field 'titel' (did you mean 'title'?)",
so a misspelled field never reports success. Every key `get_content`/`get_child` returns is accepted
back.

Beyond content, each module adds its own toolset with `services.AddMcpToolset<T>()`; the server serves every registered one,
so a tool exists only when its module is installed. A toolset is created per call with the services it needs.

---

## 2. Configuration

Bound from the `"Mcp"` section into `McpOptions`:

| Key | Type | Default | Description |
|---|---|---|---|
| `Mcp:Enabled` | `bool` | `false` | Whether the endpoint is mapped. **Opt-in.** A site can turn it off for itself with the setting of the same name (the endpoint answers 404 there), never on when the host has it off |
| `Mcp:Path` | `string` | `"/mcp"` | Route the server is mapped to |
| `Mcp:SeedTokens` | list of `{ UserEmail, Name, Token }` | empty | Tokens created at startup for development/test stacks (see §3) |
| `Mcp:AllowSeedTokensOutsideDevelopment` | `bool` | `false` | Apply `SeedTokens` outside the Development environment (throwaway Production-mode test stacks only) |

```jsonc
"Mcp": {
  "Enabled": true,
  "Path": "/mcp"
}
```

There is no shared key: every caller uses its own **personal access token** (§3).

---

## 3. Security Model

**Every call acts as a real user.** A caller sends `Authorization: Bearer <token>` with a **personal access
token** its user issued on **Identity → Manage → API tokens** (`ApiTokens.cshtml`, for who holds `mcp.use`; the plaintext is
shown once, with a ready-to-paste `.mcp.json`). The token acts as that user with the user's **current** roles,
so the versions an agent writes carry the user's id in `CreatedBy`, and a role change, lockout or revoke takes
effect on the next call. Who holds `users.manage` sees and revokes every user's tokens at `/wadmin/apitokens`
(`AdminApiTokensController`, navbar **Advanced → API Tokens**).

The tokens belong to the Accounts module, which stores, lists and validates them for every endpoint that takes one
([Area 8 §11](08-identity-auth.md#11-personal-access-tokens)). This module registers what it uses them for:
`new ApiTokenUse("mcp.use", "MCP")`, with the `.mcp.json` shown beside a new token (`McpTokenSetup`).

**A token can be limited to sites** (`ApiTokenSites`): its user picks them on the same page, when creating it or later. The
endpoint answers 403 on a host name of any other site. `/wadmin/apitokens` shows each token's sites,
and an Admin can change them there: a site Admin only adds or takes away sites they administer, and never the last one (no
site means every site). For the same reason only an Admin of every installed site can limit a token that has none. There is no MCP tool for
tokens, on purpose: an agent must not be able to widen the token it was given or make itself another.

**A token can be limited to permissions** (`ApiTokens.Permissions`): **Full access** (the user's rights), **Read only**
(`content.view`) or a list the user picks when creating it. Every check then needs both the user's rights and the token's
list, and a limited token is never an Admin, so the catalogue tools (sites, tenants, settings) refuse it too
([Area 24 §12](24-permissions.md#12-tokens-mcp-and-seeding)). Both token pages show each token's access.

- **Storage.** `ApiTokenService` issues `wwc_` + 32 random bytes (base64url) and stores only the lowercase hex
  SHA-256 (`ApiTokens.TokenHash`, unique) plus a 12-character display `Prefix`; no slow hash is needed for a
  high-entropy secret, and validation is one indexed lookup. A token can expire (`ExpiresUtc`; the Manage page
  offers never/30/90/365 days) and is revoked by stamping `RevokedUtc` (rows are never deleted, so the audit
  trail stays). Names are unique among a user's live tokens; creating a token with an expired token's name
  revokes the expired one to free it, and a concurrent create that loses the race gets the same "already have a
  token named" error, not a 500. The Manage page refuses an expiry that isn't one of its choices and sends the
  new plaintext with `Cache-Control: no-store`. `LastUsedUtc` is written at most once a minute.
  Deleting a user cascades to their tokens.
- **Authentication.** `McpTokenAuthenticationHandler` (scheme `McpToken`; it adds the resource metadata URL to
  `ApiTokenAuthenticationHandler`) validates the token, loads the user
  (refusing a locked-out one) and builds the principal with `IUserClaimsPrincipalFactory<IdentityUser>`, so
  `HttpContentUserContext` finds the `NameIdentifier` claim; a `wwc:token_id` claim names the token, and a limited token's
`wwc:token_permissions` claim its permissions. The scheme
  is **never a default**: only the `/mcp` endpoint's policy names it, so a browser cookie can't authenticate MCP
  (no CSRF surface) and a token can't authenticate the admin UI.
- **Authorization.** The endpoint policy requires the `McpToken` scheme and the named permission `mcp.use` on the
  request's site ([Area 24](24-permissions.md); Admins hold it through their `*` rule). Each write tool then asks the
  content lifecycle gate for its action, the same check `AdminContentController` makes (child tools ask about the
  **child** type); the page-history tools need `content.restore` on the page, the log tools `logs.view`, the user tools
  `users.manage` (role tools `roles.manage`). Without a gate or the permission rules a tool is refused. A refused tool
  call is an `McpException`.
- **Reads** ([Area 24](24-permissions.md) §6–7). Each read-only tool runs inside the read filter (`McpReadToolFilter`, a
  call-tool filter after the authorization filters), so `list_content` and the child lists list and count only the items the
  caller may view. `get_content`, `get_content_state`, `list_versions`, `get_version` and their child tools answer "No …
  found" for an item or version the caller may not view, and empty the form fields they may not view and leave out the
  settings of the item's widget or page type they may not view (§8 there). A type that is not content (CMS routes, form
  components) needs `content.view` on the type.
- **Spec-shaped responses.** The CMS is an MCP/OAuth **resource server** that verifies tokens it issues in the
  admin, not through an OAuth flow (the 2026-07-28 spec / SDK 2.x model, where token issuing is an authorization
  server's job). A missing token gets `401` with `WWW-Authenticate: Bearer resource_metadata="…"`, a bad one adds
  `error="invalid_token"`, and a user without `mcp.use` gets `403` with `error="insufficient_scope"`. The SDK's
  `AddMcp()` serves the RFC 9728 document at `/.well-known/oauth-protected-resource` (resource = the MCP URL,
  `authorization_servers` empty). Replacing the token check with JWT bearer from an external IdP later leaves the
  tools untouched.
- **Failed-attempt throttle.** `ApiTokenFailureThrottle` counts failed token validations per client IP, over every endpoint that takes a token; after 10
  in a minute (fixed window from the first failure) every further **failed** token from that IP gets `429` with
  `Retry-After: 60` until the window ends. The throttle is checked only after a token fails to validate, so valid
  tokens from a blocked address (a shared NAT or proxy egress) still work, and successful calls are never
  counted. The client IP is `RemoteIpAddress`, so behind a remote proxy it depends on the forwarded-headers
  trust settings ([Area 13](13-security.md)).
- **Seed tokens (development).** `Mcp:SeedTokens` entries are upserted at boot for an existing user
  (`McpTokenSeeder`, after the admin user is seeded): only in the Development environment, or when
  `Mcp:AllowSeedTokensOutsideDevelopment` is set (logged as a warning), because the plaintext lives in
  configuration. The TestHost compose uses the opt-in. An entry is matched first by its plaintext (so renaming
  a seed entry renames its token instead of inserting a duplicate hash), then by the newest live token of that
  name; another live token holding the name is revoked, and a plaintext already issued to a different user is
  refused. **A revocation is final:** a plaintext an Admin revoked is never revived by a boot (logged as a
  warning); configure a new token instead.
- **Public URLs.** The `WWW-Authenticate` `resource_metadata` URL, the protected-resource document's `resource`
  and the Manage page's `.mcp.json` snippet are built on the site's admin address (`PublicUrl:AdminBaseUrl`, else its
  `Admin` host name, else the public address; `IPublicUrlBuilder.AbsoluteForAdmin`, [Area 19](19-sites.md)), never the request's `Host` header.
- **Admin mode only.** `MapWebWayCmsMcp()` is a pipeline step registered in admin mode, so a rendering-only host never
  maps it. See [Area 11](11-deployment-modes.md).

A token is still an admin credential: give it an expiry, revoke what you no longer use, and prefer not to
enable MCP on an internet-facing host.

---

## 4. Wiring

**DI** — `AddWebWayCmsMcp(services, configuration)`, called from `AddWebWayCmsAdmin`:
- binds `McpOptions`
- registers the `McpToken` authentication scheme, `AddMcp()` (resource metadata; registered with no display
  name, so Identity does not list it as an external login on the Login/Register pages) and the scoped `IMcpCaller`
  (the request's user, which the toolsets check)
- registers `ContentToolset`, `VersionToolset`, `ChildContentToolset` as **scoped**, so each tool
  call resolves fresh scoped admin handlers
- builds `McpServerTool`s by reflecting over each toolset's `[McpServerTool]` methods and registers
  them via `AddMcpServer().WithHttpTransport(o => o.SessionMode = HttpServerSessionMode.Stateless).WithTools(tools).AddAuthorizationFilters()`

Three SDK options are set deliberately:
- `SessionMode = Stateless` — pinned to match the SDK 2.x default (1.4 defaulted to stateful; 2.0
  flipped it), so a future default-shift can't move it silently. Stateless is the right posture here:
  the toolsets never make server-to-client requests (no sampling/elicitation/roots), and each tool
  call resolving from the per-HTTP-request scope keeps `DbContext` lifetimes short.
- `TransformSchemaNode` declares the free-form `JsonElement` "fields" parameters as `object` in the
  tool schema, so clients send a real JSON object rather than a JSON string
- `ReferenceHandler.IgnoreCycles`, because tool results are EF-backed DTO graphs that contain cycles
  (a content zone's items reference the zone back)

Because `SessionMode` is `Stateless`, the endpoint is **Streamable-HTTP only**: there is no
`Mcp-Session-Id`, and the SSE `/sse` and `/message` routes are not mapped (SDK 2.x defaults
`EnableLegacySse` to `false`). A client must be configured `"type": "http"` (see §6), not
`"type": "sse"`, or it will 404.

A client that sends an `Mcp-Session-Id` header gets `400: Mcp-Session-Id header is not supported in
stateless mode`; reconnecting without the header fixes it.

The tools carry accurate annotation hints for MCP clients: the pure-read tools are `ReadOnly`, the
recoverable writes (`create_*`/`reorder_children`/`move_child`/`restore_*`/`revert_page_to_entry`/`review_content`) are marked non-destructive, and the
overwriting or irreversible `update_*`/`delete_*`/`publish_content`/`unpublish_content` tools keep the
`Destructive` default (with `publish_content` additionally `Idempotent`).

**Pipeline** — `MapWebWayCmsMcp(app)` no-ops when disabled; otherwise `app.MapMcp(options.Path)`
with `RequireAuthorization` on a policy of the `McpToken` scheme + `mcp.use` + the token's sites.

Both extension classes and `McpTokenAuthenticationHandler` are `[ExcludeFromCodeCoverage]` — they are
SDK/transport wiring validated by running the app. The toolset logic (role checks included) and the
caller are unit-tested to the 100% gate.

---

## 5. Tool Surface

**`ContentToolset`** — top-level content and registries:

| Tool | Purpose |
|---|---|
| `list_content_types` | Enumerate the registered `IAdminCrudHandler`s plus every content type registered with a store but without a handler (`hasAdminHandler: false`); each with its `secondaryApiListKeys`, `childTypes` (the types a containment places under it), `isContentType` (false for `cmsroutes`/`formcomponents`) and the published content type registration's `displayName`, `pluralDisplayName`, `description` and `category` |
| `describe_content_type` | Field/metadata description for one type. A `[ContentRelation]` field carries `relation: { kind, target, many, required }` (kind `containment`/`reference`/`owned`); its value is the target's node id, or an array of ids when `many`. Needs `content.view` or `content.create` on the type, at least for the caller's own items |
| `list_content` | List items of a type, one page at a time: `skip` (default 0) and `take` (default 50, max 200) give `{ items: [{ id, title }], total, skip, take }`, newest first (pages add `path`). Paged in the database through `IAdminCrudHandler.GetApiListPageAsync` (`AdminCrudModel`: the store page titled by `PickerTitle`; the interface default pages `GetApiListAsync` in memory) |
| `list_secondary_content` | List a type's additional named list, keyed by one of its `secondaryApiListKeys`; same `skip`/`take` paging and result shape as `list_content` |
| `get_content` | Fetch a single item |
| `create_content` | Create an item |
| `update_content` | Update an item; an optional `culture`/`segment` selects the variant (validated against the site's enabled cultures), and a missing translation starts from the current draft of the first variant of its fallback chain that has one (`fr-ca` → `fr` → default). A future `publicationDate` / `publicationEndDate` (UTC) schedules a publish / unpublish and needs publish rights ([Area 22](22-scheduled-publishing.md)) |
| `delete_content` | Delete an item to the recycle bin (registries and CMS routes: for good), with everything it contains (an article list's articles; a page's whole subtree of child pages with their zones and routes): returns `{ deleted, deletedDescendants }` (zones and zone items are not counted); a delete the relation engine refuses (the item is still referenced) throws with the reason. With a non-default `culture`/`segment` it deletes **only that translation** (the item's other languages are kept; a content zone item is removed in that variant instead). |
| `publish_content` | Publish the current draft of an item (gated on `SupportsPublishing`; refused when its `publicationEndDate` has passed; a draft waiting on a future `publicationDate` is scheduled instead: success with "Scheduled: goes live at …") |
| `unpublish_content` | Unpublish the published version of an item |
| `review_content(contentType, nodeId, action, reason?)` | Review the current draft: `submit` (Draft → InReview), `approve` (→ Approved), `reject` (→ Draft, the reason kept in its change note). Needs that action's permission (approving one's own change also `content.approve-own`). A type listed in the `Review:ApprovalTypes` site setting is published only from an approved draft; `publish_content` says so ([Area 24](24-permissions.md#10-review)) |
| `get_content_state` | Report an item's published/draft/current-version state |
| `list_registry` | The type's registry list, where it exposes one: the widgets or page types the caller may view or use; another registry needs `content.view` on the type |
| `get_registry_properties` | Form property definitions for a registry entry, under the same rights |

**`RecycleBinToolset`** — the recycle bin ([17 §5](17-content-relations.md#recycle-bin)), over `IRecycleBinService`:

| Tool | Purpose |
|---|---|
| `list_deleted_content(contentType?, skip?, take?)` | Entries newest first (default 50, max 200): `entryId`, `nodeId`, type, title, `culture`/`segment` for a translation, when and by whom, `itemCount`; only those the caller may restore or purge (`ReadOnly`) |
| `restore_deleted_content(entryId, newParentId?, toTopLevel?)` | Bring the entry back as unpublished drafts: `{ nodeId, notice }` (the notice names a changed slug). When the parent is gone it throws until `newParentId` or `toTopLevel` is given |
| `purge_deleted_content(entryId)` | Delete the entry for good |
| `empty_recycle_bin()` | Purge every entry of the site; needs `recyclebin.empty`: `{ purged, kept }` |

**`VersionToolset`** — `list_versions` (keyed on `nodeId`), `get_version`, `restore_version` (one-step
DTO-level restore), `delete_version`. `delete_version` and `delete_child_version` return
`deleted: false` when the latest version was asked for, and throw with the reason when the version is
part of a page history entry (delete the entry first).

**`PageHistoryToolset`** — a page's page-set history (an entry after every change to the page or its zone
items and after every publish; see [04 → History in the Zone Editor](04-content-zone-framework.md#8b-history-in-the-zone-editor)).
Every tool needs `content.restore` on the page:

| Tool | Purpose |
|---|---|
| `list_page_history(pageNodeId, skip?, take?)` | Entries, newest first — one per change (kind Draft, with a note) and per publish (kind Published) — with change counts. Paged: `take` default 50, max 200; returns `totalCount`/`hasOlder` (`ReadOnly`) |
| `get_page_history_entry(pageNodeId, entryId, compareWithCurrent=false)` | The entry's items and their change vs. the previous entry; with `compareWithCurrent`, how the current drafts changed since the entry plus the `stateToken` a revert needs (`ReadOnly`) |
| `revert_page_to_entry(pageNodeId, entryId, stateToken)` | Revert the page and every zone item to the entry as drafts (non-destructive; refused when the page changed since the token) — publish with `publish_content("pages", …)` |
| `delete_page_history_entry(pageNodeId, entryId)` | Delete the entry record (its versions are kept) |

**`UserToolset`** — user and role management, everything the Users / User Roles widgets do (see
[08 → User Management](08-identity-auth.md#12-user-management-users--user-roles-widgets)). `users.manage` (role tools:
`roles.manage`), acting as
the token's user. Destructive tools take no password (the token authenticated the call), but the safety rules
still apply: never leave no active Admin, no self-destructive actions. A refusal is an `McpException` with the
reason. Status values are strings (`active`, `unconfirmed`, `locked`, `deleted`).

| Tool | Purpose |
|---|---|
| `list_users(role?, status?, skip?, take?)` | Users by email, with roles, status, pending invite, last login; deleted users only with `status: "deleted"` (`ReadOnly`) |
| `get_user(userId)` | Account, profile, roles and sign-in details (`ReadOnly`) |
| `list_roles` | Roles with member counts (`ReadOnly`) |
| `invite_user(email, roles?, displayName?, firstName?, lastName?)` | Create a passwordless user and email the set-password link |
| `update_user(userId, email?, phoneNumber?, displayName?, firstName?, lastName?)` | Partial update; an empty string clears a phone or name; a new email must be confirmed |
| `set_user_roles(userId, roles)` | Make the user's roles exactly the list |
| `send_password_reset`, `send_confirmation_email`, `resend_invitation`, `confirm_user_email` | Account emails, and confirming by hand |
| `lock_user`, `unlock_user`, `sign_out_user_everywhere`, `reset_user_2fa`, `revoke_user_api_tokens`, `remove_user_passkeys`, `remove_user_external_login` | Account security |
| `delete_user`, `restore_user`, `purge_user` | Soft delete, undo, permanent delete of a soft-deleted user |
| `create_role`, `rename_role`, `delete_role` | Custom roles (built-ins are fixed; a role with members can't be deleted) |
| `list_permissions`, `list_permission_rules`, `set_permission_rule`, `remove_permission_rule`, `explain_permission` | The permission catalogue and rules, as the permission screens edit them (`roles.manage`; [Area 24 §12](24-permissions.md#12-tokens-mcp-and-seeding)) |

**`ChildContentToolset`** — generic over **containment** (a child is ordinary content of its own type,
placed under a parent by a `[ContentRelation(Kind = Containment)]`; there is no child-handler contract):

| Tool | Arguments | Purpose |
|---|---|---|
| `list_children` | `parentType`, `parentKey`, `childType`, `relation?` | The parent's children as `{ id, title, state, ordinal }` (current drafts, by position) |
| `create_child` | `parentType`, `parentKey`, `childType`, `fields`, `relation?` | `create_content` on the child type with its containment set to the parent (the argument wins over `fields`) |
| `reorder_children` | `parentType`, `parentKey`, `childType`, `orderedIds`, `relation?` | Ordered containments only; every child once |
| `move_child` | `parentType`, `targetParentKey`, `childType`, `childId`, `position?`, `expectedVersionNumber?`, `relation?` | Re-parent (a new draft), at `position` for an ordered containment; refused with the stale message when the child changed since `expectedVersionNumber` |
| `get_child`, `update_child`, `delete_child` | `childType`, `id` (+ `fields`, optional `culture`/`segment`) | The child type's ordinary handler operations. `update_child` starts a missing translation from its first fallback's draft; `delete_child` with a non-default culture deletes only that translation (a zone item is removed in that variant; `delete_variant` deletes its translation). |
| `list_child_versions`, `get_child_version`, `restore_child_version`, `delete_child_version` | `childType`, `nodeId` / `versionId` (+ `expectedVersionNumber?` on restore) | The child type's version history |

`parentKey`/`targetParentKey` are node ids. `relation` (the child's relation field name, case-insensitive) is
needed only when the child type has several containments to the parent type; otherwise the one containment
is used, and an unrelated pair is refused. Examples: `articlelists` + `articles`, `pages` + `pages`
(child pages), `contentzones` + `contentzoneitems` (a zone's items).

Zone items (`contentzoneitems`, `ContentZoneItemModel`): `create_child`/`update_child` results carry the item's
`nodeId`. `update_child` merges over the stored item, whose `expectedVersionNumber` is its current version; an
agent that passes the version it read gets `StaleVersionMessage` instead of overwriting a newer edit, and an
update never moves the item (use `move_child`). In `componentPropertiesJson` a widget relation field
(`get_registry_properties` marks it `inheritable: true`) may be bound to "inherit from parent" instead of an id:
`"{Field}@inherit": { "type": "<content type>", "relation": "<relation>" | null, "item": "<id>" (optional, a single
field's pick among the targets) }`. A malformed binding (not a
relation field, an unknown type, a relation the type doesn't have) comes back as the usual field error on
`ComponentPropertiesJson` ([widget docs](../widget-system.md#widget-context-and-inherited-fields)). `update_child` and `restore_child_version` on a container (e.g. a
Layout) whose view changes move its nested widgets into the new view's zones, like the zone editor (see
[04 → Changing a container's view](04-content-zone-framework.md#changing-a-containers-view)).
`list_child_versions` on a container returns its combined timeline: its versions plus every nested widget's,
newest first, each row with its `nodeId` and `widgetLabel` (`isCombined: true`). `restore_child_version` is the
same one-step restore as the admin history page (`IAdminCrudHandler.RestoreVersionAsync(versionId, expected)`):
the widget, configuration, settings, active state, zone and position come back, refused (a failed save result)
when the old zone no longer exists on the page; an unknown version throws. `move_child` moves a zone item only
between zones of one page (never into its own nested zones; `position` default last). `delete_child` on a zone
item **removes** it (an inactive version, in the requested variant when a culture/segment is given), so a restore or
page revert brings it back.

`reorder_children` and `move_child` surface a handler failure as a thrown `McpException` carrying the
handler's message, never as a bare `false` result.

Child writes on zone items follow the zone draft rule: in a zone that belongs to a page they
create **drafts** that go live only when the page is published (`publish_content("pages", nodeId)`
publishes the page and every pending zone item under it; `publish_content("pagelayouts", nodeId)` does the same
for a page layout's zones). Every zone belongs to a page, a page layout or a container item.

The `publish_*`/`unpublish_*`/`restore_*` tools act as the token's user and need what the admin would need for that
action (§3), so an agent can publish what its user may publish. The tool annotations reflect the same line: the read tools (`list_*`/`get_*`/`describe_content_type`/
`get_content_state`) are flagged `ReadOnly`; `create_*`/`reorder_children`/`move_child`/`restore_*` are flagged
non-destructive; and `update_*`, `delete_*`, `publish_content`, and `unpublish_content` keep the
`Destructive` default, with `publish_content` additionally `Idempotent`.

**`LogToolset`** — the application log the CMS keeps in its `ILogEntryStore` (what `/wadmin/logs` shows; see
[07 → Database logging](07-cms-bootstrap.md#database-logging)). `logs.view`, read-only. Only levels at or above
`DatabaseLogging:MinimumLevel` (Warning by default) are stored. On a tenant's site they read the tenant's own database too, where an
entry's id is negative; the default site does not show a tenant's entries ([Area 19](19-sites.md#logs)).

| Tool | Purpose |
|---|---|
| `list_logs(minLevel?, fromUtc?, toUtc?, text?, category?, skip?, take?)` | Entries newest first: time, level, message, template, category, request path, trace id, host, and the exception cut to 4 KB (`exceptionTruncated`). `text` matches message, exception and category; `category` only the category; times are ISO 8601 (no offset = UTC). Paged: `take` default 50, max 200; returns `total` (`ReadOnly`) |
| `get_log(id)` | One entry with its whole exception and every property (`ReadOnly`) |

**`EditingToolset`** — concurrent editing awareness ([Area 21](21-editing-awareness.md)). Read-only.
An agent's own writes need nothing: the change feed records them (`via: Mcp`), and the open editors show "… via MCP".

| Tool | Purpose |
|---|---|
| `list_active_editors(nodeId?)` | The admin editor screens open right now: user, name, content type, item, its page or layout, screen (`Form`, `PageZones`, `LayoutZones`, `Zone`), started and last seen. With `nodeId`, only those on that item or in its page's zone tree, and only on items the caller may view. Needs `admin.use`. Empty when `EditingAwareness:Enabled` is false (`ReadOnly`) |

**`SiteToolset`** — the sites ([Area 19](19-sites.md)). Everyone lists the sites they have a grant on; every change needs a
system Admin.
Every tool works on the site of the host name the endpoint is called on, and the endpoint is 404 on a `Public` host name.

| Tool | Purpose |
|---|---|
| `list_sites()` | The default site first: id, name, `isDefault`, `isCurrent` (the site every other tool reads and writes), host names, primary first, and what each serves (`ReadOnly`) |
| `create_site(name, hostnames?, cultures?, tenantId?, hostnameKinds?)` | A new site, with its registrations, Home and Dashboard. In a tenant that is not active it gets them once the tenant is |
| `update_site(siteId, name?, hostnames?, cultures?, hostnameKinds?)` | Change what is given, keep the rest |
| `set_site_hostnames(siteId, hostnames, hostnameKinds?)` | Replace the host names, the first one primary |
| `list_themes()` | The installed themes with name, title, supported sides, and the visible sites using each as public or admin theme (`ReadOnly`) |
| `set_site_themes(siteId, publicTheme?, adminTheme?)` | Set a site's public/admin theme. Omitted keeps the current value; an empty string clears it; a system Admin only; `CatalogOperation("set_site_themes")` guards are asked. See [25-themes](25-themes.md) |
| `set_default_site(siteId)` | Change the default site |
| `delete_site(siteId, deleteContent?)` | Delete a site. Refused while it has content, which every site has (its seeded pages), unless `deleteContent` is true: then all of it goes, history included, and can't be brought back. Refused when the tenant's database can't be read |

**`hostnameKinds`** has one kind per host name, in the same order (`SiteHostnameKinds`). Without it, a name that stays keeps
its kind. A new name serves the admin only while no name in the installation is limited to `Public` or `Admin`; after that
it starts as `Public`. So changing the names never opens the admin on a public one.

**`TenantToolset`** — tenants with a database of their own ([Area 19](19-sites.md#10-tenants)). System Admins only.

| Tool | Purpose |
|---|---|
| `list_tenants()` | Id, name, `isDefault` and state (`ReadOnly`) |
| `create_tenant(name, connectionString)` | Creates and prepares the database at once, and answers with the state it ended in: `Unavailable` when the database failed. Refused while the key ring is not encrypted (outside Development) |
| `update_tenant(id, name?, connectionString?)` | A new connection string is provisioned at once, unless the tenant is disabled. No data is copied from the old database |
| `set_tenant_state(id, state)` | `Active` provisions it again; `Unavailable`; `Disabled` |

A connection string is never returned.

The other catalog tools: `SiteGrantToolset` (`list_site_grants`, `set_site_grants`: a site Admin for grants on their site, else
a system Admin), `SiteSettingsToolset` (`get_site_settings`, `set_site_setting`: a site Admin on their site, a system Admin for a
tenant and for every `Smtp:*` and `PublicUrl:*` key, which decide who receives account emails). A secret
setting is encrypted and never returned; `Smtp:Password` always is one. Every `ICatalogGuard` is asked before anything is
written.

Because `list_content_types` reads the handler registrations, the content-type keys an agent sees
are the admin URL segments: `pages`, `contentblocks`, `images`, `articlelists`, `articles`,
`contentzones`, `contentzoneitems`, `widgets`, `pagetypes`, `contenttypes`, `formcomponents`, `cmsroutes`,
`routes` (plus any host types). `contenttypes` registrations can be read, edited and published over MCP but
`create_content` refuses them: they come from code. `delete_content` removes one for good; the next start registers it again if the
code still has the type.

Articles and article lists are two ordinary top-level types: create a list with
`create_content("articlelists", …)`, then an article with `create_content("articles", …)` whose `fields`
include `articleListId` (the list's node id — required; an empty or unknown id is rejected on that field),
and `publish_content` each, or create the article with `create_child("articlelists", listId, "articles", …)`.
A page's parent is its `parentNodeId` field (a containment; empty for a root page): `update_content` with a new
`parentNodeId` moves it as a draft, and its publish re-derives its URL and its live descendants'.

---

## 6. Connecting a Client

Once the server is enabled, add to `.mcp.json`:

```json
{
  "mcpServers": {
    "webwaycms": {
      "type": "http",
      "url": "https://localhost:7046/mcp",
      "headers": { "Authorization": "Bearer <your personal access token>" }
    }
  }
}
```

Create the token on **Identity → Manage → API tokens**; the page shows this snippet filled in.

The integration host ([separate repo](https://github.com/MrSpicer/WebWayCMS.TestHost))
enables MCP against `http://localhost:45847/mcp` with a seeded token for the seeded admin
(`Mcp:SeedTokens` in its `appsettings.json` and `docker-compose.yml`, which also sets
`Mcp:AllowSeedTokensOutsideDevelopment`). That is a throwaway stack with a checked-in token; do not copy that
pattern into a real deployment.

---

*See also:* [06-admin-crud-framework](06-admin-crud-framework.md) for the handler contract the tools
drive, and [13-security](13-security.md) for the sanitization that applies to MCP writes.

`export_user_data` exports a user's personal data (catalog sections and one entry per tenant database); it needs
`users.manage` and `users.export` on every site the data spans. The Accounts module's API token contributor exports and
erases the user's API tokens (name, created, expiry and last used; never the token hash) in the catalog.
