# Area 28: Content API

**Namespaces:**
- `WebWayCMS.ContentApi` (package `WebWayCMS.ContentApi`): the management API. `ContentApiModule`, `ContentApiOptions`,
  `ContentApiPermissions`, `ContentApiController` and the endpoints below it, `ContentApiRequestFilter`, `ContentApiAuthenticationHandler`
- `WebWayCMS.ContentDelivery` (package `WebWayCMS.ContentDelivery`): the delivery API. `ContentDeliveryModule`,
  `ContentDeliveryOptions`, `ContentDeliveryController`, `IContentDeliveryReader`, `IPageDeliveryReader`, `PageDeliveryRules`,
  `DeliveredFieldReader`, `AnonymousFieldAccess`

**Depends on:** Core (`IContentOperations`, the form metadata), Routing (`ICmsUrlMatcher`), Accounts (API tokens; management only)
**Consumed by:** programs outside the CMS, the admin's own scripts, public front ends

---

## 1. Two APIs

| | Management API | Delivery API |
|---|---|---|
| Path | `/api/content` | `/content-api` |
| Does | reads drafts and versions, every write | reads published content |
| Callers | an API token, or the admin's sign-in cookie | anyone |
| Hosts | admin hosts | every host, rendering-only and isolated ones included |
| Off by default | token calls (`ContentApi:Enabled`) | everything (`ContentDelivery:Enabled`) |
| Cached | never (`no-store`) | in the output cache |

Neither has code per content type: a host's own type works in both as soon as it is registered.

> **Turning the delivery API on returns the published items of every content type to anyone**, a host's own types included, unless
> the type or field opts out ([§8](#8-what-is-delivered)). Check your own types first.

---

## 2. Management API: calling it

```http
PATCH /api/content/items/articles/5b0c…?culture=fr
Authorization: Bearer wwc_…
If-Match: "7"

{ "title": "Bonjour" }
```

```http
200 OK
ETag: "8"

{ "id": "5b0c…", "versionNumber": 8 }
```

The endpoints are thin calls to `IContentOperations` ([Area 6 §12](06-admin-crud-framework.md#12-content-operations)), as the MCP
tools are, so both follow the same rules. `{type}` is a content type key.

| Method and path under `/api/content` | Does |
|---|---|
| `GET /types`, `GET /types/{type}` | Content types and what each supports; a type's fields |
| `GET /types/{type}/registry`, `GET /types/{type}/registry/{name}` | Its widgets or page types; one entry's settings |
| `GET /types/{type}/lists/{key}` | A secondary list |
| `GET /items/{type}` | One page of items (`skip`, `take`) |
| `POST /items/{type}` | Create |
| `GET`, `PATCH /items/{type}/{id}` | An item's fields; change the fields sent and keep the rest |
| `DELETE /items/{type}/{id}` | To the recycle bin; with a culture other than the default, only that translation |
| `GET /items/{type}/{id}/state` | Draft and published state, per variant |
| `POST /items/{type}/{id}/publish`, `…/unpublish`, `…/review` | Publish or schedule; unpublish; `{ action, reason? }` |
| `POST /items/{type}/{id}/variants` | Start a translation: `{ culture, segment?, sourceVersionId? }` |
| `DELETE /items/{type}/{id}/variants?culture=&segment=` | Delete one translation |
| `GET`, `POST /items/{type}/{id}/children/{childType}` | Children by position; create one (`relation` picks one of several) |
| `PUT /items/{type}/{id}/children/{childType}/order` | `{ orderedIds }` |
| `POST /items/{type}/{id}/move` | `{ parentType, parentId, position?, expectedVersionNumber?, relation? }` |
| `GET /items/{type}/{id}/versions`, `GET /items/{type}/versions/{versionId}` | Version history; one version's fields |
| `POST /items/{type}/versions/{versionId}/restore` | `{ expectedVersionNumber? }` |
| `DELETE /items/{type}/versions/{versionId}` | Delete one version |
| `GET /recycle-bin`, `POST /recycle-bin/{entryId}/restore` | The bin; `{ newParentId?, toTopLevel? }` |
| `DELETE /recycle-bin/{entryId}`, `DELETE /recycle-bin` | Delete one entry, or every entry, for good |
| `GET /openapi.json` | The OpenAPI document, for whoever may call the API |

- **Language.** `?culture=` and `?segment=` pick the variant. Without them it is the default one, whatever language the admin's cookie
  names. An unknown one is a 400.
- **Fields** are a plain object with the names `GET /types/{type}` lists. An unknown name is a 400 with a hint; `null` clears a field.
- **The item is the one in the URL.** A `nodeId` in a `PATCH` that names another item is a 400, and so is any `nodeId` in a create: leave it
  out of a body copied from a `GET`. An id of another type than `{type}` is a 404.
- **A widget is active only when it says so:** send `"isActive": true` when creating a `contentzoneitems` item. Without it the item is
  saved, but no page shows it.
- **A write answers** the item's id and its version number now: 201 with a `Location` for a create, 204 for a new order.
- **Hidden fields.** Fields the caller may not view are empty and named in the `X-Hidden-Fields` header. Leave them out of a `PATCH`;
  sending the empty value back would be a change.

---

## 3. Management API: versions and conflicts

The `ETag` of an item is the version number of its current draft in the selected variant. `If-Match` works on `PATCH`, move and
version restore: the write is refused with **412** when the item has changed since. `expectedVersionNumber` in the body does the same
and answers **409**; when both are sent and differ, that is a 400. On any other write `If-Match` is a 400, because nothing would check
it. Neither is required.

A write answers with the version number it left the item at, also when somebody else saved again before the answer was sent: the next
`If-Match` with it is then refused. The store reports that number to the `SavedVersionScope` that `IContentOperations` opens around
the write; a write handler that does not save through `IContentStore` calls `SavedVersionScope.Report` itself, or the number is read
after the write. In the list of an item's versions, `currentVersionNumber` is the selected variant's current draft, which a restore can
expect.

A version restore writes in the restored version's own language and segment, whatever `?culture=` says; the version number and `ETag` it
answers are that variant's.

---

## 4. Management API: errors

Errors are problem documents (`application/problem+json`): the message in `detail`, a field's message in `errors`. The texts are
for programs, so they are always English. A failure's kind (`ContentFailureKind`) decides the status, never its text:

| Status | When |
|---|---|
| 400 | An unknown field, a validation or relation error, an unknown culture; something the type does not support; `If-Match` where nothing checks it; a cookie write without the antiforgery token |
| 401 | No sign-in, or a token that is unknown, revoked or expired. Never a redirect to the login page |
| 403 | No `api.use`, a token for another site, token access switched off, or the content rules refuse |
| 404 | An unknown type, item or version, or one the caller may not view |
| 409 | The item changed (`expectedVersionNumber`), or its state does not allow it: still referenced, needs approval, in the bin, the latest version |
| 412 | The item changed (`If-Match`) |
| 429 | Too many failed tokens from this address |

---

## 5. Management API: who may call it

- **Permission.** Every call needs `api.use` on the site, then the same content permissions as the admin screens. By default only Admins
  have `api.use`. That holds for cookie callers too: a script on a screen for Editors needs a rule that allows them.
- **Token or cookie, never both.** With an `Authorization` header only the token signs in, otherwise only the cookie
  (`ContentApiAuthenticationHandler`). Combined, a limited token sent along with an Admin's cookie would gain the Admin's rights.
- **Tokens** are the personal access tokens of [Area 8 §11](08-identity-auth.md#11-personal-access-tokens), with their sites, limits and
  failed-attempt throttle.
- **A write signed in by cookie** needs the antiforgery header, which `WebWayAdmin.request` sends.
- **The path is an admin path** (`/api`): not found on a site's `Public` host names, and never cached.
- **Editors are told.** A write by token shows in open editors as "… via the API" ([Area 21](21-editing-awareness.md)).

---

## 6. Delivery API: endpoints

| `GET` under `/content-api` | Returns |
|---|---|
| `/types` | The delivered types and their fields |
| `/items/{type}?skip=&take=` | Published items, newest first (at most 200 a page), with the `total` |
| `/items/{type}/{id}` | One published item |
| `/items/{type}/by-slug/{slug}` | The same, by slug; the newest when several have it |
| `/pages/by-url?path=/fr/a-propos` | The page the site shows at that path |
| `/openapi.json` | The OpenAPI document |

An item is `{ id, type, title, slug, culture, publishedUtc, fields }`. A relation field holds the target's id, or a list of ids.

`?culture=` picks the language, with the site's fallbacks; `culture` in the answer is the one served. A language the site does not have,
or keeps to its admin, is a 400. For a page the language is in the path.

---

## 7. Delivery API: a page

`IPageDeliveryReader` finds the page with `ICmsUrlMatcher`, which the site's own routing uses
([Area 3 §2](03-page-routing.md#2-cmsroutetransformertransformasync--resolution)), and adds to the item:

| Property | Holds |
|---|---|
| `pageType`, `settings` | The page type and its settings |
| `routeValues` | What the path's route read from it, e.g. the `slug` on an article's page |
| `head` | Title, description, canonical and alternate links, social tags, and the page's extra tags and CSS, sanitized as the site's own |
| `layout` | `{ id, view, zones }` of its page layout, or `null` |
| `zones` | `[{ name, items: [{ id, widget, view, display, settings, zones }] }]`; `display` is `single` or `list` |

- **Inherited settings are resolved** from the page, the zones and the containers around a widget, as when the page renders
  (`WidgetContextFrames`). What a widget would look up itself while it renders, such as the article in the URL, is not: use
  `routeValues`.
- **No view runs.** A zone is returned even when the current view does not show it, and `view` only names the view.
- Widgets of a type this host does not have are left out.
- A path that a controller of the host serves (`[CmsRoute]`) is not a page, so it is a 404.

---

## 8. What is delivered

Reads go through the content stores in the published read context, with the anonymous visitor's permissions: the same versions,
parents' visibility and rules as on the public site.

- **Types.** Every content type except `contentzones`, `contentzoneitems`, `routes`, `pagelayouts`, `widgets`, `pagetypes` and
  `contenttypes`. A type opts out where it is registered: `cms.AddContentType<SegmentDTO>("segments", delivered: false)`.
- **Fields** are those of the type's form, read from the published row. A field with no property on the row is left out. So is one
  marked `[NotDelivered]`, on a content type's view model, a widget's configuration or a page type's settings:

  ```csharp
  [NotDelivered]
  [FormProperty(Label = "Internal rating")]
  public int Rating { get; set; }
  ```

  The Hidden flag, the scheduling dates, a page's routes, who wrote what, and change notes are never returned.
- **Permissions.** An item, zone or widget that Everyone may not view is left out, and so is a denied field or setting. A denied title or slug
  is `null`, and such an item is not found by its slug. A page's `head` is built without its denied title and settings, the CSS and extra tags included. A change to a rule applies at once.
- **Pages that need a sign-in are left out of every endpoint** (`PageDeliveryRules`). The admin's own pages are ordinary published
  pages, protected by their controller, and reading the store passes that by. A page is returned only when its page type's controller
  is installed, neither it nor its `Index` action has an authorization attribute, and its URL is no admin path. **Protect your own
  page types with an attribute, or a content rule, not with a check inside the action**: this API cannot see one.

---

## 9. Serving the delivery API

- **Switch.** `ContentDelivery:Enabled`; a site can turn it off for itself, never on. While off every path is a 404.
- **Everyone gets the visitor's answer.** `ContentDeliveryMiddleware` drops the caller's sign-in before the output cache, so an editor
  gets the same cached answer.
- **CORS.** Pages of the origins in `ContentDelivery:AllowedOrigins` may read the API in a browser: `GET` only, never with credentials.
  `*` allows every origin. The step runs before the output cache, which keeps an answer per `Origin` on this path
  (`OutputCacheVaryOptions`, [Area 18 §6](18-caching.md#6-the-output-cache-policy-cmspublicoutputcachepolicy)).
- **The path is reserved** (`[CmsRoute(IsReserved = true)]`), so no page can take it.
- **Large lists.** A type's published list is read whole, cached, and cut in memory, as on the public site. That is fine for thousands
  of items.

---

## 10. Configuration

| Key | Default | Meaning |
|---|---|---|
| `ContentApi:Enabled` | `false` | Whether API tokens may use the management API. A signed-in admin's browser always may |
| `ContentDelivery:Enabled` | `false` | Whether the delivery API answers |
| `ContentDelivery:AllowedOrigins` | none | Origins whose pages may read it, e.g. `https://www.example.com` |

A site can store `ContentApi:Enabled` or `ContentDelivery:Enabled` as `false` for itself (MCP `set_site_setting`).

## 11. Limits

No media upload, page history, permission rules or bulk writes in the management API; no filtering, sorting, search or draft preview in
the delivery API. A rule on a list or parent page has no effect on a new article or child page, as in the admin (known issue M16).
