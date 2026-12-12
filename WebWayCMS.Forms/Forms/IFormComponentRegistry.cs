using WebWayCMS.Attributes;

namespace WebWayCMS.Forms;

/// <summary>
/// Read-only registry of available form components, backed by the
/// <c>FormComponentRegistration</c> content type. The registrations are loaded from the database and cached:
/// callers that can await use the <c>Async</c> getters, which never block a thread on the load; the synchronous
/// getters are for synchronous callers only.
/// </summary>
public interface IFormComponentRegistry
{
    FormComponentInfo? GetByName(string name);
    Task<FormComponentInfo?> GetByNameAsync(string name, CancellationToken ct = default);
    FormComponentInfo? GetForEditorType(EditorType editorType);
    Task<FormComponentInfo?> GetForEditorTypeAsync(EditorType editorType, CancellationToken ct = default);
    FormComponentInfo? GetDefaultFor(Type clrType);
    Task<FormComponentInfo?> GetDefaultForAsync(Type clrType, CancellationToken ct = default);
    IReadOnlyList<FormComponentInfo> GetAll();
    Task<IReadOnlyList<FormComponentInfo>> GetAllAsync(CancellationToken ct = default);
    void Invalidate();
}
