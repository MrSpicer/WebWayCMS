# Known Issues

Open defects in WebWayCMS, by severity. Accepted limitations are documented where they apply.

## Medium

| # | Issue | Location |
|---|-------|----------|
| M15 | The **Hidden** checkbox on every content form does nothing: `ContentNode.IsHidden` is saved, but no navigation or read uses it. `RouteNavigation` lists a hidden page like any other | `BaseContentViewModel.IsHidden`, `RouteNavigationViewComponent.cs` |
| M16 | Creating an item under a parent through a write handler (an article in a list, a child page) is checked without the parent's rules: a Create or Edit rule on the parent has no effect on a new child | `ContentWriteHandler.SaveUpsertAsync` names no `ContentOperation.ParentNodeId`; its field check compares a form, which has no version |
| M17 | Adding a widget that the rules refuse (e.g. a Create Deny on its zone) reports a general failure in the zone editor, not that it is not allowed: it answers 500 "Failed to save item." Nothing is saved | `ContentZoneService.AddItemAsync` throws the refusal as an `InvalidOperationException` (its inner exception is a `ContentLifecycleDeniedException`); `ContentZoneApiController.SaveItem` doesn't handle it |
| M18 | A List widget (e.g. Article) added to a page that already has a published translation with its own slug links its items to URLs that answer 404 in that language (`/fr/recits/{slug}`), until the translated page or the widget's own translation is published. The widget's route is registered in the published language only | `PageModel.RegisterPublishedZoneRoutesAsync` and `PublishZoneDraftsAsync`, which on purpose give an untranslated widget no route from a default publish; that is right only for a language whose page URL falls back to the default one |
| M19 | On a site that splits its names (a `Public` and an `Admin` host name), the links in account emails (password reset, confirmation, invitation) and the MCP metadata lead to 404: they use the site's `PublicUrl:BaseUrl`, else its primary host name, which is the public one, and a `Public` name serves no `/Identity`. One base URL can't be right for both the page head and the account links | `PublicUrlBuilder.Origin`, `UserAccountLinks`, `SiteHostMiddleware` |
| M20 | `Url` and `Email` form fields accept any text: the admin forms turn the browser's own validation off (`novalidate`), and the server checks only required, length, range and pattern | `_UpsertForm.cshtml`, `FormPropertyConstraints` |
| M21 | The settings of a page type or widget have labels that are not tied to their inputs (`for` names an id the input doesn't have), so a screen reader doesn't announce them and a click on the label does nothing | `FormFieldTagHelper` (`binding="json"`) |
| M22 | The MCP tool `set_site_setting` answers `{"deleted":true}` when it stores a setting: it returns the delete tools' result type, so a client can take a save for a removal | `SiteSettingsToolset.SetSiteSetting` |
