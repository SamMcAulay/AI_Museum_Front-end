using UnityEngine;

/// <summary>
/// Central manager that receives artifact detection events from ArtifactTracker,
/// resolves metadata from the ArtifactDatabase, and coordinates UI/AI responses.
/// Singleton — persists across the AR session.
/// </summary>
public class ArtifactManager : MonoBehaviour
{
    // ──────────────────────────────────────────────
    // Singleton
    // ──────────────────────────────────────────────

    public static ArtifactManager Instance { get; private set; }

    // ──────────────────────────────────────────────
    // Inspector
    // ──────────────────────────────────────────────

    [Header("References")]
    [SerializeField] private ArtifactTracker artifactTracker;
    [SerializeField] private ArtifactDatabase artifactDatabase;
    [SerializeField] private UIManager uiManager;
    [SerializeField] private ServerLiveClient liveClient;

    // ──────────────────────────────────────────────
    // State
    // ──────────────────────────────────────────────

    /// <summary>The artifact currently in focus (most recently detected).</summary>
    public ArtifactData ActiveArtifact { get; private set; }

    // ──────────────────────────────────────────────
    // Lifecycle
    // ──────────────────────────────────────────────

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        if (artifactTracker == null)
        {
            Debug.LogError("[ArtifactManager] ArtifactTracker reference is not assigned.", this);
            return;
        }

        artifactTracker.OnArtifactDetected += HandleArtifactDetected;
        artifactTracker.OnArtifactLost += HandleArtifactLost;
    }

    private void OnDisable()
    {
        if (artifactTracker != null)
        {
            artifactTracker.OnArtifactDetected -= HandleArtifactDetected;
            artifactTracker.OnArtifactLost -= HandleArtifactLost;
        }
    }

    // ──────────────────────────────────────────────
    // Handlers
    // ──────────────────────────────────────────────

    private void HandleArtifactDetected(string artifactId)
    {
        ArtifactData data = artifactDatabase.GetArtifact(artifactId);

        if (data == null)
        {
            Debug.LogWarning($"[ArtifactManager] No database entry for artifact '{artifactId}'.");
            return;
        }

        ActiveArtifact = data;
        Debug.Log($"[ArtifactManager] Active artifact set: {data.displayName}");

        if (uiManager != null)
        {
            uiManager.SetArtefact(data.displayName, data.era, data.shortDescription);
            uiManager.SetState(GuideState.Ready);
        }

        // If Live API mode is enabled, connect the WebSocket session
        if (GameManager.Instance != null && GameManager.Instance.IsLiveApiEnabled && liveClient != null)
        {
            liveClient.ConnectForArtifact(data.referenceImageName);
        }
    }

    private void HandleArtifactLost(string artifactId)
    {
        if (ActiveArtifact == null || ActiveArtifact.referenceImageName != artifactId)
            return;

        // Don't interrupt an active interaction — only reset if idle
        if (uiManager != null && uiManager.CurrentState != GuideState.Ready)
        {
            Debug.Log($"[ArtifactManager] Artifact lost but interaction in progress, keeping active.");
            return;
        }

        Debug.Log($"[ArtifactManager] Active artifact lost: {ActiveArtifact.displayName}");
        ActiveArtifact = null;

        // Disconnect live session if active
        if (liveClient != null)
            liveClient.Disconnect();

        if (uiManager != null)
        {
            uiManager.SetArtefact("", "", "");
            uiManager.SetState(GuideState.Scanning);
        }
    }
}
