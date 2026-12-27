# Known Issues

Open defects in WebWayCMS, by severity. Accepted limitations are documented where they apply.

## Medium

| # | Issue | Location |
|---|-------|----------|
| M15 | The **Hidden** checkbox on every content form does nothing: `ContentNode.IsHidden` is saved, but no navigation or read uses it. `RouteNavigation` lists a hidden page like any other | `BaseContentViewModel.IsHidden`, `RouteNavigationViewComponent.cs` |
| M16 | Creating an item under a parent through a write handler (an article in a list, a child page) is checked without the parent's rules: a Create or Edit rule on the parent has no effect on a new child | `ContentWriteHandler.SaveUpsertAsync` names no `ContentOperation.ParentNodeId`; its field check compares a form, which has no version |
| M17 | Adding a widget that the rules refuse (e.g. a Create Deny on its zone) reports a general failure in the zone editor, not that it is not allowed: it answers 500 "Failed to save item." Nothing is saved | `ContentZoneService.AddItemAsync` throws the refusal as an `InvalidOperationException` (its inner exception is a `ContentLifecycleDeniedException`); `ContentZoneApiController.SaveItem` doesn't handle it |
