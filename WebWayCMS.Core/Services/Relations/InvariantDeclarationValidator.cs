using System.Reflection;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Attributes;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Services.Relations;

/// <summary>
/// Boot check: an upsert view model may mark a property <c>[Invariant]</c> only when its content DTO has
/// an invariant member of the same name. The DTO member is what the store overlays and the admin save keeps; a
/// view-model marker with nothing behind it would show the field read-only while silently saving the translation's
/// own value. The map is built from the DTOs, so this also catches a renamed DTO member.
/// </summary>
public static class InvariantDeclarationValidator
{
    public static void Validate(IContentWriteHandlerRegistry handlers, InvariantFieldMap invariants)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(invariants);

        foreach (var handler in handlers.All)
        {
            var dtoType = ContentDtoType(handler);
            if (dtoType == null)
                continue;

            var modelType = handler.CreateEmptyUpsertViewModel().GetType();
            foreach (var property in modelType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetCustomAttribute<InvariantAttribute>() is null)
                    continue;
                if (!invariants.IsInvariant(dtoType, property.Name))
                    throw new InvalidOperationException(
                        $"[Invariant] property '{modelType.Name}.{property.Name}' has no invariant member named "
                        + $"'{property.Name}' on content DTO '{dtoType.Name}'.");
            }
        }
    }

    /// <summary>The <c>TDto</c> of the handler's <see cref="ContentWriteHandler{TDto}"/> base, if it has one.</summary>
    private static Type? ContentDtoType(IContentWriteHandler handler)
    {
        for (var type = handler.GetType(); type != null; type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ContentWriteHandler<>))
                return type.GetGenericArguments()[0];
        }
        return null;
    }
}
