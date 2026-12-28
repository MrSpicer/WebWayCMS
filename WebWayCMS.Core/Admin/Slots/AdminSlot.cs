namespace WebWayCMS.Admin.Slots;

/// <summary>
/// The named places on shared admin screens where a module adds its own markup. Only <see cref="FormScripts"/> renders in a modal
/// frame.
/// </summary>
public enum AdminSlot
{
    /// <summary>The end of every admin page's <c>&lt;head&gt;</c>. No context.</summary>
    Head,

    /// <summary>The top of every admin page's content, above the flash messages. No context.</summary>
    ScreenNotice,

    /// <summary>After the admin's own scripts, before the page's. No context.</summary>
    Scripts,

    /// <summary>After the admin's form scripts, in a modal frame too: the scripts of a module's form controls. No context.</summary>
    FormScripts,

    /// <summary>
    /// The "⋯" menu of the page and page layout zone editor: render <c>dropdown-item</c> elements. The context is its <c>PageZonesEditViewModel</c>.
    /// </summary>
    PageEditorActions,
}
