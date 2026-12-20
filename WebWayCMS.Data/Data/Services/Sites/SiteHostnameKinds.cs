using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>Decides what each host name of a changed list serves, so a change never opens the admin on a public name.</summary>
public static class SiteHostnameKinds
{
    /// <summary>
    /// The kind of each of <paramref name="hostnames"/>: the one at the same position of <paramref name="requested"/>; else
    /// the one the name already has; else, for a new name, <see cref="SiteHostnameKind.Public"/> when
    /// <paramref name="kindsInUse"/> (the installation keeps its admin to certain names), or <see cref="SiteHostnameKind.Both"/>.
    /// Returns an error when <paramref name="requested"/> has another length or an unknown kind.
    /// </summary>
    public static (IReadOnlyDictionary<string, SiteHostnameKind> Kinds, string? ErrorMessage) Resolve(
        IReadOnlyList<string> hostnames,
        IReadOnlyList<string>? requested,
        IReadOnlyDictionary<string, SiteHostnameKind> existing,
        bool kindsInUse)
    {
        ArgumentNullException.ThrowIfNull(hostnames);
        ArgumentNullException.ThrowIfNull(existing);

        var kinds = new Dictionary<string, SiteHostnameKind>(StringComparer.Ordinal);
        if (requested != null && requested.Count != hostnames.Count)
            return (kinds, "Give one kind per host name, in the same order.");

        for (var i = 0; i < hostnames.Count; i++)
        {
            SiteHostnameKind kind;
            if (requested != null)
            {
                var name = Enum.GetNames<SiteHostnameKind>().FirstOrDefault(n => n.Equals(requested[i]?.Trim(), StringComparison.OrdinalIgnoreCase));
                if (name == null)
                    return (kinds, $"Unknown host name kind '{requested[i]}'. Use Public, Admin or Both.");
                kind = Enum.Parse<SiteHostnameKind>(name);
            }
            else if (SiteHostnames.Normalize(hostnames[i]) is not { } normalized || !existing.TryGetValue(normalized, out kind))
            {
                kind = kindsInUse ? SiteHostnameKind.Public : SiteHostnameKind.Both;
            }
            kinds.TryAdd(hostnames[i], kind);
        }
        return (kinds, null);
    }
}
