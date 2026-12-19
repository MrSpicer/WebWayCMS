namespace WebWayCMS.Admin.Slots;

/// <summary>
/// The named places on shared admin screens where a module adds its own markup. None of them renders in a modal frame.
/// </summary>
public enum AdminSlot
{
    /// <summary>The end of every admin page's <c>&lt;head&gt;</c>. No context.</summary>
    Head,

    /// <summary>The top of every admin page's content, above the flash messages. No context.</summary>
    ScreenNotice,

    /// <summary>After the admin's own scripts, before the page's. No context.</summary>
    Scripts,

    /// <summary>
    /// The buttons of the page and page layout zone editor. The context is its <c>PageZonesEditViewModel</c>.
    /// </summary>
    PageEditorActions,
}
