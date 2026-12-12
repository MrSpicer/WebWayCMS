namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>A guard's answer: allowed, or refused with the reason the caller shows.</summary>
public sealed record ContentGuardDecision(bool Allowed, string? Reason)
{
    /// <summary>The action may go ahead (as far as this guard is concerned).</summary>
    public static ContentGuardDecision Allow { get; } = new(true, null);

    /// <summary>The action is refused; <paramref name="reason"/> is shown to the caller.</summary>
    public static ContentGuardDecision Deny(string reason) => new(false, reason);
}
