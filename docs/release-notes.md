# Release Notes

## Unreleased

No migration. Check four things before you upgrade: items marked **Hidden**, Create rules on pages and lists, `Url`/`Email` fields that
hold something else, and implementations of `ISiteRegistry`.

### Changes
- **The Hidden checkbox works.** A hidden item is left out of the lists of widgets, of the delivery API's lists (and their `total`),
  and of the Route Navigation menu, where the pages below a hidden page go with it. It still opens by its URL, id or slug. The flag
  applies as soon as it is saved, without a publish: **items that were marked Hidden before leave the menus and lists on upgrade.** A list widget of
  your own leaves hidden items out with `WithoutHidden()` (`WebWayCMS.Data.Services`).
- **A create follows the rules of the parent it goes under.** Creating an article in a list or a page below a page is checked with the rules on
  that parent and everything above it, as is a field of the new item. Moving an item under another parent (also by changing the parent on
  its form, dragging a widget to another zone or restoring it from the recycle bin under another parent) needs Create there as well.
  **Check existing Create and Edit rules on pages and lists: they now apply to new items below them.** `ContentOperation.ParentNodeId` names the new parent, also when
  `NodeId` is set; a guard of your own may read it. `ContentCreateAccess.AllowsAsync` has an optional last parameter `parentNodeId`.
- **New setting `PublicUrl:AdminBaseUrl`** (optional): the address of the links to the admin host name in account emails and MCP. Without it
  they use the site's `Admin` host name when its names are split, else the public address as before. Page links now prefer a host name that is
  not `Admin`. `ISiteRegistry` has two new members, `PublicHostname` and `AdminHostname`; code that builds a link to `/Identity`, `/wadmin` or
  `/mcp` uses `IPublicUrlBuilder.AbsoluteForAdmin(…)` instead of `Absolute(…)`.
- **`Url` and `Email` fields are checked on save**, in the admin, MCP and the management API. `Url` takes an `http(s)` address, a path on the site
  (`/contact`), `mailto:` and `tel:`; `Email` one plain address; empty stays allowed unless the field is required. A page's canonical URL must be an absolute `http(s)` address. **A stored
  value that doesn't fit is refused at the item's next save.**
- **MCP: `set_site_setting` and `set_site_grants` answer `{"saved": true}`** instead of `{"deleted": true}`.

### Fixes
- **A widget's links work in every language of its page.** Publishing a page in the default language also registers the routes of its widgets
  for each language in which the page has its own published URL and shows that widget; removing the widget removes them. A page that is already affected is right
  after its next publish.
- **The zone editor says when something is not allowed.** Adding, editing, moving or removing a widget that the rules refuse answers 403 with the
  reason. It was a 500 or, for a move, a 400.
- **The settings of widgets and page types have labels tied to their inputs**, also with several forms on one screen. The `id` of such an input is
  now unique to its form: a script or style of your own finds it by `data-prop`, not by `id`.
- **Seeding: a translated zone item may stand before its default item.** In that order both stayed unseeded on every boot, with
  everything after them in the zone.
- **Deleting a page or zone no longer fails** when one of its widgets is live in another zone and was edited more than once since it moved.
- **Route Navigation: Home no longer swallows the menu in another language.** Under a culture prefix every page was nested below Home.

## 0.0.12

Prerequisites: apply the additive Accounts migration `UniqueSystemGrants`.

### New
- **Content delivery API** (package `WebWayCMS.ContentDelivery`, in the metapackage): published items, and pages by URL with their
  zones and widgets, as JSON at `/content-api`, on every kind of host. **Off by default. Turning it on (`ContentDelivery:Enabled`)
  returns the published items of every content type to anyone, your own types included.** Before you do, keep a type out with
  `AddContentType(..., delivered: false)` and a field or widget setting with `[NotDelivered]`, and check that page types that need a
  sign-in say so with an authorization attribute. `ContentDelivery:AllowedOrigins` lists the origins whose pages may read it. The path
  `/content-api` is now reserved wherever the package is installed. See [Area 28](architecture/28-content-api.md).
- **Content management API** (package `WebWayCMS.ContentApi`, in the metapackage, admin hosts): what the MCP content tools do, over REST at
  `/api/content`. It needs the new permission `api.use`, which only Admins have by default. API tokens may use it once
  `ContentApi:Enabled` is on; the admin's own scripts always may. A token limited to some permissions also works here.
- **Permissions in the zone editor.** Who may manage roles sets a widget's rules in its settings dialog (cog, Permissions tab) and a
  zone's with the cog beside its name, as a grid of roles and permissions. A change is live at once, without a publish.
  New interface members: `IPermissionRuleAdmin.GetItemGridAsync` and `SetItemCellsAsync`. `AdminContentPermissionsController` has a new
  constructor parameter (`IContentAncestry`).

### Changes
- **The zone editor has a new header.** The status, Publish and Discard are in the page header, the item's languages are tabs and its
  segments pills. `AdminSlot.PageEditorActions` is now a ⋯ menu: a component you add there renders its links and buttons with the class
  `dropdown-item` instead of `button`.
- **API tokens belong to `WebWayCMS.Accounts`.** Same tables, migrations and history table, so existing tokens keep working and nothing
  is migrated. A host with Accounts but without MCP gets the empty tables at its next start. What moves for code that uses them:
  - The token types (`IApiTokenService`, `ApiTokenDTO`, `ApiTokenRules`, …) keep their namespaces and are now in the Accounts assembly.
  - `McpAuthFailureThrottle` is `ApiTokenFailureThrottle`, `McpTokenSiteRequirement` is `ApiTokenSiteRequirement` (with its handler), both in
    `WebWayCMS.Accounts.Tokens`; `McpPersonalDataContributor` is `ApiTokensPersonalDataContributor`.
  - The page `/wadmin/apitokens` is in `WebWayCMS.Admin`, and the account page's view and script in Accounts: move an override of
    `_content/WebWayCMS.Mcp/js/api-tokens.js` or of its translations along.
  - An endpoint of your own that takes tokens registers an `ApiTokenUse`; the account page shows for whoever holds the permission of any.
- **MCP: adding a widget follows the zone's rules from the start.** `create_content` and `create_child` for a widget no longer refuse a user
  whose right to add widgets comes from a rule on the zone, and a refusal by the zone's rules says so instead of failing.
- **The content rules around the admin handlers are one service**, `IContentOperations` (Core). The MCP toolsets take it in their
  constructors. New members: `IContentWriteHandler.CreateTargetOf` (with a default), `IContentZoneReader.GetItemZoneSlotsAsync`,
  `IContentZoneService.GetOwnedZonesForItemsAsync`, and a last parameter `delivered` on `IWebWayCmsBuilder.AddContentType`.
  `IItemPermissions` has a new member `VariantOfVersionAsync`.
  `AdminSaveResult` is sealed and has a `FailureKind`; return `AdminSaveResult.NotFound(…)`, `NotSupported(…)` or `Denied(…)` where one fits.
- **Rules on a zone or container widget apply to adding widgets.** Adding a widget is checked with the rules on the zone it goes in and
  everything above it, not on the page only: **check existing Create and Edit rules on zones and container widgets, which now take
  effect there.** `ContentOperation` and `ContentLifecycleRequest` have a new optional last parameter `ParentNodeId`, and
  `IContentFieldAccess` a new member `ForNewItemSettingsAsync`.

### Fixes
- **A write by id checks the item's type.** Delete, publish, unpublish and review answer "not found" for an item of another content type
  than the one named: the rights on one type no longer reach items of another. MCP's create and update tools refuse a `nodeId` in the
  fields that names another item, and creating a page follows Create rules on its page type.
- **Public address per site.** Outside Development a host now also starts without `PublicUrl:BaseUrl` when its default site has its
  own setting or a host name. A link without any address fails instead of using the request's `Host`.
- **Cascades check each item.** Publishing, deleting, reverting or discarding a page (or layout) now asks the user's rights on
  each widget and child item it affects, and one refusal rolls the whole action back. A custom role with rights on `pages`
  only also needs them on `contentzoneitems` (or on the widgets) for pages that have widgets. Zones and route items follow
  their page: deleting a page no longer needs Delete on `contentzones`.
- **The zone editor and version history respect `content.view`.** The zone editors answer 404 for a page or layout the user may
  not view, and they, draft previews and MCP's zone reads leave out widgets the user may not view (also by a rule on the
  widget). A container widget's history leaves out nested widgets they may not view. An old version's edit form hides and locks
  fields as the normal form does. `AdminContentZoneController` has a new optional constructor parameter (`IItemPermissions`).
- **A `content.view` rule on a widget or page type now applies in the admin and MCP too**, not only on the public site: its pages
  and widgets leave lists, pickers, counts and zones, and are 404 by id. Item checks also use the selected language and segment
  (a version's own for a historical version), so a rule for one language no longer misses, and Explain on an item names a rule
  on its widget or page type. Check existing View rules on components: a role they deny loses those items in the admin.
- **Permission screens and MCP.** An item's Permissions screen can set a rule's language, segment and version state; the role
  matrix has a Delete column for widgets and page types; "Copy as…" leaves out rules on items the user may not view. Renaming or
  deleting a role says so when its item rules in a tenant's database could not be changed (`UserAdminResult.Warning`).
  MCP: `list_active_editors` needs `admin.use`; `describe_content_type` needs view or create on the type; the registry tools
  list only the widgets and page types the caller may view or use. The media picker and `list_media` leave out files used only
  by images the user may not view. New interface members: `IContentFieldAccess.KnownComponentsAsync`, `IMediaAccess.RefusedAsync`.
- **Recycle bin.** The versions of an item in the bin are no longer read: version history, `GetVersionAsync`,
  `GetAllVersionsAsync`, `get_content_state`, page history and the "who is editing" list skip it, and a single version in the
  bin cannot be deleted or restored on its own. Deleting an item for good also removes the bin entries of its translations.
  A user without the restore or purge permission lists only entries whose every content item they created.
- **Navigation menus respect `content.view`.** The RouteNavigation widget leaves out pages the visitor may not view, and routes
  of widgets on them. The admin navbar still lists every screen.
- A host in the Development environment starts again: `ThemePreviewMiddleware` no longer takes a scoped service from the root
  provider. Its constructor lost the `IPageThemeResolver` parameter; `InvokeAsync` takes it. Previews of another tenant's pages
  now find their theme in that tenant's database.
- With database logging on, reloading the site registry no longer recurses until the process dies of a stack overflow. It
  happened in Development (EF logs every command), and could happen anywhere while the sites' database was unreachable.
- **Themes.** A draft page below `/wadmin` that was never published previews and is edited with the admin theme.
  `Themes:Ignore` also applies to the view pickers and the page layouts list. A theme that is not installed is warned about
  wherever it is first needed. `set_site_themes` can change one side while the other names a theme that was removed.
  `ThemesOptions` moved from the kernel's assembly to `WebWayCMS.Core` (same namespace).
- **Tenants.** Scheduled publishes of content a tenant's sites share run once per tenant, in that tenant's database, after the
  site passes; editor presence and change notices are pruned in every tenant's database. `Tenancy:Served` also limits scheduled
  publishing, retention, that pruning and the per-site boot work. The boot repair of tenant-scoped types runs in every tenant's
  database, and items with no site of a per-site type are reported. A default-site change is copied to both tenants. A
  `tenant` or `settings` that only a later seed declaration of a site carries is no longer dropped.
  `IContentScheduleStore.FindDueAsync` leaves out shared content (`ITenantScheduleStore` returns it). An isolated host stops
  serving a tenant that is disabled, and uses each tenant's own Data Protection keys instead of the first tenant's for all: the
  secret settings of its other tenants can be read now, and their visitors' cookies and form tokens from before are refused once. A host with its own `ITenantMirror` must add `TryMarkDisabledAsync`.
- **Content type registrations can be deleted**, permanently, in the admin and over MCP: useful for an orphaned one. The next start
  registers a type again that the code still has. `ContentTypeRegistrationModel.DeleteRefusedMessage` is gone.
- **An isolated host has no accounts code at all.** The Accounts, external sign-in and Mcp modules are left out there with their
  services, pages and endpoints, through the new `IWebWayCmsModule.NeedsCatalog` (default false). A module of your own that depends
  on one of them must set it to true, or an isolated host that references it refuses to start. A layout that uses
  `_LoginNavPartial` on such a host needs `optional="true"`. An isolated host also starts in Development again.
- **Redaction** of a page includes its route items (link text and explicit patterns), so its next publish no longer writes the text
  back to its routes. The technical JSON of routes is left alone: redacting a word in a controller's name broke the page. A refusal
  says "redact".
- **Personal data.** The export lists the scheduled publishes the user set. An erasure also deletes the log rows with the user's
  email in the tenants' databases.
- **A tenant's log is in the tenant's own database.** Every host writes the entries of a tenant there; the main database takes them
  while the tenant's can't be written. `/wadmin/logs` and `list_logs` on a tenant's site show both databases, so the entries of
  isolated hosts too, and no longer show a tenant's new entries on the default site. Entries written before stay in the main
  database until retention removes them. A host's own `ILogEntryStore` is not affected.
- **Roles and API tokens.** A system-wide role can no longer be stored twice for a user, and `set_site_grants` answers with an error
  when the same user's roles are changed at the same time. `/wadmin/apitokens` can change the sites a token works on.
- **Export and purge permissions** are also checked on the sites a user's data is on: `IPersonalDataContributor.SitesAsync` names them.
  A host's contributor with per-site data should implement it.
- **Retention** removes old log entries in each tenant's database too (`IDataRetentionRule.PerTenant`). A rendering-only host with no
  admin host beside it can run it with `DataRetention:Enabled=true`.
- **Redacting an item changes only its own routes.** The URLs of its child pages and their widgets follow its new slug.

## 0.0.11

### GDPR: personal data export and erasure
Personal data export and erasure now span the catalog and every tenant database. See
[Identity and authentication §13](architecture/08-identity-auth.md#13-personal-data-export-and-erasure).

- **Export** (self-service, admin "Export data", MCP `export_user_data`) collects every package's contributor: accounts and
  profile, roles and grants, passkeys' names/dates, API token metadata, content authorship, editing activity and scheduled
  publishes. It never exports password hashes, authenticator keys, recovery codes, security stamps or token hashes; the
  download sends `no-store` and asks for the password again.
- **Erasure** (self-service delete, admin purges) runs one transaction per tenant database, then clears the catalog and deletes
  the Identity user. An unreachable tenant leaves a `PendingErasures` row (Accounts migration `PendingErasures`) that is retried
  until it succeeds; the account stays locked in the meantime. Log rows carrying the erased email are deleted, user
  `InvitedBy`/`DeletedBy` references are cleared, and the user's scheduled publishes are cancelled (listed before a purge is
  confirmed). Content keeps its bare `CreatedBy`/`PublishedBy` ids; version-history screens show the name or "Deleted user".
- **Permissions:** new named permissions `users.export` and `users.purge`; export and purge check them on every site the
  user's data or grants span. Admin (and a system Admin) hold them through the existing default rules.
- `IPersonalDataContributor` / `IWebWayCmsBuilder.AddPersonalDataContributor<T>()`, `IPersonalDataService`; new optional
  constructor parameters (`IUserAdminService` on `AdminContentController` and `PageHistoryModel`, `IPersonalDataService` on
  `UserAdminService`, the user widget/controller and MCP tools).
- Prerequisites: apply the additive Accounts migration `PendingErasures`.


### Retention rules
Data retention now prunes more than the recycle bin, on the admin host that prepares databases:

- **Logs:** `LogEntries` older than `DataRetention:Logs` days (30 by default) are deleted in batches through the new
  `ILogEntryStore.DeleteBeforeAsync` (`0` keeps forever).
- **Accounts:** soft-deleted users `DataRetention:DeletedUsers` days (30) after `DeletedUtc` are erased through the personal
  data service (same last-Admin guard as a manual purge); unaccepted invitations `DataRetention:ExpiredInvitations` days (30)
  after their link expires are erased too.
- **First run on an existing database deletes old rows** beyond these defaults; each rule logs how many rows it removed.
  Set a rule's days to `0` to keep its data forever.
- Serilog's file sink rolls daily and keeps its default of 31 files; the database log is pruned by the `Logs` rule.
- Custom `ILogEntryStore` implementations must add `DeleteBeforeAsync`.


### Cookie consent
A new `WebWayCMS.Consent` module adds a cookie registry, a restylable consent banner and cookie list, and a browser gate.
See [Cookie consent](architecture/26-consent.md).

- Every module declares its first-party cookies with `cms.AddCookie(new CookieDeclaration(name, purpose, lifetime, category))`;
  `ICookieRegistry` lists them (the banner and cookie list widgets read it).
- **Consent Banner** and **Cookie List** are ordinary widgets (themes can restyle them). Accept and Reject are equally
  prominent, no optional category is preselected, and the cookie list reopens the banner.
- The choice is a first-party `wwc_consent` cookie per host name with the per-site `Consent:PolicyVersion` setting (default
  `1`); raising the version asks again. Anonymous pages stay output-cached: the server renders the same markup and the
  script decides in the browser.
- Blocked scripts/embeds use markup that does nothing before consent (`type="text/plain"` + `data-consent-category` with
  `data-consent-src`); the script activates them once allowed, dispatch `cms:consent` on `document`, and deletes category
  cookies and reloads when a category is withdrawn. The CSP still needs the host's third-party origins; rich-text embeds
  remain stripped by the sanitizer.
- Public strings and cookie purposes ship in fr/es/zh-Hans. New project `WebWayCMS.Consent` (in the metapackage) and
  `tests/WebWayCMS.Consent.Tests`; host-tested in the TestHost's worked theme privacy page.

### GDPR: personal-data redaction in content history
The Admin **Version history** screen has a **Redact personal data** action (`content.redact`, Admin by default) for a chosen
literal search string:
- Replaces the text (case-insensitive) in every version of the item across all variants/states — titles, slugs, change notes,
  custom fields, mapped string fields (built-in and host types), configuration/metadata JSON string values, relation qualifiers,
  routes and page-history notes/state hashes — through the lifecycle gate in one transaction; a route conflict rolls it back.
- Marks the item's `ContentSeedRecords` rows (`RedactedUtc`, additive Kernel migration `SeedRedaction`) so a later seed run
  does not restore the text. Logs the actor, item and version count only, never the text.
- New content action `content.redact`; new `IContentRedactionHook` (implemented by Page History);
  `IContentRedactionService`. Content text outside one item, media text and backups remain outside the action — see the
  [GDPR operator guide](gdpr-guide.md).

## 0.0.10

### Themes
A site can now choose a **public theme** and an **admin theme** from installed Razor class libraries. See
[Themes](architecture/25-themes.md).

- One theme can style both sides, or just one; two sites in one installation can use different themes. Themes win over
  host and package views, while views they don't replace stay available.
- Theme packages are deployed (a compiled RCL with an embedded `theme.json` and views under `Themes/{name}/Views/`) and
  registered with `cms.AddTheme(assembly)`, including on rendering-only hosts.
- `Sites.PublicTheme` / `AdminTheme` (Kernel migration `Themes`), mirrored to tenant databases, are set by seed
  `publicTheme`/`adminTheme` (filled only while null) and MCP `set_site_themes`; MCP `list_themes` lists installed themes
  and their sites.
- **Admin/account styles:** `_LayoutAdmin` and `_IdentityLayout` link the active theme's `admin.styles`/`account.styles`.
- **Picker and zone editor:** views from both active site themes are offered, labelled with their theme, when no page is
  known; the zone editor uses the edited page's theme for widgets, slots and view pickers while keeping the admin shell.
- A missing page `ViewName` falls back to the controller default view with a warning; the Page Layouts list flags a layout
  file missing from the public theme and base views.
- `Themes:Ignore` (`Admin`, `Public`, `All`) disables themes for a side or both.
- The TestHost's second site uses the worked `Worked` theme.

### What changes on upgrade
- Prerequisites: apply the additive Kernel migration `Themes` (`Sites.PublicTheme`, `Sites.AdminTheme`).
- Reference the same theme package and call `AddTheme` on rendering-only hosts; they share no filesystem with the admin.
- Themes that replace admin screens or `_LayoutAdmin` are tied to the CMS version (admin view models and CKEditor SRI
  hashes change). Prefer `admin.styles` and the `--admin-*` properties where possible.

### Changes in host code
- New builder/API: `IWebWayCmsBuilder.AddTheme(assembly)`, `IThemeContext`, `IThemeCatalog`, `IThemeViewDiscovery`,
  `IPageThemeResolver`, `ISiteService.SetThemesAsync`, `ISiteRegistry.ThemesOf`; new optional constructor parameters on
  the view pickers and admin registry handlers.
- A host that substitutes `ISiteRegistry` or `IViewDiscoveryService` must implement `ThemesOf` and accept the theme
  context in discovery. Theme packages ship required `_ViewStart.cshtml`/`_ViewImports.cshtml` and reuse CMS tag helpers.

## 0.0.9

### Recycle bin
Deleting content no longer frees it at once: it moves to the recycle bin, where it can be restored or deleted for good. See
[Content relations §5](architecture/17-content-relations.md#recycle-bin).

- **Delete** (admin, MCP `delete_content`/`delete_child`/`delete_variant`) moves the item, with everything that went with it
  before (a page's child pages, zones and widgets; an article list's articles), to the bin as one entry. Its routes are removed
  and nothing of it is served; its versions, relations and page history are kept. A deleted translation is an entry of its
  own. The registries (content types, widgets, page types, form components) and CMS route rows are still deleted for good, and
  so is a single version.
- **Restore** brings the entry back as **unpublished drafts** (publish it to put it live again). A slug taken meanwhile gets a
  suffix (`about-2`). A parent still in the bin must be restored first; when the parent is gone, the restore asks for a new
  one (or the top level). References that were detached by the delete are not linked again, and a publish date that passed
  meanwhile does not fire.
- **Delete for good** (purge) removes an entry and its page history; **Empty bin** purges every entry of the site.
- **Admin:** a Recycle bin page under the Dashboard (`/wadmin/recycle-bin`) lists the entries the user may restore or purge,
  with a type filter. Delete dialogs say "Move to recycle bin".
- **MCP:** `list_deleted_content`, `restore_deleted_content`, `purge_deleted_content`, `empty_recycle_bin`.
- **Permissions:** `content.restore-deleted` (Editors get it by default), `content.purge`, and the named `recyclebin.empty`,
  which purges anything. A user may purge an entry without `content.purge` when they created every item in it.
- **Retention:** entries older than 30 days are deleted for good on the admin host. Set the days with
  `DataRetention:RecycleBin` (`0` keeps them forever) and how often it runs with `DataRetention:Interval` (default 6 hours).
  See [Bootstrap §3](architecture/07-cms-bootstrap.md#3-what-addwebwaycmsadmin-adds).
- A media file that only binned images use cannot be deleted until they are purged; the message says so.
- Fixed: deleting a translation could renumber the item's later versions.

### What changes on upgrade
- **Storage is not freed at a delete.** Deleted content stays in the database until it is purged by hand or by retention.
- **Deleting a page no longer deletes its page history** at once; that happens when the entry is purged.
- Editors receive `content.restore-deleted` at the next boot (a new default rule). Nobody but Admin may purge until a rule
  allows `content.purge`.
- Prerequisites: apply the additive Kernel migration `RecycleBin` (`RecycleBinEntries`, `RecycleBinEntryNodes`,
  `ContentVersions.RecycleBinEntryId`).

### Changes in host code
| Before | Now |
|---|---|
| A content type's delete removed its rows | It moves them to the bin; `DeleteSelfAsync` is still the permanent delete and is what a purge calls, so a model that overrides only `DeleteSelfAsync` needs no change. Override `UsesRecycleBin => false` for a type whose delete must stay permanent |
| A delete of a route-bearing type removed its routes in `DeleteSelfAsync` | The bin removes every route the members own or project (`ICMSRouteService.DeleteByNodesAsync`); nothing per type |

New members a host that substitutes these must implement: `IContentDeleteService.MoveToBinAsync` / `PurgeAsync`,
`ICMSRouteService.DeleteByNodesAsync`, `IContentZoneService.ReturnStrayItemsAsync`. New services: `IRecycleBinService`,
`IRecycleBinStore`, `IRecycleBinWriter`, `IDataRetentionRule` (a module's own retention rules).

## 0.0.8

### Granular permissions
Who may do what is now decided by permission rules, not by fixed roles. See [Permissions](architecture/24-permissions.md).

- **Rules.** A rule allows or denies a permission to a role (or to `Everyone` or `Signed-in users`) on everything, a content
  type, a field, a widget, a page type or one item (with or without the items below it), at site, tenant or global scope,
  optionally only for the user's own content, a language, a segment or a version state. A permission is a content action
  (View, Create, Edit, Delete, Publish, Unpublish, Restore, Move, Submit, Approve, Reject, Approve own) or a named permission
  a module declares (`admin.use`, `users.manage`, `roles.manage`, `mcp.use`, `logs.view`, `settings.manage`, …).
- **Default rules** give the built-in roles their rights on first boot, once: Admin everything; Editor
  View, Create, Edit, Publish, Unpublish, Restore, Move and Submit on all content and `admin.use`, but not the registries (content types, widgets, page types, form components, CMS
  routes). A default rule an admin changes or deletes stays so.
- **Screens.** The Roles page opens each role's permission matrix (content types, widgets, page types, fields, named
  permissions; site, tenant or global scope; rules with conditions below the grid), copies a role, and explains a result for a
  role or a user. Each item has a Permissions screen (row menu and page header). Changing rules needs `roles.manage`, and an
  Allow needs the user to hold that right.
- **Everywhere the same.** Admin lists, pickers, counts, the Dashboard, editing presence and MCP reads show only what the user
  may view; an item the user may not view answers 404 (MCP: "No … found"); fields the user may not view are hidden (MCP:
  emptied) and fields they may not edit are read only. Widgets and page types have View, Create (use), Edit (configure) and
  Delete rights, and their settings have field rules (`{widget}/{setting}`); the zone editor and the page form list only
  what the user may use, and `/api/contentzones/items/{id}` answers 404 for an item the user may not view.
- **The public site** checks the same rules: a page a visitor may not view sends an anonymous visitor to sign in and answers
  404 to a signed-in one; widgets and navigation leave out what the visitor may not view. A media file used by images is
  served only to who may view one of them (`private, no-store`); browsers and CDNs may still hold a copy that was public.
- **Review.** Drafts can be submitted, approved and rejected (admin edit form, list and history badges, MCP `review_content`,
  an "Awaiting review" Dashboard widget). The types listed in the site setting `Review:ApprovalTypes` are published only from
  an approved draft; a widget change on such a page makes the page a new draft.
- **API tokens** can be limited to read only or to a list of permissions; a limited token is never an Admin.
- **MCP:** `list_permissions`, `list_permission_rules`, `set_permission_rule`, `remove_permission_rule`, `explain_permission`.
- **Seed files** can carry a top-level `permissions` block ([Content seeding §12](architecture/15-content-seeding.md#12-other-top-level-blocks-icontentseedblockhandler)).
- **Hooks for add-ons:** `cms.AddAccessChangeHandler<T>()` is told of every change to roles, users' roles, rules and limited
  tokens; the core keeps no audit record of them.

### What changes on upgrade
- **Editors' rights change.** Before, an Editor could write (and delete) only the types whose `WriteRoles` named Editor
  (articles and pages). Now an Editor can view, create, edit, publish, unpublish, restore, move and submit every content
  type, but **can delete nothing** until a rule allows it, and opens the admin, the Dashboard, media upload and delete, the
  zone editor and page history; the registry screens stay Admin only. Change the rules on the Roles page where this is not
  what you want (for example, Allow `content.delete` to Editor).
- **MCP needs `mcp.use`** (Admins only by default), the account's API tokens page too; `/wadmin/apitokens` needs
  `users.manage`. Page history needs `content.restore` on the page; a draft preview `content.view` on its draft.
- Creating, renaming and deleting a role needs `roles.manage` everywhere (the User Roles widget's posts needed `users.manage`).
- Prerequisites: apply the additive Kernel (`PermissionRules`, `PermissionDefaultsApplied`) and MCP (`ApiTokenPermissions`)
  migrations.

### Changes in host code
| Before | Now |
|---|---|
| `WriteRoles` / `PublishRoles` on a handler, `RoleAccess` | Declare default rules: `cms.AddDefaultPermissionRule(role, permission)`, or `cms.AddDefaultPermissionRule(new PermissionDefaultRule(…))` for one content type or a Deny |
| `RoleLifecycleGuard`, `UserService`, `McpToolHelpers.RequireAdmin`, `AdminPermissions` | `PermissionLifecycleGuard`; `[RequirePermission(key)]`, `IItemPermissions`, `WidgetViewComponent.IsAllowedAsync`, `McpToolHelpers.RequirePermissionAsync` / `RequireOnItemAsync`; `admin.use` is `KernelPermissions.UseAdmin` |
| `[Authorize(Roles = …)]`, `IsInRole`, `RequireRole` in CMS code | A named or content permission (a test fails on a role check in a CMS package) |
| `AccountNavLink.Role` | `AccountNavLink.Permission` |
| A host list view's "New" button | Set `AdminPageHeaderModel.NewContentType` / `EmptyStateModel.CreateContentType`, so it shows only to who may create |

New members a host may implement or substitute: `IContentWriteHandler.ReviewAsync` / `OpenDraftForReviewAsync`,
`ContentItemFacts.Author`, `IPermissionService.EvaluatorAsync`, `IContentPermissionFilters` (public reads),
`IItemPermissions.RequestForAsync` / `LabelsAsync`, `IPermissionRuleService.ListItemRulesOfRoleAsync`,
`ISiteGrantService.IsTenantAdminAsync`, `IUserAdminService.FindIdByEmailAsync` / `ListRolesEverywhereAsync`,
`IApiTokenService.CreateAsync(…, permissions)`, `IWebWayCmsBuilder.AddAccessChangeHandler<T>()`, `IContentSeedBlockHandler`.
`ContentStore` takes optional read filters.

## 0.0.7

### Multi-tenancy and isolated render stacks
- The catalog (users, roles/grants, tenants, sites, host names, cultures, settings, tokens, Data Protection keys) is separated from tenant databases. The default tenant stays in the catalog database. A tenant's own database is created when it does not exist, so its user needs `CREATEDB`, or create the database first. A tenant whose database fails answers 503, does not stop the host and is retried every 5 minutes. See [Sites and Tenants](architecture/19-sites.md#10-tenants).
- Sites have per-site route patterns, tenant-scoped content types (images and registration data), per-site role grants, per-site layered settings (with protected secrets; only a system Admin sets `Smtp:*` and `PublicUrl:*`) and per-site host resolution.
- MCP now manages tenants, sites, grants and settings, filtered by the caller's grants. An API token can be limited to sites on the account's API tokens page.
- **A certificate is required for tenants.** Outside Development, a host refuses to start when there is a tenant with its own database and `DataProtection:Certificates` is not set. Set the same certificate on every host that uses the main database. Installations without such tenants need none.
- **A host can leave the databases alone:** `Tenancy:Provision=false` replaces the list of `WEBWAYCMS_SKIP_*` variables on render hosts. `Tenancy:Mode=Isolated` gives a render host one tenant's database and nothing else.
- **Readiness is stricter:** `/healthz/ready` answers 503 while the main database has pending migrations. A tenant's failing database only makes it `Degraded` (200).
- `list_roles`, the Users list and the role filter count the roles of the current site only.
- **Admin is now per site.** Existing Admins become system Admins and keep everything. An Admin you invite or appoint from now on administers the site you are on; for more, use `set_site_grants` with scope `System`. Code that checks `UserManager.IsInRoleAsync(user, "Admin")` sees system Admins only: check the request's principal instead.
- Prerequisites: apply the additive Kernel, Catalog, Accounts, MCP and Logging migrations. Existing installations are backfilled with a default tenant, system Admins and default-tenant grants.

## 0.0.6

WebWayCMS is now a small kernel and a set of modules. A host on the `WebWayCMS` package keeps every feature it had; a host
can now also reference `WebWayCMS.Kernel` and only the modules it uses. See
[getting-started → Choose your packages](getting-started.md#choose-your-packages).

### Before you upgrade

- **Start with an empty database.** Each module has its own new baseline migration and history table
  (`__EFMigrationsHistory_{Module}`). There is no upgrade from an earlier version: a database with the old
  `__EFMigrationsHistory` stops the boot with a message and is not changed. Table and column names are the same.
- **Writes need an authorization guard.** The kernel refuses every content write that is not the system's own unless a guard
  allows it. The admin brings one. A host without the admin that lets users write content registers its own with
  `AddAuthorizationGuard<T>()`.

### Packages

- **`WebWayCMS`** has no code of its own any more: it references the kernel and every module. `AddWebWayCms` /
  `UseWebWayCms` work as before.
- **`WebWayCMS.Widgets`** also has no code: it references `ContentBlocks`, `Media`, `Articles` and
  `Logging`. A host on `WebWayCMS` has those already and can drop the reference.
- **The Page Navigation widget is removed,** with `PageViewComponent`, `PageContentZoneConfiguration`, `PageNavigationViewModel`
  and `PageNavigationItem`. Use the Route Navigation widget, which lists pages and every other route that has a navigation name.
- **`WebWayCMS.Identity`** is gone. Its types are in `Accounts`, the three sign-in packages and `Core`.
- **New:** `WebWayCMS.Kernel`, `.Accounts`, `.Accounts.Google`, `.Accounts.Microsoft`, `.Accounts.GitHub`, `.Media`,
  `.Articles`, `.ContentBlocks`, `.PageHistory`, `.Scheduling`, `.EditingAwareness`, `.UserManagement`,
  `.Dashboard`, `.Logging`, `.Mcp.Tools`.
- `AddWebWayCmsRendering` / `UseWebWayCmsRendering` are in `WebWayCMS.Kernel`; `AddWebWayCms[Admin]` / `UseWebWayCms[Admin]`
  in `WebWayCMS.Admin`.

### Changes in host code

**No type that kept its name changed its namespace,** so no `using` changes for those. What a host has to change:

| Before | Now |
|---|---|
| A content type's model derives from `AdminCrudModel<T>` and is registered as `IAdminCrudHandler` | Two classes: `ContentWriteHandler<T>` (load, save, delete), registered in both modes with `services.AddContentWriteHandler<T>()`, and `AdminCrudModel<T>` over it (lists, views, menus), registered with `services.AddAdminCrudHandler<T>()` on an admin host |
| `AdminCrudServices` | `ContentWriteServices` (`WebWayCMS.Services.ContentWriting`) |
| `IArticleModel`, `IArticleListModel`, `IImageModel`, `IContentBlockModel` in a widget or page | `IArticleReader`, `IImageReader`, `IContentBlockReader` (read only), and `IPageReader`, `IContentZoneReader` in the kernel |
| `IAdminVariantAxis`, `AdminVariantAxisOption`, `AdminVariantAxes` | `IContentVariantAxis`, `ContentVariantAxisOption`, `ContentVariantAxes` |
| `AddMediaStore<T>()` as a member of `IWebWayCmsBuilder` | The same call, as an extension method in `WebWayCMS.Media` |
| `PresentationScriptTexts` | `AccountsScriptTexts`, and one `…ScriptTexts` per package with scripts |
| `CmsDbContextFactory` | One design-time factory per migrations context |
| `WidgetsModule`, `WidgetsResources` | One module and one resources class per package |

A host's own migrations context (`CmsExtensionDbContext<TSelf>`) now includes only the entities of its own assembly.

`IWebWayCmsModule` gained `HostKinds` and `DependsOn`, and the builder `AddBootStep`, `AddPipelineStep` and
`AddAuthorizationGuard`; see [Host Extensibility](architecture/14-host-extensibility.md).

### Static asset URLs

A URL under `_content/` contains the package name. A host view or CSP rule that names one of these must be updated:

| Asset | Was in | Now in |
|---|---|---|
| `css/admin.css`, `css/bulma.min.css`, `js/cms-text.js`, `js/passkeys.js`, `js/validation.js`, `lib/font-awesome/…` | `WebWayCMS.Presentation` | `WebWayCMS.Accounts` |
| `css/content-zone-edit.css` | `WebWayCMS.Presentation` | `WebWayCMS.Admin` |
| `js/api-tokens.js` | `WebWayCMS.Presentation` | `WebWayCMS.Mcp` |
| `js/media-picker.js` | `WebWayCMS.Admin` | `WebWayCMS.Media` |
| `js/editing-awareness.js` | `WebWayCMS.Admin` | `WebWayCMS.EditingAwareness` |

### Behaviour

- A rendering-only host seeds content from the modules it has, so it shows a Home page on an empty database. Hosts that start
  together take turns. `WEBWAYCMS_SKIP_CONTENTSEED=true` turns it off.
- Each module ships the pages it needs in its own seed file. Page ids are unchanged.
- A module can be removed from a site that has its data. Its rows stay, public pages skip its widgets, the zone editor marks
  them, and content can still be deleted.
- A field that picks an item of a type that is not installed is hidden, and its stored value is kept.
- A host without its own `_ViewStart` gets the `_Layout` layout.

### Several sites

- One installation can serve several sites from one database, told apart by host name. Declare each in a content seed file's
  `site` block; see [Sites](architecture/19-sites.md). An installation with one site behaves as before.
- A host name can be set to serve only the public site, or the admin as well (`"kind"`), and `Sites:UnknownHost=NotFound` answers
  404 to a name no site declares. Behind a reverse proxy, the proxy must pass the original `Host` header.
- **Host code that runs outside a request** (a `BackgroundService`, a timer) and touches content must open an `ISiteScope`
  first. Without one, reading or writing content throws.
- A host's boot step runs once per site. Pass `CmsBootStepScope.NoSite` to run it once.
- Content seed files of a host belong to the default site, or to the site their `site` block names. A module that ships
  pages marks its file `"everySite": true`.
- Route patterns are unique per site.
- `ISiteRegistry` changed (`CulturesOf(siteId)`, `SiteIds`, `Invalidate()`; `Cultures`, `SetCultures` and `SetDefaultSite` are gone),
  `ISiteService.EnsureDefaultSiteAsync` is `EnsureSitesAsync`, and `DefaultSiteContext` is replaced by `HostSiteContext`.

### Every moved namespace

When only part of a namespace moved, its types are listed.

| Now in | Was in | Namespaces |
|---|---|---|
| `WebWayCMS.Accounts` | `WebWayCMS` | `WebWayCMS`: `AuthCookieOptions`, `AuthRateLimitOptions`, `AuthRateLimiting` |
| `WebWayCMS.Accounts` | `WebWayCMS.Core` | `WebWayCMS.Users`: `AcceptInvitationResult`, `AcceptInvitationService`, `CmsSignInManager`, `IAcceptInvitationService`, `IUserAccountEmails`, `IUserAccountLinks`, `InvitationPreview`, `InvitationTokenProvider`, `InvitationTokenProviderOptions`, `UserAccountEmails`, `UserAccountLinks`, `UserManagementOptions` |
| `WebWayCMS.Accounts` | `WebWayCMS.Data` | `WebWayCMS.Data.EntityConfiguration`: `UserProfileDTOEntityConfiguration`; `WebWayCMS.Data.Models`: `UserProfileDTO`; `WebWayCMS.Data.Services.Users` |
| `WebWayCMS.Accounts` | `WebWayCMS.Identity` | `WebWayCMS.Identity`: `EmailSenderExtensions`, `IdentityRegistrationOptions`, `SmtpEmailSender`, `SmtpOptions` |
| `WebWayCMS.Accounts` | `WebWayCMS.Presentation` | `WebWayCMS.Presentation.Areas.Identity.Pages.Account` |
| `WebWayCMS.Accounts.GitHub` | `WebWayCMS.Identity` | `WebWayCMS.Identity`: `GitHubAuthOptions` |
| `WebWayCMS.Accounts.Google` | `WebWayCMS.Identity` | `WebWayCMS.Identity`: `GoogleAuthOptions` |
| `WebWayCMS.Accounts.Microsoft` | `WebWayCMS.Identity` | `WebWayCMS.Identity`: `MicrosoftAuthOptions` |
| `WebWayCMS.Admin` | `WebWayCMS` | `WebWayCMS`: `AdminCultureMiddleware` |
| `WebWayCMS.Admin` | `WebWayCMS.Core` | `WebWayCMS.Controllers`: `PageLayoutPreviewController` |
| `WebWayCMS.Admin` | `WebWayCMS.Presentation` | `WebWayCMS.Presentation.Localization`; `WebWayCMS.ViewComponents.Forms`: `DropdownViewModel`, `FormCheckbox`, `FormColor`, `FormDate`, `FormDateTime`, `FormDropdown`, `FormEmail`, `FormEntityPicker`, `FormGuid`, `FormHidden`, `FormLayoutPicker`, `FormNumber`, `FormPageControllerPicker`, `FormRichText`, `FormText`, `FormTextArea`, `FormUrl`, `FormViewPicker` |
| `WebWayCMS.Articles` | `WebWayCMS.Core` | `WebWayCMS.Models.Article` |
| `WebWayCMS.Articles` | `WebWayCMS.Data` | `WebWayCMS.Data.EntityConfiguration`: `ArticleDTOEntityConfiguration`, `ArticleListDTOEntityConfiguration`; `WebWayCMS.Data.Models`: `ArticleDTO`, `ArticleListDTO` |
| `WebWayCMS.Articles` | `WebWayCMS.Widgets` | `WebWayCMS.Widgets.Configuration`: `ArticleContentZoneConfiguration`; `WebWayCMS.Widgets.ViewComponents`: `ArticleViewComponent` |
| `WebWayCMS.ContentBlocks` | `WebWayCMS.Core` | `WebWayCMS.Models.ContentBlock` |
| `WebWayCMS.ContentBlocks` | `WebWayCMS.Data` | `WebWayCMS.Data.EntityConfiguration`: `ContentBlockDTOEntityConfiguration`; `WebWayCMS.Data.Models`: `ContentBlockDTO` |
| `WebWayCMS.ContentBlocks` | `WebWayCMS.Widgets` | `WebWayCMS.Widgets.Configuration`: `ContentBlockContentZoneConfiguration`; `WebWayCMS.Widgets.ViewComponents`: `ContentBlockViewComponent` |
| `WebWayCMS.Core` | `WebWayCMS.Admin` | `WebWayCMS.Admin.Partials`: `AdminCrumb`, `AdminPageHeaderModel`, `CultureTagModel`, `EmptyStateModel`, `NotInVariantModel`, `RelationModalSavedViewModel`, `RowMenuModel`, `RowPublishToggleModel`, `RowVariantModel`, `SegmentsTagModel`, `StatusBadgeModel`, `TranslationsTagModel`, `UpsertFormModel`, `VariantAxisModel`, `VariantAxisOptionModel`, `VariantStartOption`, `VariantStartingContentModel`, `VariantStatusItemModel`, `VariantStatusStripModel`, `VariantSwitcherModel` |
| `WebWayCMS.Core` | `WebWayCMS.Identity` | `WebWayCMS.Services` |
| `WebWayCMS.Dashboard` | `WebWayCMS.Core` | `WebWayCMS.Models.Dashboard` |
| `WebWayCMS.Dashboard` | `WebWayCMS.Data` | `WebWayCMS.Data.Services.ContentTypes`: `ContentOverviewService`, `ContentTypeCounts`, `IContentOverviewService`, `RecentContentItem` |
| `WebWayCMS.Dashboard` | `WebWayCMS.Presentation` | `WebWayCMS.ViewComponents`: `DashboardContentTypesViewComponent`, `DashboardQuickActionsViewComponent`, `DashboardRecentChangesViewComponent`, `DashboardSiteSummaryViewComponent`, `DashboardSystemTypesViewComponent`, `DashboardWidgetViewComponent` |
| `WebWayCMS.EditingAwareness` | `WebWayCMS` | `WebWayCMS.Editing` |
| `WebWayCMS.EditingAwareness` | `WebWayCMS.Admin` | `WebWayCMS.Admin.Partials`: `EditingAwarenessViewModel`; `WebWayCMS.Controllers.Admin`: `AdminEditingController`, `AdminEditingScreens`, `EditingActiveRequest` |
| `WebWayCMS.EditingAwareness` | `WebWayCMS.Core` | `WebWayCMS.Models.Editing` |
| `WebWayCMS.EditingAwareness` | `WebWayCMS.Data` | `WebWayCMS.Data.EntityConfiguration`: `ContentActivityDTOEntityConfiguration`, `EditorPresenceDTOEntityConfiguration`; `WebWayCMS.Data.Models`: `ContentActivityDTO`, `ContentActivitySource`, `EditorPresenceDTO`; `WebWayCMS.Data.Services.Editing` |
| `WebWayCMS.EditingAwareness` | `WebWayCMS.Mcp` | `WebWayCMS.Mcp`: `EditingToolset` |
| `WebWayCMS.Kernel` | `WebWayCMS` | `WebWayCMS`: `CmsDataProtectionOptions`, `CmsHealthCheckOptions`, `CspOptions`, `CspPolicyBuilder`, `IWebWayCmsBuilder`, `IWebWayCmsModule`, `ServiceCollectionExtensions`, `WebWayCmsApplicationBuilderExtensions`, `WebWayCmsModuleAttribute`; `WebWayCMS.Caching`; `WebWayCMS.Localization`; `WebWayCMS.Logging`: `SerilogExtensions` |
| `WebWayCMS.Logging` | `WebWayCMS` | `WebWayCMS.Logging`: `DatabaseLoggingOptions`, `LogEntryFlushService`, `LogEntryQueue`, `SerilogLogEntrySink` |
| `WebWayCMS.Logging` | `WebWayCMS.Data` | `WebWayCMS.Data.EntityConfiguration`: `LogEntryDTOEntityConfiguration`; `WebWayCMS.Data.Models`: `LogEntryDTO`; `WebWayCMS.Data.Services.Logging` |
| `WebWayCMS.Logging` | `WebWayCMS.Mcp` | `WebWayCMS.Mcp`: `LogToolset`, `McpLogEntry`, `McpLogPage` |
| `WebWayCMS.Logging` | `WebWayCMS.Widgets` | `WebWayCMS.Widgets.Configuration`: `LogViewerWidgetConfiguration`; `WebWayCMS.Widgets.Models`: `LogDetailViewModel`, `LogFilter`, `LogListViewModel`, `LogViewerRoutes`; `WebWayCMS.Widgets.ViewComponents`: `LogViewerViewComponent` |
| `WebWayCMS.Mcp` | `WebWayCMS.Admin` | `WebWayCMS.Controllers.Admin`: `AdminApiTokensController` |
| `WebWayCMS.Mcp` | `WebWayCMS.Data` | `WebWayCMS.Data.EntityConfiguration`: `ApiTokenDTOEntityConfiguration`; `WebWayCMS.Data.Models`: `ApiTokenDTO`, `ApiTokenRules`; `WebWayCMS.Data.Services`: `ApiTokenListItem`, `ApiTokenService`, `IApiTokenService` |
| `WebWayCMS.Mcp.Tools` | `WebWayCMS.Mcp` | `WebWayCMS.Mcp`: `IMcpCaller`, `McpDeleteResult`, `McpFieldInfo`, `McpRelationDescription` |
| `WebWayCMS.Media` | `WebWayCMS.Admin` | `WebWayCMS.Controllers.Api`: `MediaApiController` |
| `WebWayCMS.Media` | `WebWayCMS.Core` | `WebWayCMS.Controllers`: `MediaController`; `WebWayCMS.Media`; `WebWayCMS.Models.Image`; `WebWayCMS.Security`: `ImageValidationResult`, `ImageValidator`; `WebWayCMS.Services.ContentSeeding`: `SeedMediaResolver` |
| `WebWayCMS.Media` | `WebWayCMS.Data` | `WebWayCMS.Data.EntityConfiguration`: `ImageDTOEntityConfiguration`, `MediaBlobBytesDTOEntityConfiguration`, `MediaBlobDTOEntityConfiguration`; `WebWayCMS.Data.Models`: `ImageDTO`, `MediaBlobBytesDTO`, `MediaBlobDTO`; `WebWayCMS.Data.Services`: `IMediaBlobStore`, `IMediaLibrary`, `MediaBlobStore`, `MediaLibrary` |
| `WebWayCMS.Media` | `WebWayCMS.Mcp` | `WebWayCMS.Mcp`: `McpMediaInfo`, `MediaToolset` |
| `WebWayCMS.Media` | `WebWayCMS.Presentation` | `WebWayCMS.ViewComponents.Forms`: `FormImagePicker` |
| `WebWayCMS.Media` | `WebWayCMS.Widgets` | `WebWayCMS.Widgets.Configuration`: `ImageContentZoneConfiguration`; `WebWayCMS.Widgets.ViewComponents`: `ImageViewComponent` |
| `WebWayCMS.PageHistory` | `WebWayCMS.Admin` | `WebWayCMS.Controllers.Admin`: `AdminPageHistoryController` |
| `WebWayCMS.PageHistory` | `WebWayCMS.Core` | `WebWayCMS.Models.PageHistory` |
| `WebWayCMS.PageHistory` | `WebWayCMS.Data` | `WebWayCMS.Data.EntityConfiguration`: `PageSetSnapshotEntityConfiguration`, `PageSetSnapshotItemEntityConfiguration`; `WebWayCMS.Data.Models`: `PageSetSnapshot`, `PageSetSnapshotItem`, `PageSetSnapshotKind`; `WebWayCMS.Data.Services`: `IPageHistoryRecorder`, `IPageHistoryService`, `PageHistoryRecorder`, `PageHistoryService` |
| `WebWayCMS.PageHistory` | `WebWayCMS.Mcp` | `WebWayCMS.Mcp`: `McpRevertResult`, `PageHistoryToolset` |
| `WebWayCMS.Scheduling` | `WebWayCMS` | `WebWayCMS.Scheduling` |
| `WebWayCMS.Scheduling` | `WebWayCMS.Core` | `WebWayCMS.Scheduling`: `ContentScheduleLookup`, `IScheduledPublishingRunner`, `ScheduledPublishingRunner` |
| `WebWayCMS.Scheduling` | `WebWayCMS.Data` | `WebWayCMS.Data.Services.Scheduling`: `ContentScheduleStore`, `IContentScheduleStore`, `ScheduledAction`, `ScheduledActionKind` |
| `WebWayCMS.UserManagement` | `WebWayCMS.Admin` | `WebWayCMS.Controllers.Admin`: `AdminUserManagementController` |
| `WebWayCMS.UserManagement` | `WebWayCMS.Core` | `WebWayCMS.Models.Users`; `WebWayCMS.Users`: `IUserManagementModel`, `UserManagementModel`, `UserManagementResult` |
| `WebWayCMS.UserManagement` | `WebWayCMS.Mcp` | `WebWayCMS.Mcp`: `McpUserActionResult`, `UserToolset` |
| `WebWayCMS.UserManagement` | `WebWayCMS.Presentation` | `WebWayCMS.ViewComponents`: `UserRolesViewComponent`, `UsersViewComponent` |

## 0.0.5

- Font Awesome is served from the site. The default Content-Security-Policy no longer allows cdnjs.cloudflare.com: a host that
  loads something from there must add it through `Csp:Directives`.
