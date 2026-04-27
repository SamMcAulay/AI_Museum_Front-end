using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

/// <summary>
/// Detects tracked images via AR Foundation and spawns an AR context canvas
/// at each recognized artifact's position. Notifies listeners when artifacts
/// are added, updated, or removed.
/// </summary>
[RequireComponent(typeof(ARTrackedImageManager))]
public class ArtifactTracker : MonoBehaviour
{
    // ──────────────────────────────────────────────
    // Inspector fields
    // ──────────────────────────────────────────────

    [Header("Tracking")]
    [Tooltip("Maximum number of images that can be tracked simultaneously.")]
    [SerializeField] private int maxSimultaneousImages = 4;

    // ──────────────────────────────────────────────
    // Events — other systems subscribe to these
    // ──────────────────────────────────────────────

    /// <summary>Fired when a new artifact image is first detected. Payload is the reference image name.</summary>
    public event Action<string> OnArtifactDetected;

    /// <summary>Fired when a previously tracked artifact is lost. Payload is the reference image name.</summary>
    public event Action<string> OnArtifactLost;

    // ──────────────────────────────────────────────
    // Runtime state
    // ──────────────────────────────────────────────

    private ARTrackedImageManager _imageManager;

    // Tracks which artifact IDs are currently being tracked
    private readonly HashSet<string> _trackedIds = new();

    // ──────────────────────────────────────────────
    // Lifecycle
    // ──────────────────────────────────────────────

    private void Awake()
    {
        _imageManager = GetComponent<ARTrackedImageManager>();
    }

    private void OnEnable()
    {
        _imageManager.trackablesChanged.AddListener(OnTrackablesChanged);
    }

    private void OnDisable()
    {
        _imageManager.trackablesChanged.RemoveListener(OnTrackablesChanged);
    }

    // ──────────────────────────────────────────────
    // Tracked-image callbacks
    // ──────────────────────────────────────────────

    private void OnTrackablesChanged(ARTrackablesChangedEventArgs<ARTrackedImage> args)
    {
        foreach (var added in args.added)
            HandleImageAdded(added);

        foreach (var updated in args.updated)
            HandleImageUpdated(updated);

        foreach (var removed in args.removed)
            HandleImageRemoved(removed.Value);
    }

    private void HandleImageAdded(ARTrackedImage trackedImage)
    {
        string artifactId = trackedImage.referenceImage.name;

        if (_trackedIds.Contains(artifactId))
            return;

        if (_trackedIds.Count >= maxSimultaneousImages)
        {
            Debug.LogWarning($"[ArtifactTracker] Max simultaneous images ({maxSimultaneousImages}) reached. Ignoring '{artifactId}'.");
            return;
        }

        _trackedIds.Add(artifactId);
        Debug.Log($"[ArtifactTracker] Detected artifact: {artifactId}");
        OnArtifactDetected?.Invoke(artifactId);
    }

    private void HandleImageUpdated(ARTrackedImage trackedImage)
    {
        string artifactId = trackedImage.referenceImage.name;
        bool isTracking = trackedImage.trackingState == TrackingState.Tracking;

        if (isTracking && !_trackedIds.Contains(artifactId))
        {
            _trackedIds.Add(artifactId);
            OnArtifactDetected?.Invoke(artifactId);
        }
        else if (!isTracking && _trackedIds.Contains(artifactId))
        {
            _trackedIds.Remove(artifactId);
            OnArtifactLost?.Invoke(artifactId);
        }
    }

    private void HandleImageRemoved(ARTrackedImage trackedImage)
    {
        string artifactId = trackedImage.referenceImage.name;

        if (!_trackedIds.Remove(artifactId))
            return;

        Debug.Log($"[ArtifactTracker] Lost artifact: {artifactId}");
        OnArtifactLost?.Invoke(artifactId);
    }

    // ──────────────────────────────────────────────
    // Public API
    // ──────────────────────────────────────────────

    /// <summary>Returns true if the given artifact is currently being tracked.</summary>
    public bool IsTracking(string artifactId) => _trackedIds.Contains(artifactId);

    /// <summary>Returns all currently tracked artifact IDs.</summary>
    public IReadOnlyCollection<string> GetTrackedArtifactIds() => _trackedIds;
}
