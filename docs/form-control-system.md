# Form Control System

Admin forms in the CMS are generated from C# attributes — no per-type Razor form boilerplate is
needed. Any configuration class whose properties are decorated with `[FormProperty]` automatically
gets a rendered form in the admin UI. This is the same mechanism behind content-type upsert forms
(see [`docs/content-system.md`](content-system.md)), page-controller configuration forms (see
[`docs/page-system.md`](page-system.md)), and widget configuration forms (see
[`docs/widget-system.md`](widget-system.md)).

## Table of Contents

- [System Overview](#system-overview)
- [Core Components](#core-components)
- [Using Form Fields in a View](#using-form-fields-in-a-view)
- [How to Add a New Form Control](#how-to-add-a-new-form-control)
- [EditorType Reference](#editortype-reference)

---

## System Overview

- Each property on a configuration class decorated with `[FormProperty]` (Label, HelpText,
  `EditorType`, validation hints, layout options) is reflected by `FormPropertyBuilder` into a
  `List<FormPropertyInfo>` — no attribute is required either; unmarked public properties still get
  a field with inferred defaults.
- For each field, `FormComponentResolver` picks a **form control** — a `Form*` ViewComponent — by
  asking `IFormComponentRegistry`: explicit component name first, then `EditorType` alias, then the
  default component for the property's CLR type, then a `"Text"` fallback.
- Form controls are ViewComponent classes decorated with `[CMSFormComponent]`. At startup the CMS
  reflects over its own assemblies and the entry assembly and **seeds a row per control** into the
  `FormComponentRegistrations` table (mirrors the widget and page-type seeders). From then on the
  runtime registry, `IFormComponentRegistry`, serves control metadata from the database — so
  controls can be recategorized or reordered from the admin UI at `/wadmin/formcomponents` with no
  code change.
- `<form-fields for="@Model" />` reflects the passed object and renders one `<form-field>` per
  property; each invokes the resolved `Form*` ViewComponent, which builds its HTML attributes via
  `FormAttributeBuilder` (every value HTML-encoded exactly once) and emits them with `@Html.Raw`.

---

## Core Components

| Class | File | Role |
|---|---|---|
| `FormPropertyAttribute` / `EditorType` | `WebWayCMS.Forms/Attributes/FormPropertyAttribute.cs`, `EditorType.cs` | Declares a property as a form field and its editor kind, validation hints, and layout options |
| `FormPropertyBuilder` | `WebWayCMS.Forms/Forms/FormPropertyBuilder.cs` | Reflects a config `Type` into `List<FormPropertyInfo>`, merging `[FormProperty]` with data annotations |
| `IFormComponentResolver` / `FormComponentResolver` | `WebWayCMS.Forms/Forms/FormComponentResolver.cs` | Pure resolution logic: picks which form control renders a given `FormPropertyInfo` |
| `IFormComponentRegistry` / `FormComponentRegistry` | `WebWayCMS.Core/Forms/FormComponentRegistry.cs` | Runtime form control metadata, loaded from the database with a 5-minute cache |
| `[CMSFormComponent]` | `WebWayCMS.Forms/Attributes/CMSFormComponentAttribute.cs` | Marks a ViewComponent as a form control; read once at startup to seed its registration row |
| `FormAttributeBuilder` | `WebWayCMS.Forms/Forms/FormAttributeBuilder.cs` | Fluent builder that produces HTML-encoded-once attribute strings for a field |
| `FormFieldsTagHelper` / `FormFieldTagHelper` | `WebWayCMS.Forms/TagHelpers/` | `<form-fields for="@Model" />` renders every field; `<form-field>` emits the shared chrome around one |
| `FormFieldViewComponentBase` | `WebWayCMS.Presentation/ViewComponents/Forms/FormFieldViewComponentBase.cs` | Base class for form controls; renders the view for the field's derived `FormFieldRenderMode` (see [Render Modes](#render-modes)) |
| `FormComponentRegistrationModel` | admin content type at `/wadmin/formcomponents` | Lets admins edit a control's category, order, and display name without a deploy |

---

## Using Form Fields in a View

```cshtml
<form-fields for="@Model.Configuration" />
```

- `for` — any object; its runtime type is reflected to build the field list. Used for content-type
  upsert view models, and for page-controller / widget configuration objects.
- `Group` — properties sharing a `[FormProperty(Group = "...")]` name are wrapped together under a
  section heading.
- `GroupWithNext` — set on a property to place it and the next property side-by-side on one row.
- **Binding mode** — model-bound forms (`binding="Model"`, the default) post as normal form fields;
  JSON-bound forms (`binding="Json"`) post `data-prop` attributes instead, used by
  `DynamicConfigurationForm` to serve the dynamic `POST {contentType}/registry/{name}/form`
  sub-forms for page-controller and widget configuration.

---

## How to Add a New Form Control

All files can live in the **`WebWayCMS.Admin`** ViewComponents/Views tree (for a control shipped with the CMS), in a
module (as the image picker is in `WebWayCMS.Media`) or in the host project (for a site-specific control) — the seeder
scans them all.
`WebWayCMS.TestHost.ViewComponents.Forms.FormStarRating` / `FormIconPicker` are worked examples of the
host-project case: `StarRating` is a model-bound multi-radio control, `IconPicker` is a single-`<select>`
control safe on JSON-bound forms too — see the binding-mode note in Step 3.

### Step 1 — (Optional) Add an `EditorType` value

Only needed if this is a genuinely new *kind* of editor that other developers should be able to
select with `[FormProperty(EditorType = EditorType.MyType)]`. A control can also be selected purely
by registry name via `[FormProperty(FormComponent = "MyControl")]`, with no enum change at all.

`WebWayCMS.Forms/Attributes/EditorType.cs`

```csharp
public enum EditorType
{
    // ...existing values...
    Rating,
}
```

### Step 2 — Create the ViewComponent

```csharp
using WebWayCMS.Attributes;
using WebWayCMS.Forms;

namespace WebWayCMS.ViewComponents.Forms;

[CMSFormComponent("Rating", DataTypes = new[] { typeof(int) },
                  EditorType = EditorType.Rating, IsDefaultForType = false,
                  Category = "Number", Order = 5,
                  DisplayName = "Star Rating", Description = "1-5 star rating input.")]
public sealed class FormRating : FormFieldViewComponentBase { }
```

`[CMSFormComponent]` properties:

| Property | Description |
|---|---|
| `Name` (constructor arg) | Registry key, e.g. `"Rating"`. Defaults to the class name minus `"ViewComponent"` if omitted |
| `DataTypes` | CLR types this control can edit, e.g. `new[] { typeof(int) }` |
| `IsDefaultForType` | This control is the default for its `DataTypes` when no other selector matches |
| `EditorType` | The `EditorType` alias this control answers to (optional — a control can be name-only) |
| `DisplayName` | Label shown in the admin form-components UI |
| `Description` | Help text shown in the admin UI |
| `Category` | Groups related controls, e.g. `"Text"`, `"Number"` |
| `IconClass` | Font Awesome class for the admin UI icon |
| `Order` | Sort order within the category; lower values appear first |

`DisplayName`, `Description`, `Category`, `IconClass`, and `Order` are **seed defaults**, written once
and then admin-owned — edit the control at `/wadmin/formcomponents` to change them, since the seeder
never overwrites an existing row's values for these fields. `DataTypes`, `EditorType`,
`IsDefaultForType`, and `ViewComponentName` are different: the seeder
**re-syncs** these on every startup, so the attribute (and the class name, for `ViewComponentName`)
stays authoritative for them and an admin edit to one is only durable until the next restart.

### Step 3 — Create the Razor view

**`Views/Shared/Components/FormRating/adminwrite.default.cshtml`**

```cshtml
@model WebWayCMS.Forms.FormFieldContext
@{
    var attrs = WebWayCMS.Forms.FormAttributeBuilder.For(Model)
        .Type("number").Css("input")
        .Naming().Value().Required().DescribedBy()
        .Build();
}
<form-field field="@Model">
    <input min="1" max="5" @Html.Raw(attrs) />
</form-field>
```

The view receives a `FormFieldContext` (the field's name, value, label, required/validation state,
and read/write mode). Build attribute strings with `FormAttributeBuilder` and emit them with
`@Html.Raw` so nothing is double-encoded — wrap the input in `<form-field>` to get the standard
label/help/validation chrome for free.

For a control that renders its own layout (e.g. a checkbox with an inline `<label>`), pass
`chrome="none"` to `<form-field>` instead, as `FormCheckbox`'s view does. Add an
`adminread.default.cshtml` in the same folder for a dedicated read-only rendering; omit it to fall back
to the write view. Add `write.default.cshtml` / `read.default.cshtml` for site-styled public rendering
(see [Render Modes](#render-modes)). An un-prefixed `Write.cshtml` / `Read.cshtml` is **not** used.

**JSON-bound forms need exactly one `data-prop` element.** A widget or page-type configuration form
posts as JSON (see "Binding mode" above); the client-side serializer walks every `[data-prop]` element
in the sub-form and writes its value, and a malformed shape on deserialize silently drops the *entire*
saved configuration. A control that emits several inputs sharing one name — a radio group, for
example — is therefore only safe on a **model-bound** form (a content type's own upsert form). A
control built around a single element (`<select>`, `<input>`, `<textarea>`) works in both modes.

### Step 4 — No registration required

At startup the CMS scans its own assemblies and `Assembly.GetEntryAssembly()` and seeds a
`FormComponentRegistrations` row for your control. No changes to `ServiceCollectionExtensions.cs`
or `Program.cs` are needed, and the control is available to `[FormProperty(EditorType = ...)]` or
`[FormProperty(FormComponent = "Rating")]` on the next request.

Two consequences worth knowing:

- **Seeding re-syncs on every start, but only some fields.** `DataTypeNamesJson`, `EditorTypeAlias`,
  `IsDefaultForType`, and `ViewComponentName` are re-written from the
  attribute (and the class name) on every startup; `DisplayName`, `Description`, `Category`, `IconClass`,
  and `Order` become admin-owned after the first seed and are left alone.
  `WEBWAYCMS_SKIP_DEFAULTFORMCOMPONENTS=true` suppresses seeding entirely.
- **A control that fails to resolve falls back to `"Text"`.** If the registry row is deleted or
  deactivated, fields that named it explicitly render as plain text inputs rather than failing.

---

## Render Modes

Form fields follow the same `{mode}.{variant}.cshtml` convention as widgets, with four fixed modes:

| Mode | File prefix | When |
|---|---|---|
| `Write` | `write.` | an editable field on a public page |
| `Read` | `read.` | a read-only field (`<form-fields mode="read">`) on a public page |
| `AdminWrite` | `adminwrite.` | an editable field on an admin page (path under `/wadmin`) |
| `AdminRead` | `adminread.` | a read-only field on an admin page |

The mode is **derived, never chosen by the caller**: read vs. write comes from the `<form-fields mode>`
attribute, and admin vs. public from the request path (`/wadmin` on a segment boundary, the same test
widgets use). The zone editor's configurator and metadata dialog are fetched from `/wadmin/...`, so they
render the admin views. The shipped controls ship only `adminwrite.default` / `adminread.default`, which
are Bulma admin markup. A site gives a control a public look by adding `write.default` / `read.default`;
host views shadow package views of the same name, as with widgets.

A field picks a **variant** with `[FormProperty(FieldViewName = "Compact")]`. Empty or `"default"`
means the mode's default view. Each step of the fallback chain (`IFormFieldViewResolver`,
`WebWayCMS.Core/Services/FormFieldViewResolver.cs`) tries `{mode}.{variant}` and then `{mode}.default`:

- **Write:** `write` → `adminwrite`
- **Read:** `read` → `write` → `adminread` → `adminwrite`
- **AdminWrite:** `adminwrite` → `write`
- **AdminRead:** `adminread` → `adminwrite` → `read` → `write`

A read render prefers its own context's write view over the other context's read view. Every mode
falls back to the other context, so the admin views render on a public page until the site supplies its
own, and a host control that ships only public views still renders in the admin. A control with no view
anywhere on its chain **throws** (`InvalidOperationException` naming the component, mode and variant):
a silently missing input on a model-bound form would drop that value on save.

A control that overrides `Invoke(FormFieldContext field)` to build its own view model renders it with
`FieldView(field, model)`, which runs the same resolution (see `FormDropdown`, `FormViewPicker`).
`FieldViewName` is unrelated to `ViewComponentName`/`RenderMode`, which configure *which widget* a
`ViewPicker` lists views for.

---

## EditorType Reference

| Value | Editor rendered | Default for |
|---|---|---|
| `Text` | `<input type="text">` | `string` |
| `TextArea` | `<textarea>` | — |
| `RichText` | `<textarea class="rich-text-editor">` (CKEditor attached by admin JS) | — |
| `Number` | `<input type="number">`, respects `Min`/`Max` | `int`/`long`/`decimal`/`double`/`float` |
| `Checkbox` | `<input type="checkbox">` | `bool` |
| `Guid` | `<input type="text">`; `EntityType` enables a DB-backed picker | `Guid` |
| `Dropdown` | `<select>`, requires `DropdownOptions` | `enum` |
| `Date` | `<input type="date">` | `DateOnly` |
| `DateTime` | `<input type="datetime-local">` | `DateTime`/`DateTimeOffset` |
| `Color` | `<input type="color">` | — |
| `Url` | `<input type="url">`; checked on save (`http(s)`, a `/path` on the site, `mailto:`, `tel:`) | — |
| `Email` | `<input type="email">`; checked on save (one plain address) | — |
| `ViewPicker` | `<select>` populated from `IViewDiscoveryService`; requires `ViewComponentName`, or `OptionsFromScript` when a script fills it; retains an unknown stored value as an option | — |
| `PageControllerPicker` | `<select>` populated client-side from the page-type registry | — |
| `Hidden` | `<input type="hidden">`, not displayed but included in the form post | — |

The page form's **View Name** field is a `ViewPicker` that overrides its options client-side:
`page-upsert.js` calls `GET /wadmin/pages/registry/{name}/properties` and rebuilds the `<select>`
from the `availableViews` the page-type registry returns (the selected page type's
`Views/{ControllerName}/*.cshtml`). `FormViewPicker` also retains a stored value that is not among
the discovered views as an option, so an edit load keeps the selection instead of silently dropping it.

---

*For architectural reference — the full `[FormProperty]` attribute surface, resolution order,
`FormAttributeBuilder` contract, and dynamic sub-form materialization — see
[docs/architecture/02-form-generation.md](architecture/02-form-generation.md).*

## Worked example: the image picker

`FormEntityPicker` renders a single entity as a `<select>` and a `[ContentRelation]` with many values
(`IEnumerable<Guid>`) as a list of chosen entries with remove/reorder controls; the stored value is a
JSON array (config forms) or repeated indexed inputs (model-bound forms). When the current user may
write the target type, **New**/**Edit** open the target's upsert form in an iframe modal
(`?modal=1`): the modal form posts normally inside the iframe (a failed save re-renders it with 422), a
successful save renders the `RelationModalSaved` view, and `relation-modal.js` reads its `{ id, title }` and
messages the parent, which adds or updates the picker entry. The source form is not saved by the modal.

**Inherit from parent.** On a widget configuration form in a parent widget's drop zone, a relation field can take
its value from the parent's related content (see [Widget Context and Inherited Fields](widget-system.md#widget-context-and-inherited-fields)).
`DynamicConfigurationForm.Render(..., inheritOptions, inheritBindings, inheritByDefault)` puts the choices, the
stored bindings and the add-mode flag in ViewData (`FormFieldsTagHelper.InheritOptionsViewDataKey` /
`InheritBindingsViewDataKey` / `InheritByDefaultViewDataKey`), and the tag helper hands each field its own as
`FormFieldContext.InheritOptions` (`WidgetInheritOption(InheritBinding, Label)` with its related `Items`, e.g.
"FAQ › Topics"), `InheritBinding` and `InheritByDefault`. A JSON-bound Entity Picker with options or a stored binding
renders a **Select item / Inherit from parent** toggle, the option select and, for a single field, an **Item**
select ("First related item" or one of the option's items). A widget being added (`InheritByDefault`) with no
stored value starts in inherit mode on the first option. A stored binding no ancestor offers any more stays
selectable, marked "(not provided here)". `form-components.js` drives the toggle and `serializeDataProps` writes
`"{Field}@inherit": { type, relation[, item] }` plus `"{Field}": null` in inherit mode, or `"{Field}@inherit": null`
in select mode (so the zone editor's merge over the stored JSON drops an old binding). With nothing to offer and
nothing stored, the picker renders as before.

`FormImagePicker` is a second example (after `FormEntityPicker`) of a control selected purely by
registry name, with **no `EditorType` value of its own**:

```csharp
[FormProperty(Label = "Image", FormComponent = "ImagePicker", IsRequired = true, Order = 3)]
public string BlobHash { get; set; } = string.Empty;
```

Its `adminwrite.default.cshtml` emits a hidden input (built through `FormAttributeBuilder`, like every other
control) plus a file input and a preview. `media-picker.js` uploads the file to the media API and
writes only the returned content hash into the hidden input, so the surrounding form stays
`application/x-www-form-urlencoded` and the view model never carries binary data.

See [architecture/16-media-and-images](architecture/16-media-and-images.md).
