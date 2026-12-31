# Area 23: Content Variants

A content item can have one variant per language (culture) and segment, each with its own versions and publish state.

**Depends on:** [Data Tier](01-data-tier.md), [CMS Routing](03-page-routing.md), [Sites](19-sites.md),
[Content Relations](17-content-relations.md), [Caching](18-caching.md)

---

## 1. Overview

The CMS ships the mechanism and the culture axis; a segment axis comes from a module (`IContentVariantAxis`). A variant
is `(Culture, Segment)`, both already columns on `ContentVersion` (`""` = the site's default culture / default
segment, so existing data needs no migration). Every variant has its own versions, drafts, publish state and page
history.

## 2. Site Cultures

**Site cultures** (`SiteCultures`: `Culture`, `IsDefault`, `IsPublic`, `Order`): enabled languages from the seed
`site` block `"cultures"`, synced at boot. A culture declared `"public": false` is **admin-only**: usable in the
admin and `/_preview?culture=`, but no URL prefix (a prefixed request is a 404), no `hreflang`, and never a fallback
for another public culture. The default culture is always public. Changing an existing default culture is refused with a warning (the old default keeps
the `""` variant; the requested tag is enabled as a prefix). The default culture maps to the `""` variant and its URLs
are bare; each other culture is a URL **prefix** (`/fr-ca/about`). `ISiteContext.Cultures` answers the
current site's from `ISiteRegistry`'s memory (no per-request query); MCP `list_sites` reports them. Enabling a
culture whose tag is already a route's first segment is refused with a warning. A write variant's culture is validated
against them (`SiteCultures.ResolveVariantCulture`): the default culture's own tag maps to the bare `""` variant, an
enabled non-default tag is kept, and an unenabled tag is ignored (admin filter), a protocol error (MCP) or a skipped
seed item — never a version the site cannot read.

## 3. Read Fallback

**Read fallback** is one ordered chain (`ContentVariantChain`): requested culture → enabled public parents
(`fr-ca` → `fr`; an admin-only culture is never a fallback) → default, always ending default, so a missing
translation never 404s. `IContentReadContext.Variants` carries it; a
single-entry chain keeps the old exact SQL. A **page-history snapshot** read pins the nodes its entry governs to the
captured version ids and reads every other node as *published in the request's chain* — so a translated entry's
preview renders its untranslated layout, widgets and related content exactly as the live `/{culture}` URL does,
instead of dropping everything that has no version in that culture. The preview reads in **the entry's own culture
and segment** (the transformer pins them, whatever the admin selected), and the chain starts with a pinned segment, so a
segment entry's captured widgets render. **Discard** and **revert** in a translation give a widget that was live there
only through its fallback the fallback's live content back instead of taking it off the page. A widget the translation
had a version of its own of in the target state (published, for a discard; created no later than the entry, for a
revert) was removed there, so it stays an inactive draft.

## 4. Writes

**Writes** are stamped by the ambient `IContentVariantScope` (default unless an admin switcher/MCP/seeder opens one);
a request can also pin it on `HttpContext.Items` (`ContentVariantScope.ItemKey`, the `?culture=` preview). **A variant
starts inside its first save:** `ContentStore.SaveDraftAsync` on a node with no current draft in the write variant
takes a baseline: the current draft of the variant the saved entity was read in when that is a non-default variant
the write variant falls back to (`ContentVariantFallback`: culture without segment → enabled parent cultures → default;
the zone editor edits the `fr` widget it shows in `fr-ca`), else the current draft of the **first fallback that has
one** (a form maps a fresh entity that names no variant; the edit form and its Start-from picker showed that same draft,
and an item that exists only in `fr` can be saved in `fr-ca`). Relations are carried, the baseline's draft is untouched,
and the store mints the variant's
first version ("Variant created", numbered after any older versions of that variant, else 0, reported as `Created`),
so a refused save never leaves a half-started translation. **A translation is checked against its own versions only:**
the first save is never checked against the baseline, so an edit of the default language (in another tab, by someone
else) cannot refuse a new translation. A form that starts one posts `ContentVariant.NotStartedVersionNumber` (-1), which
a draft of the translation created meanwhile never matches, so two tabs starting the same translation still conflict.
Zone item pre-checks use the same rule (`VariantVersionCheck.IsStale`: a version read through the fallback never makes
the write stale). The lifecycle gate fills `ContentOperation.Variant` from
the write scope when a caller names none, so every guard and event sees the variant.

## 5. Invariant Fields

**Invariant fields** (`[Invariant]` + `InvariantFieldMap`, Data) are owned by the default variant: a non-default read
overlays them from the default version in the same mode; a non-default save keeps them. Containments (except `Zone`
placement/`IsActive`, which vary) are invariant, as are registered `InvariantRelation`s (e.g. a page's
`config.PageLayoutNodeId`). Reference/Owned relations (`config.*`, `RouteIds`) vary. `IContentRelations` target reads
apply the same rule: in a translation `GetTargetsAtReadContextAsync` and the current-draft target reads take the
default-owned rows from the default version in the same mode (a snapshot: the captured default version, else the
published one), so a widget inheriting through a relation follows an item moved in the default language.

## 6. Routes

**Routes are per culture** (`CMSRoutes.Culture`, unique `(Culture, Pattern)`): publishing a culture-level variant (the
default or a translation) projects its culture's rows.

**Segment variants share their culture's URLs:** they never project, unpublish or delete route rows, so publishing or
unpublishing a segment (the whole page, or individual zone items through `PublishZoneItemsAsync`, as the seeder does)
leaves the culture's page and widget routes untouched. Publishing a translated page also
registers the widget routes of the translated page's live widgets from its fallback chain (an untranslated Article
widget gets its translated-page URL). Publishing the page in the default culture does the same for each culture in which the page has its
own published URL and shows the default's version of the widget, and removes those rows with the widget. A culture with its own published
version of the widget is left alone: its rows follow that version.

**Slugs vary per culture:** a translated page's Derived route gets its culture's row from the translated slug even
when the route item itself is not translated (the default's route item supplies mode, order and navigation name;
nothing is published on it), and the re-projection of live descendants does the same; an untranslated **Explicit**
route gets no row (the transformer falls back).

**Slugs are unique per culture** (`ContentWriteHandler.IsSlugTakenAsync`: page siblings, articles globally): in culture C
an item answers to its C slug, else its default one; a save in C is checked in C, a default-language save in the
default culture and every culture the item is not translated in.

Pattern availability (`IsPatternAvailableAsync`, `UpsertAsync`) also checks cultures whose fallback chains overlap, so
an explicit row in one culture cannot shadow another page's fallback URL in that culture (same owner/route node across
cultures is allowed). A rebuild/unpublish deletes only the write culture's rows (a default-culture rebuild never
removes a translation's URL; only a hard delete removes every culture's rows). A default rename also re-projects a
translated descendant whose parent had no row in its culture, and re-derives the affected cultures' widget rows (never
creating a translation). A translation's **first** publish whose Derived row differs from the default row its children
derived from (a translated slug) re-projects its live translated descendants too, and **unpublishing** a translation
re-projects them from the default row again (`/fr/journal/article` → `/fr/blog/article`). The unpublish, the row
deletes and the descendants' moves run in one transaction: a child row that cannot move rolls the whole unpublish back
(the page stays live). Afterwards the culture's widget rows on each moved child are re-derived (only widgets that
already have a row there); a failure there is reported, the unpublish stands.

`CMSRouteTransformer` strips an enabled non-default **public** prefix and matches the chain in one pass — a literal pattern beats
a parameterized one in any culture, then the requested culture and its fallbacks in rank order, then the route's
`Order`; a row outside the chain is never considered. A reserved path behind the prefix is a 404, and
`ICmsLinkBuilder` never prefixes a reserved path (`/wadmin`, `/_preview`, `/Identity`, `/api`, `/mcp`; one shared
`CmsReservedPaths` check in Data).

`ICmsLinkBuilder` builds public links with the culture prefix — never for an **admin-only** culture, whose pages answer
only at the bare URL (so links in its `/_preview?culture=` stay reachable); `PageHeadBuilder` emits `hreflang` alternates for
**every enabled public culture** (an untranslated page renders its fallback under the culture's prefix, which tells a visitor
the page is not translated rather than redirecting them) — each culture's own row, else the default row behind its
prefix — plus `x-default` (the default row).

On a widget route (an article under the page) the routable widget reports its route values per variant culture
(`WidgetRouteAlternates.Set` on `HttpContext.Items`, Core `Linking/`; the Article widget reports each culture's
published slug via `IArticleReader.GetPublishedSlugsAsync`), and each culture's widget row (else the default row) is
filled with its chain's first reported values (`WidgetRouteAlternates.Fill`); a widget that reports nothing gets no
alternates. A widget that renders after the head (a page layout zone) is resolved before it renders
(`IRoutableViewComponent.ResolveRouteAlternatesAsync`, Article looks up its published slugs) or falls back to the
matched route values for the current culture. The `/wadmin/cmsroutes` list shows each row's culture, and editing a
manual row keeps it in its own culture.

## 7. Caching

**Caching varies by the chain key** (output cache `variant` and the data cache key), and a publish in any variant
bumps the generation. The `?culture=` and `?segment=` preview query pins the whole variant for the request.

## 8. View Localization

**View localization** (both modes): `CmsLocalizationRegistration` calls `AddLocalization` (`ResourcesPath =
"Resources"`) and the pipeline calls `UseRequestLocalization` **after** `UseRouting`. `CmsRouteCultureProvider` reads
the culture the transformer recorded in `CmsRequestCulture.ItemKey` (or the site's default culture when a request is
bare), so the view language matches the content language; it also lazily adds that culture to the framework's
`SupportedCultures`/`SupportedUICultures` (which the middleware would otherwise compare against the server's culture
and discard). The framework query/cookie/Accept-Language providers are removed, and a host adds its own providers
through `Configure<RequestLocalizationOptions>` after `AddWebWayCms*`. `/wadmin` and `/Identity/Account/Manage` and
`/Identity` use the admin's selected culture as the **UI culture only** (`AdminCultureSelection`; formatting stays
invariant); with no selection `/wadmin` and `/Identity/Account/Manage` stay neutral (English). The CMS's own
public strings (the Article widget's "not found" text, the Error page, the login links) use the package localizer
(`CmsViewLocalizer<TPackage>`); English is the neutral resource. They ship in French, Spanish and Simplified Chinese,
like the admin and Identity pages: see [09-cms-presentation](09-cms-presentation.md#7-localization).

## 9. Variants API

`delete_variant` distinguishes a missing variant from a live one (`IContentStore.DeleteVariantAsync` returns
`ContentWriteResult`). A deleted translation goes to the recycle bin as an entry of its own: its versions are tagged
(`RecycleBinEntryId`), lose `IsCurrentDraft` and drop out of version history, `GetVariantsAsync` and the variant lookups,
while version numbers still count them. Restoring it brings it back as an unpublished draft; a translation started again
meanwhile blocks that ([17 §5](17-content-relations.md#recycle-bin)). Segment values (admin `?segment=`, MCP, seed, store backstop) are trimmed, limited to 64
characters, and a non-empty segment must be listed by the registered `segment` `IContentVariantAxis` (no segment axis
means no non-empty segment). Changing the seed's default culture is refused with a warning (see [Site
Cultures](#2-site-cultures)).

## 10. The Admin's Selected Culture

**Admin selected culture** (admin mode): `AdminCultureMiddleware` (after `UseAuthentication`, before `UseRouting`)
reads the `wwc_admin_culture` cookie for `/wadmin`, `/api` and `/Identity`, validates it against the site's enabled
cultures (`AdminCultureSelection`), records the selection and on `/wadmin`/`/api` sets `CmsRequestCulture` and the
write variant before routing (so the Dashboard loads the selected culture). The navbar dropdown posts to `POST
/wadmin/culture` (antiforgery, enabled cultures only, local `returnUrl`; item screens return to their version history,
lists drop the segment; shown on every admin screen, hidden on one-culture sites; names are in the language itself,
with the region when regional variants share a language, e.g. `Français (Canada)`). Switching culture only rewrites
real content-type edit screens to version history; a CMS page path such as `/wadmin/users/edit/{id}` stays on its
screen.

**View Site** opens the selected culture's home. `ContentVariantScopeFilter` (admin surfaces only: `/wadmin` and
`/api`) resolves posted/query culture, then the cookie, then the default; a route-transformer pin
(`ContentVariantScope.PinnedItemKey`) is never overruled. `_VariantHidden` and the `content-variant-culture` meta tag
always name the culture (the default's own tag for the default variant), so an older tab never saves into the language
another tab selected; a post-save redirect keeps `?culture=` only when the posted culture differs from the cookie
(`AdminCultureUrls`). Admin links carry no `?culture=` (`/_preview` links still do); the segment stays on one item's
own screens (edit, create, history, zone editor) and is dropped by every link to a list. `_LayoutAdmin` sets `<html
lang>` from the UI culture.

## 11. Admin Variant Switcher

**Admin variant switcher** (admin mode): a link row per registered module `IContentVariantAxis` (e.g. the TestHost's
segment axis; the culture axis is hidden, since the navbar dropdown selects it) above every content edit form, the
page/layout zone editor and the version history. `_VariantHidden` round-trips the variant on every POST (save,
publish/unpublish, discard, restore/delete version) and `_DeleteConfirmModal` carries it too. Version history is
filtered to the selected variant, and its "latest"/title are recomputed per variant
(`VersionHistoryViewModel.RestrictToVariant`: version numbers count up separately per language). The Pages/Articles
lists and the children panel show a "translations" tag, built from **one batched** `IContentVariantLookup` read per
list (not a version-history read per row). **Every translatable list** (Pages, Articles, Article Lists, Content
Blocks, Images, Page Layouts, the children panel) reads its rows along the fallback chain: a row whose shown draft is
the item's fallback is dimmed (`admin-row-fallback`), tagged "Not translated" (or "Showing fr", `_RowVariantTag`/
`RowVariantModel`), and offers **Translate** (the edit form with its Start-from picker) instead of a publish toggle,
status badge or delete — the row models carry the shown draft's variant (`PageTreeNode.SourceCulture`/`SourceSegment`,
`ArticleItemViewModel`, `RelatedChild`). Picker entries name it in their title ("About — Not translated",
`VariantRowLabels.FallbackSuffix`); the children panel reads through
`IAdminCrudHandler.GetRelatedChildrenInChainAsync` (MCP's `list_children` keeps the plain
`GetRelatedChildrenAsync`). The Pages list's View link opens the page in the **selected culture's** URL
(`PageTreeNode.ViewUrl`: that culture's route row — its translated slug — with the culture prefix, the default
pattern under the prefix for a page live only through the fallback; the bare pattern in the default culture and in an
admin-only culture, whose prefix is a 404). A
list's per-parent child counts follow the chain read too (`CountCurrentDraftsByRelationInChainAsync`), so an
article list's number matches what its chain-read page shows. Restores (admin history and the zone editor)
run in the **restored version's own variant**: the stale check compares against, and the write edits, that
language's draft — matching `ContentStore.RestoreAsync` — whatever the caller's selected culture was. A **language status strip** (`VariantStatusStrip` view component, from
`GetVariantsAsync`) replaces the switcher's culture row on the edit form, the version history and the zone editor:
one button per enabled culture with its state for the item ("English: Live · Français: Draft · Español: Not
translated"), posting the selected-culture change and staying on the item. The zone editor draws both as versions of
the item: the strip as tabs (`tabs`, which post `stay` so the editor stays open; elsewhere a language change lands on the
item's version history) and the segments as pills with their state in the selected language (`segmentStates`, from
`VariantItemStates.SegmentsAsync`). The shared page header
(`_AdminPageHeader`) tags the culture being worked in (`_CultureTag`), the translations tag lists cultures only,
and `_SegmentsTag` names an item's segments by its axis labels. A create form in a non-default variant shows the
notice that the item is created in that language only, with a link to the same form in the default language. The edit
form of a not-yet-translated item offers a **Start from** picker
(`?from=`: a version of **the language the row showed** — the first variant of the write variant's fallback chain
that has a draft, `fr-ca` → `fr` → default — preselected the latest published, else the current draft, or `blank`,
which empties the text fields, `VariantStartingContent`; an item that exists only in an intermediate language still
opens with its text). In a translation the fields the default owns
(`IAdminCrudHandler.GetDefaultOwnedFieldsAsync`: `[Invariant]` members and containments) render **locked**
(`<form-fields>` `LockedPropertiesViewDataKey`: the control inside an `inert` wrapper, so its value still posts, plus
an "Edit in the default language" link that drops both culture and segment). **Lists and pickers fall back along the
variant chain** (`ContentStore` fallback-chain reads): entity pickers include untranslated items (so an untranslated
current value survives a save), the Pages admin list roots are the fallback chain's root pages and its subtrees
include translated children of untranslated parents. Reordering a parent's children is default-variant-only (the UI hides the controls and the model refuses
it), since containment order is invariant. Deleting in a non-default variant deletes only that translation/segment
(matching MCP), with the confirm dialog saying so — except for a handler whose delete **removes** the item
(`IAdminCrudHandler.DeleteRemovesItem`: content zone items), which removes it in the selected variant (an inactive
version there, copied from the fallback it showed) instead; deleting a zone item's translation is MCP `delete_variant`.
Otherwise, unless it was the item's **last** remaining variant: then the
normal node delete takes its place (the relation engine's containment/reference checks and cascade apply, and a
refusal leaves everything intact), so no node is left behind with no version the admin can no longer see; the flash
says the item itself was deleted (`IAdminCrudHandler.LastVariantDeletedMessage`). Version history of an untranslated
widget falls back to its parent/default culture's versions instead of 404ing.

**A page or page layout with no version in the selected variant** (an untranslated row's **Edit zones**, or a segment
picked in the editor's switcher) opens a notice instead of the editor: its zones belong to that version, so the notice
offers **Translate page** (or **Create segment version**), the edit form with its Start-from picker. An item missing
in the default variant too is a 404.

**The zone editor in a translation shows what its visitors see**: each item from the first variant of the visitor
chain that has a draft (`fr-ca` → `fr` → default, `ContentVariantFallback`; `PageZoneTree.CurrentDraftItems` via
`CurrentDraftsIn`, the zone service's and `ContentZoneModel`'s item reads; `OwnCurrentDraftItems` is the variant
alone, for pending changes and page-set history). Editing, removing, moving or reordering a fallback widget copies
**the draft shown** into the translation through the store's first save (the fallback's widget is untouched), so a widget that exists only in `fr` is editable in `fr-ca`, and a new item's ordinal counts
every chain variant's items. Admin redirects and the zone editor/history links keep the variant
(`AdminVariantUrls`/`_VariantHidden`), so an action does not silently return the editor to the default language. AJAX
calls (`window.WebWayAdmin.request`) forward the screen's variant from the layout's `content-variant-*` meta tags. The
widget configuration form (`/wadmin/widgets/registry/{name}/form`) follows the selected variant despite the `widgets`
handler being culture-neutral, so its "Inherit from parent" choices come from the edited language (`WidgetAncestry` reads
items and pages along the write variant's fallback chain, and `IContentRelations`' current-draft target reads fall back
along it too, so zones — default-variant content — and untranslated containers still resolve); zones and their
ownership are default-variant content, so zone names/filters (the zone items list and page history) read them in the
default variant, and the page/layout zone editor's Published flag checks the selected variant only. Axis options
(`IContentVariantAxis.GetOptions`) are always read through `ContentVariantAxes.GetOptions` in the default variant scope,
and the switcher always shows an axis whose current value is not the default (so a segment can always be left).

**Culture-neutral screens** (`IAdminCrudHandler.IsCultureNeutral`: `widgets`, `pagetypes`, `contenttypes`,
`formcomponents`, `cmsroutes` and `contentzones`, plus the single-zone editor) stay in the default variant whatever
was selected and show no per-item language UI (`AdminCultureNeutral`). The navbar around them still follows the
selection: the language dropdown is there (switching stays on the screen), and the admin menu
(`RouteNavigation` with `AdminRoutes`) picks its page names by the selected culture's fallback chain, not the
screen's content culture.

## 12. MCP

Content/child/version/page-history tools take optional `culture`/`segment` (the write/read variant, validated against
the site's enabled cultures); `update_content`/`update_child` start a missing translation from the first fallback's current
draft (`fr-ca` → `fr` → default; inside the save, so a refused update creates nothing), and `delete_content`/`delete_child`
with a non-default culture delete **only that translation** (a content zone item is removed in that variant instead) —
unless it was the item's last remaining variant, when the normal node
delete runs instead (see [§11](#11-admin-variant-switcher)). `create_variant` starts a variant
(optionally from a default version) and `delete_variant` removes one; `get_content_state` reports each variant's state
(`ContentVariantSummary`). The variant tools delegate to
`IAdminCrudHandler.CreateVariantAsync`/`DeleteVariantAsync`/`GetVariantsAsync` (implemented by `ContentWriteHandler`).

## 13. Unpublishing a Translation

**Unpublishing a translation** (page or page layout, or deleting it: `ContentWriteHandler.OnVariantDeletedAsync`) also
unpublishes that variant's live zone items (`IContentZoneService.UnpublishRootZoneVariantAsync`; a no-op in the
default variant, whose items an unpublished root hides), since the root falls back to the default one; a republish
puts them back.

The Dashboard covers the selected culture: `IContentOverviewService.GetVariantCountsByTypeAsync` counts the items
with a version there (live/pending in their own state) plus **"n not translated"** (the default variant's items with
none there; the cards' `ContentTypeCounts.NotTranslated` — shown even when nothing of the type is translated), and
`GetRecentlyChangedInVariantAsync` lists that language's edits only. The Recent Changes widget's
`IncludeEveryLanguage` checkbox (`DashboardRecentChangesConfiguration`, default **off**) widens the list to every
language's changes; `RecentContentItem` carries the draft's culture/segment, the row shows the tag, and a change in
another language than the selected one carries that language's `?culture=` in its Edit link (the same query-culture
machinery a preview link uses) with the segment appended. The default variant keeps the whole-item counts
(`GetCountsByTypeAsync`).

## 14. Seeding

A seed item may set `culture`/`segment` (the culture must be enabled on the site) and, to translate an existing item,
`variantOf: "@seed:…"` (the default item's node) or a **raw node id**; it starts from the default's current draft and
overlays its fields. The variant starts inside the ordinary save (no pre-created "Variant created" version; a save
refused by validation leaves none behind). A seed document may set `"cultureMatch": "language"`: its items' cultures
then match by written language (`fr` applies to `fr`, to each enabled French culture that cannot already fall back to
it — e.g. `fr-ca` when `fr` is admin-only — and to the bare variant on a French-default site; `zh-hans` never applies to
a Traditional Chinese culture), and are skipped quietly when the site enables none — so the
CMS's own translated seed files apply wherever their language is enabled. A segment must be listed by the `segment`
admin variant axis and fit 64
characters. `@seed:` references resolve through the default ledger row, else any variant's row, so an item that exists
only in a non-default language still resolves. `ContentSeedRecords` is keyed by `(SeedId, Culture, Segment)`
(migration `AddVariantToContentSeedRecords`), and a page's `publish`/zone items publish in their own variant. The
rendering chain falls back, so an untranslated page keeps its default URL.
