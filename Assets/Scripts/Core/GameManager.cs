using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Persists across scenes via DontDestroyOnLoad.
/// Stores the API mode toggle selected on the Startup screen.
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    /// <summary>
    /// When true the app will use the Realtime (Live) API for streaming
    /// voice-to-voice. When false it will use the standard REST API
    /// (STT → LLM → TTS pipeline).
    /// </summary>
    public bool IsLiveApiEnabled { get; set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>Called by the UI toggle's OnValueChanged event.</summary>
    public void SetLiveApiEnabled(bool enabled)
    {
        IsLiveApiEnabled = enabled;
        Debug.Log($"[GameManager] SetLiveApiEnabled({enabled}) called.");
    }

    /// <summary>Loads the AR scene. Call from the Start button.</summary>
    public void StartARSession()
    {
        SceneManager.LoadScene("ARScene");
    }
}
