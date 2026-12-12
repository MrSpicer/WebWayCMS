using System.ComponentModel.DataAnnotations;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.PageLayout;

/// <summary>A page layout's form: its title and the MVC layout file it renders (<c>Views/Shared/_Layout*.cshtml</c>).</summary>
public sealed class PageLayoutUpsertViewModel : BaseContentViewModel
{
    [Required]
    [StringLength(PageLayoutDTO.ViewNameMaxLength)]
    [FormProperty(Label = "Layout File", IsRequired = true, Order = 3, FormComponent = "LayoutPicker",
        HelpText = "The MVC layout file (Views/Shared/_Layout*.cshtml) pages using this layout render in.")]
    public string ViewName { get; set; } = string.Empty;
}
