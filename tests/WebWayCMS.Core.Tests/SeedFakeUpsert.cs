using System.Text.Json.Serialization;

namespace WebWayCMS.Core.Tests;

/// <summary>
/// A stand-in upsert view model for the JSON content seeder tests: it declares the fields their seed items send,
/// since the field merger refuses names the model does not have.
/// </summary>
public sealed class SeedFakeUpsert
{
    public string? Title { get; set; }

    /// <summary>Left out of the serialized model while null, so a saved model shows no stray "NodeId" key.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ParentNodeId { get; set; }
}
