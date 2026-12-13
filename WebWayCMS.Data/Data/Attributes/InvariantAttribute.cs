namespace WebWayCMS.Data.Attributes;

/// <summary>
/// Marks a stored member whose value is owned by the default variant. A translation reads the value from the
/// default variant's version in the same read mode and keeps it on save, so editing another language can never
/// change it. On an upsert view-model property it documents the same rule for the form (the free culture
/// switcher shows such a field read-only); the boot check refuses a view-model property whose name has no
/// invariant member on the content DTO.
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class InvariantAttribute : Attribute
{
}
