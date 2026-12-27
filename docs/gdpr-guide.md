# GDPR operator guide

This guide is for whoever runs a WebWayCMS installation: what personal data the CMS stores, which cookies it sets, what
third parties need consent, how retention is configured, and how to repeat erasures after restoring a backup. It is not
legal advice; the retention defaults and consent wording need a legal review before release.

## 1. Data inventory

| Where | What the CMS stores about a person | Erased by |
|---|---|---|
| Catalog (`AccountsDbContext`): `AspNetUsers`, `UserProfiles`, `SiteGrants`, `AspNetUserRoles`, `AspNetUserLogins`, `AspNetUserPasskeys`, `AspNetUserTokens` | Email, username, phone, password hash (never exported), profile names, last login, invitations/deletion stamps, roles/grants, external logins, passkeys (names and dates), 2FA material | Accounts contributor; the Identity user is deleted last |
| Catalog: `ApiTokens` (Accounts module) | Token name, created, expiry, last used, permissions, token hash | API token contributor deletes the rows; hashes are never exported |
| Catalog: `LogEntries` (Logging module) | Log messages/exceptions/properties; rows written before Stage A can contain an email | Logging contributor deletes rows carrying the user's email before the account is removed; the `Logs` retention rule removes old rows |
| Catalog: `PendingErasures` | User ids of erasures waiting on an unreachable tenant database | Removed when the erasure finishes |
| Tenant database content: `ContentNodes`, `ContentVersions`, `ChangeSets`, `PageSetSnapshots`, `RecycleBinEntries`, content type rows, `ContentRelations` | Authored content, titles/slugs, change notes, configuration JSON, zone slots, recycle-bin deleted-by, content authorship ids (`CreatedBy`/`PublishedBy`) | Content text is not automatically erased; use the redaction action for chosen text. `RecycleBinEntries.DeletedBy` is cleared; scheduled publishes are exported, and cancelled by an erase. `CreatedBy`/`PublishedBy` stay as bare ids |
| Tenant database: `EditorPresence`, `ContentActivity` (Editing Awareness) | Who has an editor screen open, committed changes, channel and times | Editing Awareness contributor |
| Tenant database: `LogEntries` (Logging module) | The log of every host's work for the tenant; as above | Logging contributor deletes rows carrying the user's email |
| Tenant database: `ContentSeedRecords` | Seed ledger hashes mapped to nodes | Redaction marks the rows `RedactedUtc` so a later seed run does not restore the text |
| Backup copies | Everything above at backup time | Not reachable by an erase: see §5 |

Personal data is exported and erased through `IPersonalDataService` (Accounts). Its contributors are listed in
[Identity and authentication §13](architecture/08-identity-auth.md#13-personal-data-export-and-erasure).

### Content redaction (history stays, chosen text does not)

The Admin **Version history** screen of any item has a **Redact personal data** action (permission `content.redact`,
granted to Admin by default, not to Editor). It replaces a literal search string (case-insensitive) with a replacement in
**every version** of the item, across all variants and states, including binned versions and history. It covers titles,
slugs, change notes, custom fields, every mapped string field of the content type (built-in and host types), string values
in configuration/metadata JSON, relation qualifiers, a page's route items, the item's routes (with the URLs of its child pages, which contain its slug) and page-history notes/state hashes, and marks the
item's seed ledger rows redacted. The action runs inside the lifecycle gate in one transaction; a route-pattern conflict
rolls the whole redaction back. The audit log names the actor, the item and the number of versions — never the searched or
replacement text. To redact the same text from several items, repeat the action on each item; media alt text, other items'
text and backups are outside one item's action. A redacted seed item is never updated by its seed file again. Details:
[Personal data redaction](architecture/27-personal-data-redaction.md).

## 2. Cookies

Every first-party cookie a module or host sets is declared in the cookie registry (`ICookieRegistry`). The Consent module's
**Cookie List** widget lists the declarations with their purpose, lifetime and category; the **Consent Banner** widget asks
for consent. Built-in declarations are in [Cookie consent §1](architecture/26-consent.md#1-cookie-registry).

The visitor's choice is stored in the first-party cookie **`wwc_consent`** (per host name; `Path=/`, `SameSite=Lax`,
`Secure` on HTTPS, one year) as the policy version and the allowed optional categories. The per-site setting
**`Consent:PolicyVersion`** (default `1`) is compared with it: raise the setting after changing the consent text or the
cookie list and every visitor is asked again. The choice is client-side only: anonymous pages remain output-cached and
shared; no server-side consent record is kept.

- **Necessary** cookies (sign-in, antiforgery, external-login correlation, the consent choice itself) need no consent.
- **Preferences** (e.g. `wwc_admin_culture`, a host's segment preview), **Statistics** and **Marketing** cookies activate
  only after the category is allowed. Withdrawing a category deletes its declared first-party cookies and reloads the page.
- A host declares its own cookies in its builder callback with `cms.AddCookie(new CookieDeclaration(...))`.

## 3. Third parties and embeds

The default CSP has no `'unsafe-inline'` for scripts and allows no third-party origin. If a host adds a third-party script,
analytics, iframe or video, it must add that origin to `Csp:Directives` **and** gate it with the consent script:

```html
<script type="text/plain" data-consent-category="statistics" data-consent-src="https://analytics.example/a.js"></script>
<iframe data-consent-category="marketing" data-consent-src="https://video.example/embed/…" title="…"></iframe>
```

Markup does nothing before consent. `consent.js` activates the allowed categories, dispatches **`cms:consent`** on
`document` (`detail.version`, `detail.categories`) and exposes `window.WebWayConsent.get()` / `open()` / `close()`.
Rich-text fields have embeds (`iframe`, `video`, `audio`, `object`, `embed`) stripped by the sanitizer; use a view/widget
for embeds and tag them as above. See [Cookie consent](architecture/26-consent.md).

## 4. Retention

The host-level `DataRetention` section controls pruning on an admin host that prepares databases, or on a
rendering-only host with `DataRetention:Enabled=true` when there is no admin host (never on an isolated render stack). `0` keeps a kind of data forever. The first run on an existing database deletes rows older than the defaults;
each rule logs how many rows it removed.

| Key | Default days | What it removes | Rule location |
|---|---|---|---|
| `DataRetention:Interval` | `06:00:00` | How often the rules run | Kernel |
| `DataRetention:Enabled` | *(an admin host only)* | Nothing by itself: whether this host runs the rules | Kernel |
| `DataRetention:RecycleBin` | `30` | Recycle-bin entries older than this, deleted for good | Kernel |
| `DataRetention:Logs` | `30` | `LogEntries` older than this, in batches, in the main database and every tenant's | Logging |
| `DataRetention:DeletedUsers` | `30` | Soft-deleted users `DeletedUtc` days after their deletion, through the erasure service (same last-Admin guard as a manual purge) | Accounts |
| `DataRetention:ExpiredInvitations` | `30` | Unaccepted invitations this many days after their link expires (`UserManagement:InvitationLifetimeDays`, default 7) | Accounts |

An invalid interval or a non-integer/negative day count stops startup. `EditingAwarenessPruneService` keeps its own short
`EditingAwareness:PruneInterval` housekeeping schedule. Serilog's `Logs/log-.txt` file sink rolls daily and keeps Serilog's
default **31 files**; the database log is pruned by the `Logs` rule. File logs and backups are outside the database rules.

## 5. Erasures after restoring a backup

A backup taken before an erasure still holds the erased data. **Keep the list of erased user ids outside the restored
database** (for example in an append-only secrets/ops record, taking the ids from the `Personal data erased for user …`
log line). After restoring a backup, for each id on the list either:

1. run the erasure again with `IPersonalDataService.EraseAsync(userId)` from the host's maintenance job — it is safe to call
   for a missing user and for an already-erased user, erases every tenant database and the catalog, and removes the
   account last; or
2. in the Admin, delete the restored account and then purge it (`Delete` → `Delete permanently`), which calls the same
   service.

A tenant database that is unreachable leaves the id in `PendingErasures`; the background retry finishes it once the
database returns, and the account stays locked until then. Logs and other copies outside the CMS database (backups, log
shipping, exports already downloaded) are not touched by the CMS.
