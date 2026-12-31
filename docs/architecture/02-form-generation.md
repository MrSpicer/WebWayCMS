# Area 2: Form Generation & Configuration Metadata

**Namespaces:**
- `WebWayCMS.Attributes` — `FormPropertyAttribute`, `EditorType`, `PageControllerAttribute`, `ContentZoneComponentAttribute`
- `WebWayCMS.Forms` — `FormPropertyBuilder`, `FormPropertyInfo`, `FormValueFormatter`, `FormAttributeBuilder`, `FormFieldContext`, `FormComponentResolver`, `IFormComponentResolver`, `IFormComponentRegistry`, `DynamicConfigurationForm`
- `WebWayCMS.TagHelpers` — `FormFieldsTagHelper`, `FormFieldTagHelper`
- `WebWayCMS.ViewComponents.Forms` — `FormFieldViewComponentBase` and 17 `Form*` subclasses
- `WebWayCMS.Models.FormComponentRegistration` — `FormComponentRegistrationModel` (admin CRUD surface)

**Depends on:** Nothing (pure reflection; no external dependencies)
**Consumed by:** Page Routing Subsystem (registry validates config), Content Zone Component Framework (registry validates config), Admin CRUD Framework (`<form-fields>` tag helper in views)

---

## 1. Purpose

Admin forms in the CMS are generated from C# attributes — no per-type Razor boilerplate is needed. Any configuration class decorated with `[FormProperty]` attributes automatically gets a rendered form in the admin UI. The same mechanism drives:
- Page configuration forms (when editing a page's per-controller settings)
- Widget (content zone component) configuration forms
- Any future configuration class

The pipeline is: **attributes on a class → `FormPropertyBuilder` → `List<FormPropertyInfo>` → `FormComponentResolver` (registry lookup) → `FormFieldsTagHelper` invokes the appropriate `Form*` ViewComponent → rendered HTML**. Field-specific HTML attributes are built centrally by `FormAttributeBuilder` and encoded exactly once.

---

## 2. `[FormProperty]` Reference

`FormPropertyAttribute` is applied to individual properties on configuration classes. All properties are optional.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Label` | `string` | Property name with spaces inserted before capitals | Display label in the form |
| `HelpText` | `string` | `""` | Help text shown below the field |
| `Placeholder` | `string` | `""` | Input placeholder |
| `EditorType` | `EditorType` | `EditorType.Text` | Which HTML editor to render (see §3) |
| `Order` | `int` | `0` | Sort order within the form; lower = first; secondary sort by property name |
| `Group` | `string` | `""` | Section heading; properties sharing a group name are rendered under that heading |
| `GroupWithNext` | `bool` | `false` | Render this field and the next on the same horizontal row |
| `CssClass` | `string` | `""` | Extra CSS class(es) on the field container `<div>` |
| `IsRequired` | `bool` | `false` | Convenience shorthand for `[Required]` |
| `Min` | `double` | `NaN` (no minimum) | Minimum value for numeric fields |
| `Max` | `double` | `NaN` (no maximum) | Maximum value for numeric fields |
| `MaxLength` | `int` | `-1` (no limit) | Maximum character count for string fields |
| `Pattern` | `string` | `""` | Regex pattern for validation |
| `PatternErrorMessage` | `string` | `""` | Error message shown when pattern fails |
| `DropdownOptions` | `string` | `""` | Comma-separated `"value:Label,value:Label"` pairs for `Dropdown` editors |
| `EntityType` | `string` | `""` | Entity type name for GUID pickers, e.g. `"ContentBlock"` |
| `ViewComponentName` | `string` | `""` | ViewComponent name for `ViewPicker` editors |
| `OptionsFromScript` | `bool` | `false` | The form's script fills a `ViewPicker`'s options, so it renders even while there are none (a page's `ViewName`, whose views depend on the chosen page type) |

**Constructors:**
```csharp
[FormProperty]                                         // all defaults
[FormProperty("My Label")]                             // label only
[FormProperty("My Label", EditorType.TextArea)]        // label + editor type
```

---

## 3. `EditorType` Enum

| Value | HTML Rendered | Notes |
|-------|---------------|-------|
| `Text` | `<input type="text">` | Default for `string` |
| `TextArea` | `<textarea>` | Multi-line |
| `RichText` | `<textarea class="rich-text-editor">` | CKEditor is attached by admin JS |
| `Number` | `<input type="number">` | Respects `Min`/`Max` |
| `Checkbox` | `<input type="checkbox">` | Default for `bool` |
| `Guid` | `<input type="text">` | Default for `Guid`; `EntityType` enables DB-backed picker |
| `Dropdown` | `<select>` | Requires `DropdownOptions`; also auto-selected for enums |
| `Date` | `<input type="date">` | Default for `DateOnly` |
| `DateTime` | `<input type="datetime-local">` | Default for `DateTime`/`DateTimeOffset` |
| `Color` | `<input type="color">` | Browser color picker |
| `Url` | `<input type="url">` | An absolute `http(s)` URL, a path on the site (`/contact`), `mailto:` or `tel:`; anything else is refused on save |
| `Email` | `<input type="email">` | One plain address (no display name); anything else is refused on save |
| `ViewPicker` | `<select>` | Populated with available views via `IViewDiscoveryService`; `ViewComponentName` required. A stored value not among the discovered views is retained as an option (so it stays selectable on edit). The page form's View Name field overrides its options client-side from the registry endpoint |
| `PageControllerPicker` | `<select data-page-controller-picker>` | Empty select populated client-side from the page controller registry (`/wadmin/pages/registry`); used by the page editor |
| `Hidden` | `<input type="hidden">` | Not displayed; included in form POST |

**Type inference** (when `EditorType` is not set on `[FormProperty]` and there is no attribute at all):

```
Guid → Guid
bool → Checkbox
int/long/short/decimal/double/float → Number
DateTime/DateTimeOffset → DateTime
DateOnly → Date
enum → Dropdown
everything else → Text
```

---

## 4. `FormPropertyBuilder.BuildPropertyInfos`

`FormPropertyBuilder` is a static class. `BuildPropertyInfos(Type modelType)` reflects over every public read-write instance property and builds a `FormPropertyInfo` for it. Properties without `[FormProperty]` are still included (using inferred defaults), which means all public properties on a config class become form fields unless you omit `[FormProperty]` and the type is not appropriate.

**Merge order for validation constraints:**
1. `[FormProperty]` attribute values take precedence
2. Standard data annotation attributes (`[Required]`, `[Range]`, `[StringLength]`, `[RegularExpression]`) fill in where `[FormProperty]` does not specify

**Sorting:** Results are sorted by `Order` ascending, then alphabetically by property name. This is the order in which `FormFieldsTagHelper` renders fields.

**Dropdown parsing:** `DropdownOptions` string `"a:Alpha,b:Beta"` produces `{ "a": "Alpha", "b": "Beta" }`. If no `:` separator, value is used as label.

---

## 5. Form Component Registry & Resolver

### 5.1 Registry (`IFormComponentRegistry` / `FormComponentRegistry`)

A singleton registry backed by the `FormComponentRegistration` content type, with a 5-minute cache
and immutable-snapshot thread safety (the shared registry cache, see
[Area 18 → In-memory registries](18-caching.md#in-memory-registries)). Mirrors `WidgetRegistry` in shape.
Each getter has an async twin (`GetByNameAsync`, `GetForEditorTypeAsync`, `GetDefaultForAsync`,
`GetAllAsync`) for request paths; the sync getters below serve callers that cannot await.

- **`GetByName(string)`** — case-insensitive lookup by component name (e.g., `"Text"`, `"RichText"`).
- **`GetForEditorType(EditorType)`** — lookup by EditorType alias.
- **`GetDefaultFor(Type)`** — returns the default component for a CLR type; lowest Order wins.
- **`GetAll()`** — all components sorted by category → order → display name.
- **`Invalidate()`** — forces a refresh on the next access.

Components are registered via `[CMSFormComponent]` attribute on ViewComponent classes and seeded
by `CmsFormComponentSeeder` into the database. Admin editing is through the `/wadmin/formcomponents` CRUD surface.

### 5.2 Resolver (`IFormComponentResolver` / `FormComponentResolver`)

Pure logic over `IFormComponentRegistry`, unit-testable without a database. Resolution order:

`ResolveAsync(prop, ct)`:

1. `prop.FormComponent` is non-empty → `GetByNameAsync()`
2. `GetForEditorTypeAsync(prop.EditorType)`
3. `GetDefaultForAsync(prop.PropertyType)` (unwraps `Nullable<T>`)
4. Fallback to `"Text"` component
5. Returns `null` if all miss

### 5.3 View Components

Each EditorType has a corresponding ViewComponent in `WebWayCMS.Admin/ViewComponents/Forms/` (the image picker is in
`WebWayCMS.Media`), all inheriting from `FormFieldViewComponentBase` (Presentation). The base class renders the view for the field's
derived `FormFieldRenderMode` (`write`/`read`/`adminwrite`/`adminread`: read vs. write from
`FormFieldContext.Mode`, admin vs. public from the request path), resolved through the
`IFormFieldViewResolver` fallback chain with the field's `[FormProperty(FieldViewName)]` variant (see
[form-control-system.md → Render Modes](../form-control-system.md#render-modes)). Each component's
view emits the field using `FormAttributeBuilder` inside a `<form-field>` tag helper. The shipped
views are the admin ones; the table lists each write view.

| Component | View | EditorType |
|-----------|------|-----------|
| `FormText` | `Components/FormText/adminwrite.default.cshtml` | Text (default) |
| `FormTextArea` | `Components/FormTextArea/adminwrite.default.cshtml` | TextArea |
| `FormRichText` | `Components/FormRichText/adminwrite.default.cshtml` | RichText |
| `FormNumber` | `Components/FormNumber/adminwrite.default.cshtml` | Number |
| `FormCheckbox` | `Components/FormCheckbox/adminwrite.default.cshtml` | Checkbox |
| `FormGuid` | `Components/FormGuid/adminwrite.default.cshtml` | Guid |
| `FormDropdown` | `Components/FormDropdown/adminwrite.default.cshtml` | Dropdown |
| `FormDate` | `Components/FormDate/adminwrite.default.cshtml` | Date |
| `FormDateTime` | `Components/FormDateTime/adminwrite.default.cshtml` | DateTime |
| `FormColor` | `Components/FormColor/adminwrite.default.cshtml` | Color |
| `FormUrl` | `Components/FormUrl/adminwrite.default.cshtml` | Url |
| `FormEmail` | `Components/FormEmail/adminwrite.default.cshtml` | Email |
| `FormViewPicker` | `Components/FormViewPicker/adminwrite.default.cshtml` | ViewPicker |
| `FormPageControllerPicker` | `Components/FormPageControllerPicker/adminwrite.default.cshtml` | PageControllerPicker |
| `FormHidden` | `Components/FormHidden/adminwrite.default.cshtml` | Hidden |
| `FormEntityPicker` | `Components/FormEntityPicker/adminwrite.default.cshtml` | (GUID with EntityType) |

### 5.4 Chrome Convention

The `<form-field>` tag helper (`FormFieldTagHelper`) emits the shared Bulma chrome:
- `<div class="field">` → `<label>` → `<div class="control">` → child content → `<p class="help">` → `<span role="alert">`
- Set `chrome="none"` to suppress chrome (used by `FormCheckbox` which emits its own layout).
- `FormHidden` emits no `<form-field>` at all (plain `<input type="hidden">`).

## 6. `FormAttributeBuilder`

**Location:** `WebWayCMS.Forms/Forms/FormAttributeBuilder.cs`

Fluent builder over `FormFieldContext` that produces HTML attribute strings encoded **exactly once**
via `HtmlEncoder.Default`. Views emit the result with `@Html.Raw(...)`.

```csharp
var attrs = FormAttributeBuilder.For(Model)
    .Type("text").Css("input")
    .Naming().Value().Placeholder().MaxLength().Pattern().Required().DescribedBy()
    .Build();
```

**Key contract rules:**
- Every value is HTML-encoded exactly once; `Build()` returns a raw string for `@Html.Raw`.
- `DescribedBy()` emits `aria-describedby` **only** when `HelpText` is non-empty.
- `Pattern()` also emits `title` from `PatternErrorMessage` when present.
- `Naming()` handles both model binding (`name` + `id`) and JSON binding (`data-prop` + `id`). The `id` is the context's `ElementId`, which
  the label's `for` and the help text's id use too. A JSON-bound form gives its ids a prefix of its own, so several on one screen don't
  clash: find such an input by `data-prop`, never by `id`.
- All placeholders and data-attribute values are encoded.

## 7. `FormValueFormatter`

**Location:** `WebWayCMS.Forms/Forms/FormValueFormatter.cs`

Static formatting helpers for converting property values to wire/display strings:
- `Format(object?)` — switches on `DateTime` / `DateTimeOffset` / `DateOnly` / `Guid` / fallback
- `FormatDateValue(object?)` — formats any of `DateTime`, `DateTimeOffset`, or `DateOnly` as `yyyy-MM-dd`; MinValue → empty

## 8. Dynamic Configuration Sub-Forms

**Location:** `WebWayCMS.Core/Forms/DynamicConfigurationForm.cs`

Configuration sub-forms (page controllers, widget configs) are served dynamically via
`POST {contentType}/registry/{name}/form`. The handler materializes a configuration instance
from the stored JSON and returns a `PartialViewResult` for `_DynamicForm.cshtml`, which
renders `<form-fields for="@Model" binding="Json" />`.

`DynamicConfigurationForm.Materialize(Type, string?)` handles:
- Whitespace-trimmed JSON (`"{ }"` treated as empty)
- Literal `"null"` → fresh default instance
- Malformed JSON → logged warning + fallback to fresh instance
- No-parameterless-constructor → logged warning + null

## 9. `FormFieldsTagHelper`

**Usage in Razor:**
```html
<form-fields for="@Model.Configuration" />
```

The tag helper inspects the passed object's runtime type, calls `FormPropertyBuilder.BuildPropertyInfos`, and emits Bulma-styled HTML. It renders no wrapper element of its own (`output.TagName = null`).

**Layout behavior:**
- Properties in the same `Group` are wrapped in `<div class="form-group-section">` with an `<h3>` heading.
- Properties with `GroupWithNext = true` are placed side-by-side in `<div class="field is-horizontal"><div class="field-body">`.
- All other properties are stacked vertically.

**Validation attributes emitted:**
- `required aria-required="true"` for required fields
- `maxlength="{n}"` for string fields with `MaxLength`
- `min="{n}"` and `max="{n}"` for number fields
- `pattern="{regex}"` for fields with `Pattern`
- `aria-describedby="{fieldId}_help"` when `HelpText` is set
- `<span role="alert" data-valmsg-for="{name}">` for client-side validation message display

**Value formatting for special types:**
- `DateTime` → `"yyyy-MM-ddTHH:mm"` for `<input type="datetime-local">`
- `DateOnly` → `"yyyy-MM-dd"`
- `Guid.Empty` → `""` (displayed as blank)

---

### Languages

`FormFieldsTagHelper` renders labels, help text, placeholders, group headings and option labels in the admin's
language (`FormPropertyLocalizer`, see [09-cms-presentation](09-cms-presentation.md#7-localization)): the
`[FormProperty]` texts stay English in code and are looked up in the declaring assembly's resource. In a non-default
variant the properties listed in `LockedPropertiesViewDataKey` (the type's `[Invariant]` fields) render read-only with
the `LockedHelpHtmlViewDataKey` help ([23-content-variants](23-content-variants.md#5-invariant-fields)).

## 10. `[PageControllerAttribute]` and `[ContentZoneComponentAttribute]`

Both attributes follow the same structure. They are applied at the class level to mark a controller or ViewComponent as discoverable by the respective registry.

`[PageControllerAttribute]` properties:

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `DisplayName` | `string` | Controller name with spaces | Shown in page type dropdown |
| `Description` | `string` | `""` | Help text in admin UI |
| `Category` | `string` | `"General"` | Groups related page types |
| `ConfigurationType` | `Type?` | `null` | Config class whose properties become the page's configuration form |
| `IconClass` | `string` | `""` | CSS icon class for admin UI |
| `Order` | `int` | `0` | Sort order within category |

`[ContentZoneComponentAttribute]` properties:

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `DisplayName` | `string` | Component name with spaces | Shown in widget picker |
| `Description` | `string` | `""` | Help text |
| `Category` | `string` | `"General"` | Groups related widgets |
| `ConfigurationType` | `Type?` | `null` | Config class whose properties become the widget's config form |
| `IconClass` | `string` | `""` | CSS icon class |
| `Order` | `int` | `0` | Sort order within category |

Full registration and discovery details: see [Area 3](03-page-routing.md) and [Area 4](04-content-zone-framework.md).

---

## 11. Configuration Class Conventions

A configuration class is any POCO whose properties are decorated with `[FormProperty]`. Use one when:
- A page type or widget needs per-instance settings that the editor configures in the admin UI
- Those settings are stored as JSON (`ConfigurationJson` on `PageDTO`, `ComponentPropertiesJson` on `ContentZoneItemDTO`)

**Conventions:**
- Place alongside the controller or ViewComponent it belongs to
- Use simple value types or nullable types only (must survive JSON round-tripping)
- Use `[FormProperty]` on every property that should be editable; omit it for computed/internal properties
- Name the class `{PageType}PageConfiguration` or `{ComponentName}Configuration` by convention

**Annotated example:**
```csharp
public class FeaturedArticleConfiguration
{
    [FormProperty("Article List", EditorType.Guid,
        HelpText = "The article list to pull the featured item from",
        EntityType = "ArticleList",
        IsRequired = true)]
    public Guid ArticleListId { get; set; }

    [FormProperty("Show Excerpt", Order = 10)]
    public bool ShowExcerpt { get; set; } = true;

    [FormProperty("Max Items", EditorType.Number, Order = 20, Min = 1, Max = 10)]
    public int MaxItems { get; set; } = 3;
}
```
