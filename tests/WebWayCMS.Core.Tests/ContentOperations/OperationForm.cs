using System.ComponentModel.DataAnnotations;

using WebWayCMS.Attributes;

namespace WebWayCMS.Core.Tests.ContentOperations;

/// <summary>A versioned form with one of each kind of field the content operations describe, merge and hide.</summary>
public sealed class OperationForm
{
    [FormProperty(Label = "Title", IsRequired = true, Order = 2)]
    public string? Title { get; set; }

    [Required]
    [FormProperty(EditorType = EditorType.RichText, Order = 3, HelpText = "The body")]
    public string? Body { get; set; }

    [FormProperty(Label = "Rank", EditorType = EditorType.Number, Order = 4)]
    public int Rank { get; set; }

    [FormProperty(EditorType = EditorType.Hidden)]
    public Guid? Id { get; set; }

    [ContentRelation("lists", Kind = ContentRelationKind.Containment, Required = true)]
    public Guid ListId { get; set; }

    [ContentRelation("notes")]
    [FormProperty(Label = "Picture", EditorType = EditorType.Dropdown, Order = 5)]
    public Guid? ImageId { get; set; }

    public int? ExpectedVersionNumber { get; set; }

    public string Computed => "computed";
}
