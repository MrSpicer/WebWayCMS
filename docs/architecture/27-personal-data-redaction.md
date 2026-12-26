# Area 27: Personal Data Redaction

**Namespaces:** `WebWayCMS.Data.Services.Redaction` — `IContentRedactionService` / `ContentRedactionService`,
`IContentRedactionHook`, `RedactionRouteRewriter`, `RedactionText`; `WebWayCMS.PageHistory` — `PageHistoryRedactionHook`

**Depends on:** the lifecycle gate ([20](20-content-lifecycle.md)), permissions ([24](24-permissions.md)), CMS routes
**Consumed by:** the admin's Version history screen. MCP has no redact tool, on purpose: the action can't be undone, and the text
would pass through an AI client.

---

## 1. What it is for

A name or an address typed into content stays in every old version of the item. Redaction replaces a chosen text in the whole
history of **one item** and keeps the history itself. For more than a text, delete the item for good instead.

## 2. The exception to "a version is never rewritten"

Every other write mints a new version. A redaction changes the existing `ContentVersion` rows, and their content type rows, in
place: same ids, same version numbers, same dates and authors, in every culture, segment and state. A new version would leave
the text in the old ones. Nothing else may do this.

It runs through `IContentLifecycle` as `ContentLifecycleAction.Redact` and needs `content.redact` on the item (Admin by
default). An item in the recycle bin must be restored first.

## 3. What is replaced

The search is literal and ignores case. The text to find and its replacement are at most 500 characters each.

| Replaced | How |
|---|---|
| Title, change note, custom fields, relation qualifiers | text |
| Slug | text, then normalized as any slug |
| The content type's string fields | text; string values only in a field whose name ends in `Json` |
| A page's route items, their history included: link text and explicit patterns | text; in a pattern, a replacement that isn't plain URL text becomes a slug |
| The item's own CMS routes | §4 |
| Page history notes, and the state hash of each snapshot that captured one of the versions | `PageHistoryRedactionHook` |

Technical fields (component, controller and view names, culture, segment, content type key) keep their value.

A page's route items need no rights of their own: they follow their page. Left as they were, the next publish would write the
text back to the routes.

**Not touched:** other items, the page's widgets and child pages included (repeat the action on each; an image's alt text is on
the image's own Version history screen); image files; explicit routes of other items; seed files; log files; database backups.

## 4. Routes

Of a derived page URL only the last segment, the page's slug, changes; of a widget's URL only what follows the page's. The URLs
built on them move along: child pages at every depth and the widgets on those pages. No other route is touched, whatever text it
holds. A route row's technical JSON (controller, constraints, tokens) is left alone: no editor writes it. When a new URL is taken, the action is refused and everything is rolled back.

## 5. Page history, caches and the seed ledger

- Snapshot hashes are computed again, so an old snapshot still compares equal to the same state. A comparison with an old
  snapshot shows the replacement.
- The change is recorded as `ContentChangeKind.Redacted`. The save goes through `SaveChanges`, so the public caches are evicted
  at commit on every host, as for a publish.
- The item's seed ledger rows get `RedactedUtc`. Every later seed run skips the item, in all its variants, so it can't write the
  text back, and nothing clears the mark. To change a redacted seed item, edit it in the admin or give it a new seed id.

## 6. All or nothing, and the log

One transaction covers all of it. The log names the content type, the item, the number of versions and the user's id, never the
searched text or its replacement. A restored backup brings the text back: keep a list of the redacted items outside the database
and repeat the action ([GDPR guide](../gdpr-guide.md)).
