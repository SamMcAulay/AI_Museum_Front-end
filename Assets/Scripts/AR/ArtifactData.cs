using UnityEngine;

/// <summary>
/// Holds metadata for a single museum artifact.
/// Referenced by the ArtifactDatabase ScriptableObject.
/// </summary>
[System.Serializable]
public class ArtifactData
{
    [Tooltip("Must exactly match the name in the XRReferenceImageLibrary.")]
    public string referenceImageName;

    public string displayName;

    [Tooltip("Short era/date line shown under the title (e.g. 'c. 1503', 'Ming Dynasty').")]
    public string era;

    [TextArea(3, 8)]
    public string shortDescription;

    [TextArea(5, 15)]
    public string fullContext;
}
