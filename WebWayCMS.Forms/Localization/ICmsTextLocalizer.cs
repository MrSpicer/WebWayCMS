using System.Reflection;

namespace WebWayCMS.Forms.Localization;

/// <summary>
/// Looks up an English text in an assembly's shared string resource (<see cref="CmsStringsAttribute"/>) for the
/// current UI culture. Used where text declared in code is shown: views, form field labels, type and widget names
/// and messages. Cached registries, MCP and logs keep the English text.
/// </summary>
public interface ICmsTextLocalizer
{
    /// <summary>The translation of <paramref name="text"/> from <paramref name="assembly"/>'s resource, or
    /// <c>null</c> when the assembly has no resource or no entry for the current UI culture.</summary>
    string? Find(Assembly assembly, string text);

    /// <summary>The translation of <paramref name="text"/>, or <paramref name="text"/> itself.</summary>
    string Get(Assembly assembly, string text);

    /// <summary>
    /// The translation of a name declared in code (a content type, widget, page type or form component), looked up
    /// in every loaded assembly that has a <see cref="CmsStringsAttribute"/>, or <c>null</c>. A name an admin
    /// changed has no entry, so it is shown as typed.
    /// </summary>
    string? FindName(string? name);

    /// <summary>
    /// The translation of a message shown to an admin, or <see langword="null"/> when no package has one: an exact
    /// key (as <see cref="FindName"/>) or else a key with <c>{0}</c>-style placeholders that matches the whole
    /// message, the captured values put into the translation (each translated too when it is a known name). Lets
    /// services keep building English messages (MCP and logs read them as they are) while the admin shows them in
    /// its language.
    /// </summary>
    string? FindMessage(string? message);
}
