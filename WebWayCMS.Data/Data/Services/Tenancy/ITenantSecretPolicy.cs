namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Whether this installation may store the connection strings of tenant databases.</summary>
public interface ITenantSecretPolicy
{
    /// <summary>Why it may not, or null.</summary>
    string? Refusal { get; }

    /// <summary>Throws an <see cref="InvalidOperationException"/> with the <see cref="Refusal"/>, if there is one.</summary>
    void ThrowIfRefused();
}
