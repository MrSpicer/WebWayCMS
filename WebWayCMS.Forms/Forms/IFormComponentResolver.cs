namespace WebWayCMS.Forms;

/// <summary>
/// Pure logic over <see cref="IFormComponentRegistry"/>, unit-testable without a database.
/// Resolves the best form component for a given <see cref="FormPropertyInfo"/>.
/// </summary>
public interface IFormComponentResolver
{
    Task<FormComponentInfo?> ResolveAsync(FormPropertyInfo prop, CancellationToken ct = default);
}
