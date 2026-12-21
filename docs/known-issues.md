# Known Issues

Open defects in WebWayCMS, by severity. Accepted limitations are documented where they apply.

## Medium

| # | Issue | Location |
|---|-------|----------|
| M15 | The **Hidden** checkbox on every content form does nothing: `ContentNode.IsHidden` is saved, but no navigation or read uses it. `RouteNavigation` lists a hidden page like any other | `BaseContentViewModel.IsHidden`, `RouteNavigationViewComponent.cs` |
