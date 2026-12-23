# Area 22: Scheduled Publishing

**Namespaces:**
- `WebWayCMS.Data.Services.Scheduling` — `ContentScheduleQueries` (the rule), `IContentScheduleStore` /
  `ContentScheduleStore`, `ScheduledAction`, `ScheduledActionKind`, `ContentSchedule`,
  `ScheduledPublishRule`
- `WebWayCMS.Data.Services.Lifecycle` — `UserActorScope`
- `WebWayCMS.Scheduling` — `IScheduledPublishingRunner` / `ScheduledPublishingRunner`, `IContentScheduleLookup` /
  `ContentScheduleLookup`, `ScheduledPublishingService`, `ScheduledPublishingOptions`,
  `ScheduledPublishingOptionsValidator`; `WebWayCMS.Startup.CmsSchedulingRegistration`

**Depends on:** Data (`ContentVersion`, `ContentStore<T>`), Core (write handler registry, `ContentWriteHandler`),
the lifecycle gate ([Area 20](20-content-lifecycle.md)), ASP.NET Core Identity
**Admin mode only.** A rendering-only host sees the result through the cache generation poll
([Area 18](18-caching.md)).

---

## 1. Overview

Every content version carries `PublishStartUtc` and `PublishEndUtc` (the form fields **Publication Date** and
**Publication End Date** on `BaseContentViewModel`). A background service on the admin host publishes the
current draft when its start arrives and takes the live version down when its end arrives. It does this through the
content type's write handler (`IContentWriteHandler.PublishAsync` / `UnpublishAsync`), the same entry point as the
**Publish** button. The lifecycle gate, a page's zone and route cascade, the cache bump and the lifecycle event
therefore all apply unchanged.

Values are stored in UTC but **entered and shown in the browser's local time**. The `FormDateTime` `utc` variant
(`adminwrite.utc`) renders a named hidden input holding the UTC value (`yyyy-MM-ddTHH:mm`, what posts) and a visible
`datetime-local` input with no name; `admin.js` (`initUtcFields`) fills the visible input in local time on load and
writes the UTC value back on every change, and shows the browser's time zone under the field. `adminread.utc`, the list
badges (`<time data-utc-time>`) and a "yyyy-MM-dd HH:mm UTC" time in a flash message are shown in local time too.
MCP and seed files use UTC (ISO 8601).

**Publishing an item that is waiting on its publication date schedules it** instead of putting it live: the
**Publish** button, **Save and Publish** and MCP `publish_content` answer success with
`ContentScheduleQueries.ScheduledPublishMessage` ("Scheduled: goes live at …") and publish nothing
(`ScheduledPublishRule`, an [`IContentPublishRule`](20-content-lifecycle.md#store-hooks) that answers a *deferred*
refusal: `ContentWriteHandler.PublishAsync` reports it as a success before the type's `PublishCoreAsync`, and
`ContentStore.PublishAsync` refuses the same version as a backstop for direct callers). To publish at once, clear the date. The test is
`ContentScheduleQueries.IsPendingStart`, the in-memory form of the start rule below.

## 2. What Counts as a Schedule

The dates are copied onto every new version, and they also serve as display dates (the Article widget shows and
sorts by the publication date). A date is therefore a schedule only when it was still in the future when it took
effect. `ContentScheduleQueries` holds the rule in one place:

| | Due when |
|---|---|
| **Publish** | the default variant's **current draft**, `State` Draft, InReview or Approved, never published (`PublishedUtc` null), `PublishStartUtc > CreatedUtc` (in the future when saved) and `<= now`; node not deleted |
| **Unpublish** | the **live** version, `PublishEndUtc > PublishedUtc` (in the future when it went live) and `<= now`; node not deleted |

Consequences:

- A back-dated publication date never publishes anything. Neither does a date copied forward onto a later edit,
  or a restored version's old date.
- An item in the recycle bin is never due ("node not deleted"). Restoring it mints new drafts, so a date that passed
  while it was binned does not fire; a date still in the future stays due.
- A schedule publishes a version **at most once**. A version that was taken down, by its end or by hand, is not put
  back by its old start. `RevertPublishAsync` (a publish whose follow-up step failed) clears the version's
  `PublishedUtc`, so a scheduled publish that was rolled back stays due.
- **The current draft at due time goes live**, edits made after scheduling included (for a page, with every pending
  zone item, like a click on Publish).
- An end on a draft applies once that draft is published: only the live version's end is read.
- **A type that needs approval** ([Area 24](24-permissions.md#10-review)) goes live only from an approved draft: until the
  draft is approved the scheduled publish is refused and stays due, so it goes live at the first run after the approval.
- **A publish whose end has already passed is refused** (`ScheduledPublishRule.ExpiredEndDateMessage`), on every path
  (admin, MCP, page cascade, scheduler). Clear the end date or set a later one.

The pending schedules (the same conditions with `> now`) feed the admin list badges: **Scheduled · {date}** for an
item that is not live, **Live · Update scheduled {date}** for a live item's draft, and **· Ends {date}** for a live
version due to come down (`_StatusBadge` → `IContentScheduleLookup`, one query per request).

## 3. Permissions

Setting a schedule lets the CMS publish later, so it is checked twice:

0. **At save, always:** the end date must be after the publication date (`EndBeforeStartMessage`, field error on
   the end date).
1. **At save.** `ContentWriteHandler.SaveUpsertAsync` refuses a save that sets or changes the publication date or end date
   to a **future** value unless the actor passes the gate for `Publish` on the item
   (`IContentLifecycle.AuthorizeAsync`). The error is on the field: `ScheduleDeniedMessage`. Past and unchanged dates
   are not checked. This covers the admin UI, MCP and the seeder (the system actor is allowed).
2. **At fire time.** The scheduler acts as **the user who set the date**: the `CreatedBy` of the oldest version in the
   unbroken run of versions, back from the scheduled one, that carry the same date
   (`IContentScheduleStore.FindSchedulerUserIdAsync`). A later edit that keeps the date does not change who it fires
   as. The user's principal comes from `IUserPrincipalSource`, so their **current** roles apply, and it runs
   inside `UserActorScope.Begin(principal)`. `HttpContentActorContext` and `HttpContentUserContext` read that scope
   before the request, so the gate sees that user, and `PublishedBy` and the change set record them. A missing,
   locked-out (soft-deleted included) or email-unconfirmed user means the schedule is skipped. A date written by the
   system (`CreatedBy` null, e.g. seeded content) runs as the system. **Erasing a user cancels the scheduled publishes they set**
(their `PublishStartUtc` / `PublishEndUtc` dates are cleared) and the admin user screen lists them before the purge is
confirmed, so a schedule never stays due as a missing user.

## 4. The Runner and the Service

`ScheduledPublishingRunner.RunOnceAsync` (a singleton) makes one pass per site, in that site's `ISiteScope`. A site whose pass
fails does not stop the others; the failures are thrown together at the end. Each pass:

- reads up to `BatchSize` (100) due schedules, plus one per schedule already known to fail, so failures never starve
  the rest. Unpublishes come first, then publishes, each earliest first. Reads are that site's;
- runs each one on a **fresh DI scope**, so a failed write's change-tracker state never reaches the next one;
- skips a type with no admin handler or with `SupportsPublishing == false`;
- logs every success (Information). A refusal or failure is logged as a Warning **once per version and kind per
  process**, and stays due: it is retried every run, and a later success clears it.

`ScheduledPublishingService` (a `BackgroundService`) runs the runner once at start, which catches up on what fell due
while the host was down, then every `PollInterval`. A failing run is logged and skipped.

Several admin instances need no lock: a racing second publish finds the version already live (success, no change)
or fails as stale.

## 5. Configuration

`"Scheduling"` section (`ScheduledPublishingOptions`, validated at startup):

| Key | Default | |
|---|---|---|
| `Enabled` | `true` | false registers no background service (the badges still show pending schedules) |
| `PollInterval` | `00:01:00` | 5 s – 1 h; an item goes live or comes down within one interval of its date |

The `WebWayCMS.Scheduling` module registers it on an admin host. Two filtered indexes,
`IX_ContentVersions_PublishStartUtc` / `IX_ContentVersions_PublishEndUtc` (`WHERE … IS NOT NULL`), keep the poll cheap.
