namespace WebWayCMS.Forms;

/// <summary>Answers which content types a relation field can point at on this host.</summary>
public interface IRelationTargets
{
    /// <summary>Whether <paramref name="contentType"/> (the key or its singular) is installed.</summary>
    bool IsInstalled(string contentType);
}
