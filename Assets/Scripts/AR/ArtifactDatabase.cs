using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ScriptableObject holding all artifact metadata.
/// Create via Assets → Create → Museum Tour → Artifact Database.
/// </summary>
[CreateAssetMenu(fileName = "ArtifactDatabase", menuName = "Museum Tour/Artifact Database")]
public class ArtifactDatabase : ScriptableObject
{
    [SerializeField] private List<ArtifactData> artifacts = new();

    private Dictionary<string, ArtifactData> _lookup;

    /// <summary>Builds the lookup dictionary on first access.</summary>
    private void BuildLookup()
    {
        _lookup = new Dictionary<string, ArtifactData>();
        foreach (var artifact in artifacts)
        {
            if (string.IsNullOrEmpty(artifact.referenceImageName))
                continue;

            if (!_lookup.TryAdd(artifact.referenceImageName, artifact))
                Debug.LogWarning($"[ArtifactDatabase] Duplicate reference image name: {artifact.referenceImageName}");
        }
    }

    /// <summary>Look up artifact data by the reference image name.</summary>
    public ArtifactData GetArtifact(string referenceImageName)
    {
        if (_lookup == null)
            BuildLookup();

        _lookup.TryGetValue(referenceImageName, out ArtifactData data);
        return data;
    }

    /// <summary>Returns all artifact entries.</summary>
    public IReadOnlyList<ArtifactData> GetAll() => artifacts;
}
