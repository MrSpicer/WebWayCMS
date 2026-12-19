namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// The async-flow state behind <see cref="ISiteScope"/>. It is shared by every instance, so a scope opened through one
/// is seen by all.
/// </summary>
public sealed class SiteScope : ISiteScope
{
    private static readonly AsyncLocal<Selection?> Current = new();

    public bool IsOpen => Current.Value != null;

    public Guid? SiteId => Current.Value?.SiteId;

    public IDisposable Use(Guid siteId)
    {
        if (siteId == Guid.Empty)
            throw new ArgumentException("A site id is required.", nameof(siteId));
        return Open(new Selection(siteId));
    }

    public IDisposable UseNoSite() => Open(new Selection(null));

    private static Lease Open(Selection selection)
    {
        var previous = Current.Value;
        Current.Value = selection;
        return new Lease(previous);
    }

    private sealed record Selection(Guid? SiteId);

    private sealed class Lease(Selection? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
