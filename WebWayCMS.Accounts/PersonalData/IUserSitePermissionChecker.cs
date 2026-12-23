namespace WebWayCMS.Accounts.PersonalData;

/// <summary>Asks whether a user holds a named permission on each of several sites (a personal data action spans them).</summary>
public interface IUserSitePermissionChecker
{
    /// <summary>True when <paramref name="actorId"/> holds <paramref name="permission"/> on every site in <paramref name="siteIds"/>.</summary>
    Task<bool> AllowsAsync(
        string actorId, string permission, IReadOnlyCollection<Guid> siteIds, CancellationToken ct = default);
}
