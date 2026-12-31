using System.ComponentModel.DataAnnotations;

using WebWayCMS.Attributes;

namespace WebWayCMS.Models;

/// <summary>
/// Base view model for content types that map from <c>ContentVersion</c>/<c>ContentNode</c>.
/// Contains common properties shared across all content view models.
/// </summary>
public abstract class BaseContentViewModel
{
    [FormProperty(EditorType = EditorType.Hidden, Order = 0, FormComponent = "Hidden")]
    public Guid? NodeId { get; set; }

    [FormProperty(EditorType = EditorType.Hidden, Order = 0, FormComponent = "Hidden")]
    public int? ExpectedVersionNumber { get; set; }

    [FormProperty(EditorType = EditorType.Hidden, Order = 99, FormComponent = "Hidden")]
    public bool IsPublished { get; set; }

    [Required]
    [StringLength(500, ErrorMessage = "Title cannot be longer than 500 characters.")]
    [FormProperty(Label = "Title", EditorType = EditorType.Text, IsRequired = true, Order = 1, FormComponent = "Text")]
    public string Title { get; init; } = string.Empty;

    [StringLength(500, ErrorMessage = "Slug cannot be longer than 500 characters.")]
    [FormProperty(Label = "Slug", EditorType = EditorType.Text, Order = 2, HelpText = "URL-friendly identifier. Auto-generated from title if left blank.", FormComponent = "Text")]
    public string? Slug { get; init; }

    /// <summary>
    /// UTC (the admin form enters it in the browser's local time). A future date schedules the current draft's publish
    /// (see <c>ContentScheduleQueries</c>); a past one is only a display date.
    /// </summary>
    [FormProperty(Label = "Publication Date", EditorType = EditorType.DateTime, Group = "Publishing", Order = 10, HelpText = "In your local time. A future date schedules the publish: Save and Publish (or Publish) makes it go live at that time. Clear it to publish now. Needs publish rights.", FormComponent = "DateTime", FieldViewName = "utc")]
    [NotDelivered]
    public DateTime? PublicationDate { get; set; }

    /// <summary>UTC (entered in local time). A future date schedules the live version's unpublish, once this version is published.</summary>
    [FormProperty(Label = "Publication End Date", EditorType = EditorType.DateTime, Group = "Publishing", Order = 11, HelpText = "In your local time. A future date takes the item down at that time, once it is published. Must be after the publication date.", FormComponent = "DateTime", FieldViewName = "utc")]
    [NotDelivered]
    public DateTime? PublicationEndDate { get; set; }

    [FormProperty(Label = "Hidden", HelpText = "Leaves the item out of menus and lists; its own URL still works. Applies as soon as you save, in every language.", EditorType = EditorType.Checkbox, Group = "Status", Order = 21, FormComponent = "Checkbox")]
    [NotDelivered]
    public bool IsHidden { get; set; }

    [FormProperty(EditorType = EditorType.Hidden, Order = 99, FormComponent = "Hidden")]
    public DateTime? ModificationDate { get; init; }

    [FormProperty(EditorType = EditorType.Hidden, Order = 99, FormComponent = "Hidden")]
    public DateTime? CreationDate { get; init; }

    //todo: custom fields. List<object> maybe with the field value cast to the type
}
