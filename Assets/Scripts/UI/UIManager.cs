using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Manages the AR canvas UI: status pill, artefact card (name/era/description),
/// phase toast, and bottom bar input. Audio-first — no chat history.
/// Preserves the public API used by ServerRestClient, ServerLiveClient, and ArtifactManager.
/// </summary>
public class UIManager : MonoBehaviour
{
    [Header("Status Pill")]
    [SerializeField] private StatusIndicator statusIndicator;

    [Header("Artefact Card")]
    [SerializeField] private CanvasGroup artefactCard;
    [SerializeField] private TextMeshProUGUI artefactNameLabel;
    [SerializeField] private TextMeshProUGUI artefactEraLabel;
    [SerializeField] private TextMeshProUGUI artefactDescriptionLabel;

    [Header("Phase Toast")]
    [SerializeField] private ToastController phaseToast;

    [Header("Bottom Bar")]
    [SerializeField] private Button holdToSpeakButton;
    [SerializeField] private TMP_InputField textInputField;
    [SerializeField] private Button sendTextButton;

    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;

    /// <summary>Fired when the user presses the speak button.</summary>
    public event Action OnSpeakPressed;

    /// <summary>Fired when the user releases the speak button.</summary>
    public event Action OnSpeakReleased;

    /// <summary>Fired when the user submits a text question.</summary>
    public event Action<string> OnTextSubmitted;

    private GuideState _currentState = GuideState.Scanning;

    private void Awake()
    {
        if (holdToSpeakButton != null)
        {
            var trigger = holdToSpeakButton.gameObject.AddComponent<HoldButtonHandler>();
            trigger.OnHoldStart += HandleSpeakPressed;
            trigger.OnHoldEnd += HandleSpeakReleased;
        }

        if (sendTextButton != null)
            sendTextButton.onClick.AddListener(HandleTextSubmit);

        // Card starts hidden until an artefact is recognised.
        HideArtefactCard();

        SetState(GuideState.Scanning);

        // Initialize the status pill based on the startup toggle.
        bool gmExists = GameManager.Instance != null;
        bool liveEnabled = gmExists && GameManager.Instance.IsLiveApiEnabled;
        Debug.Log($"[UIManager] GameManager exists: {gmExists}, IsLiveApiEnabled: {liveEnabled}");
        SetModeLabel(liveEnabled ? "LIVE: idle" : "REST");
    }

    // --------------------------------------------------------------------
    // Status pill — mapped from legacy text-based mode labels
    // --------------------------------------------------------------------

    /// <summary>
    /// Update the status pill. Accepts legacy label strings like "LIVE: ready"
    /// or "REST" and maps them to StatusIndicator.State + a short label.
    /// </summary>
    public void SetModeLabel(string text)
    {
        if (statusIndicator == null) return;

        if (string.IsNullOrEmpty(text))
        {
            statusIndicator.SetState(StatusIndicator.State.Disconnected);
            return;
        }

        string lowered = text.ToLowerInvariant();

        if (lowered.Contains("error") || lowered.Contains("fail"))
            statusIndicator.SetState(StatusIndicator.State.Error, text);
        else if (lowered.Contains("connect") || lowered.Contains("setup"))
            statusIndicator.SetState(StatusIndicator.State.Connecting, text);
        else if (lowered.Contains("ready") || lowered.Contains("rest") || lowered.Contains("idle"))
            statusIndicator.SetState(StatusIndicator.State.Connected, text);
        else
            statusIndicator.SetState(StatusIndicator.State.Connected, text);
    }

    // --------------------------------------------------------------------
    // Artefact card
    // --------------------------------------------------------------------

    /// <summary>Legacy entry point — sets just the artefact name/title.</summary>
    public void SetArtifactTitle(string title)
    {
        if (artefactNameLabel != null)
            artefactNameLabel.text = title ?? "";

        if (string.IsNullOrEmpty(title))
            HideArtefactCard();
        else
            ShowArtefactCard();
    }

    /// <summary>Set the full artefact card contents.</summary>
    public void SetArtefact(string name, string era, string description)
    {
        if (artefactNameLabel != null)
            artefactNameLabel.text = name ?? "";
        if (artefactEraLabel != null)
            artefactEraLabel.text = era ?? "";
        if (artefactDescriptionLabel != null)
            artefactDescriptionLabel.text = description ?? "";

        if (string.IsNullOrEmpty(name))
            HideArtefactCard();
        else
            ShowArtefactCard();
    }

    private void ShowArtefactCard()
    {
        if (artefactCard == null) return;
        artefactCard.gameObject.SetActive(true);
        artefactCard.alpha = 1f;
        artefactCard.interactable = true;
        artefactCard.blocksRaycasts = true;
    }

    private void HideArtefactCard()
    {
        if (artefactCard == null) return;
        artefactCard.alpha = 0f;
        artefactCard.interactable = false;
        artefactCard.blocksRaycasts = false;
        artefactCard.gameObject.SetActive(false);
    }

    // --------------------------------------------------------------------
    // State machine
    // --------------------------------------------------------------------

    /// <summary>Transition to a new guide state and update toast + input availability.</summary>
    public void SetState(GuideState state)
    {
        _currentState = state;
        bool hasArtifact = state != GuideState.Scanning;

        // Toast reflects the current phase.
        if (phaseToast != null)
        {
            switch (state)
            {
                case GuideState.Scanning:
                    phaseToast.ShowSticky("Scanning…", true);
                    break;
                case GuideState.Ready:
                    phaseToast.HideSticky();
                    break;
                case GuideState.Listening:
                    phaseToast.ShowSticky("Listening…", true);
                    break;
                case GuideState.Thinking:
                    phaseToast.ShowSticky("Thinking…", true);
                    break;
                case GuideState.Speaking:
                    phaseToast.ShowSticky("Speaking…", false);
                    break;
            }
        }

        // Hold-to-speak button is only tappable when the guide is idle or speaking
        // (speaking allows the user to interrupt).
        if (holdToSpeakButton != null)
        {
            holdToSpeakButton.gameObject.SetActive(hasArtifact);
            holdToSpeakButton.interactable = state == GuideState.Ready || state == GuideState.Speaking;
        }

        bool inputActive = hasArtifact && (state == GuideState.Ready || state == GuideState.Speaking);
        if (textInputField != null)
        {
            textInputField.gameObject.SetActive(inputActive);
            textInputField.interactable = inputActive;
        }
        if (sendTextButton != null)
        {
            sendTextButton.gameObject.SetActive(inputActive);
            sendTextButton.interactable = inputActive;
        }
    }

    public GuideState CurrentState => _currentState;
    public AudioSource AudioOut => audioSource;

    // --------------------------------------------------------------------
    // Input handlers
    // --------------------------------------------------------------------

    private void HandleSpeakPressed()
    {
        if (_currentState == GuideState.Ready || _currentState == GuideState.Speaking)
        {
            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();

            SetState(GuideState.Listening);
            OnSpeakPressed?.Invoke();
        }
    }

    private void HandleSpeakReleased()
    {
        if (_currentState == GuideState.Listening)
        {
            SetState(GuideState.Thinking);
            OnSpeakReleased?.Invoke();
        }
    }

    private void HandleTextSubmit()
    {
        if (textInputField == null) return;
        string question = textInputField.text.Trim();
        if (string.IsNullOrEmpty(question)) return;

        textInputField.text = "";
        OnTextSubmitted?.Invoke(question);
    }
}
