namespace WebWayCMS.Models.Dashboard;

/// <summary>User counts by account state (soft-deleted users left out).</summary>
public sealed record DashboardUserSummary(int Active, int Unconfirmed, int Locked)
{
    public int Total => Active + Unconfirmed + Locked;
}
