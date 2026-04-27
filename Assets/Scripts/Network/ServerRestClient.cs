using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

/// <summary>
/// Captures microphone audio on hold-to-speak, POSTs it to the backend,
/// and plays the returned audio response via the UIManager's AudioSource.
/// </summary>
public class ServerRestClient : MonoBehaviour
{
    [Header("Server")]
    [SerializeField] private string serverUrl = "https://your-railway-url.up.railway.app";

    [Header("Microphone")]
    [SerializeField] private int sampleRate = 16000;
    [SerializeField] private int maxRecordingSeconds = 30;

    [Header("References")]
    [SerializeField] private UIManager uiManager;

    private AudioClip _micClip;
    private bool _isRecording;
    private bool _micPermissionGranted;

    private IEnumerator Start()
    {
#if UNITY_ANDROID
        if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
        {
            Permission.RequestUserPermission(Permission.Microphone);
            // Wait until the user responds to the permission dialog
            yield return new WaitUntil(() =>
                Permission.HasUserAuthorizedPermission(Permission.Microphone) || _permissionCheckCount++ > 300);
        }
        _micPermissionGranted = Permission.HasUserAuthorizedPermission(Permission.Microphone);
        if (!_micPermissionGranted)
            Debug.LogError("[ServerRestClient] Microphone permission denied.");
#else
        // On non-Android platforms, Application.RequestUserAuthorization handles this
        yield return Application.RequestUserAuthorization(UserAuthorization.Microphone);
        _micPermissionGranted = Application.HasUserAuthorization(UserAuthorization.Microphone);
        if (!_micPermissionGranted)
            Debug.LogError("[ServerRestClient] Microphone authorization denied.");
#endif
    }

    private int _permissionCheckCount;

    private void OnEnable()
    {
        if (uiManager != null)
        {
            uiManager.OnSpeakPressed += StartRecording;
            uiManager.OnSpeakReleased += StopRecordingAndSend;
            uiManager.OnTextSubmitted += SendTextQuestion;
        }
    }

    private void OnDisable()
    {
        if (uiManager != null)
        {
            uiManager.OnSpeakPressed -= StartRecording;
            uiManager.OnSpeakReleased -= StopRecordingAndSend;
            uiManager.OnTextSubmitted -= SendTextQuestion;
        }
    }

    private void StartRecording()
    {
        if (GameManager.Instance != null && GameManager.Instance.IsLiveApiEnabled) return;
        if (_isRecording) return;

        if (!_micPermissionGranted)
        {
            Debug.LogError("[ServerRestClient] Microphone permission not granted.");
            uiManager.SetState(GuideState.Ready);
            return;
        }

        string mic = Microphone.devices.Length > 0 ? Microphone.devices[0] : null;
        if (mic == null)
        {
            Debug.LogError("[ServerRestClient] No microphone found.");
            uiManager.SetState(GuideState.Ready);
            return;
        }

        _micClip = Microphone.Start(mic, false, maxRecordingSeconds, sampleRate);
        _isRecording = true;
        Debug.Log("[ServerRestClient] Recording started.");
    }

    private void StopRecordingAndSend()
    {
        if (!_isRecording) return;

        string mic = Microphone.devices[0];
        int position = Microphone.GetPosition(mic);
        Microphone.End(mic);
        _isRecording = false;

        if (position == 0)
        {
            Debug.LogWarning("[ServerRestClient] No audio recorded.");
            uiManager.SetState(GuideState.Ready);
            return;
        }

        // Extract recorded samples (trim to actual length)
        float[] samples = new float[position * _micClip.channels];
        _micClip.GetData(samples, 0);

        byte[] wavBytes = EncodeToWav(samples, _micClip.channels, sampleRate);
        Debug.Log($"[ServerRestClient] Recorded {position} samples, {wavBytes.Length} bytes WAV.");

        string artifactId = ArtifactManager.Instance?.ActiveArtifact?.referenceImageName;
        if (string.IsNullOrEmpty(artifactId))
        {
            Debug.LogWarning("[ServerRestClient] No active artifact.");
            uiManager.SetState(GuideState.Ready);
            return;
        }

        StartCoroutine(SendAudioToServer(wavBytes, artifactId));
    }

    /// <summary>Send a text question instead of audio. Can be called from UI or code.</summary>
    public void SendTextQuestion(string question)
    {
        if (GameManager.Instance != null && GameManager.Instance.IsLiveApiEnabled) return;
        string artifactId = ArtifactManager.Instance?.ActiveArtifact?.referenceImageName;
        if (string.IsNullOrEmpty(artifactId))
        {
            Debug.LogWarning("[ServerRestClient] No active artifact.");
            return;
        }

        uiManager.SetState(GuideState.Thinking);
        StartCoroutine(SendTextToServer(question, artifactId));
    }

    private IEnumerator SendTextToServer(string question, string artifactId)
    {
        yield return new WaitForEndOfFrame();
        Texture2D screenTex = ScreenCapture.CaptureScreenshotAsTexture();
        string base64Image = null;
        if (screenTex != null)
        {
            // Scale down to 640x480 to keep the JSON payload size reasonable
            RenderTexture rt = RenderTexture.GetTemporary(640, 480);
            RenderTexture.active = rt;
            Graphics.Blit(screenTex, rt);
            Texture2D scaledTex = new Texture2D(640, 480, TextureFormat.RGB24, false);
            scaledTex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0);
            scaledTex.Apply();
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);

            byte[] imageBytes = scaledTex.EncodeToJPG(50);
            base64Image = Convert.ToBase64String(imageBytes);

            Destroy(screenTex);
            Destroy(scaledTex);
        }

        string url = $"{serverUrl.TrimEnd('/')}/api/ask/text";
        string jsonBody = JsonUtility.ToJson(new TextAskRequest { artifactId = artifactId, question = question, imageBase64 = base64Image });

        using var request = new UnityWebRequest(url, "POST");
        request.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(jsonBody));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");

        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[ServerRestClient] Text request failed: {request.error}");
            uiManager.SetState(GuideState.Ready);
            yield break;
        }

        yield return HandleAudioResponse(request.downloadHandler.data);
    }

    private IEnumerator SendAudioToServer(byte[] wavBytes, string artifactId)
    {
        yield return new WaitForEndOfFrame();
        Texture2D screenTex = ScreenCapture.CaptureScreenshotAsTexture();
        string base64Image = null;
        if (screenTex != null)
        {
            // Use 256x256 to minimize header size. It usually comes out ~3-5KB heavily compressed.
            RenderTexture rt = RenderTexture.GetTemporary(256, 256);
            RenderTexture.active = rt;
            Graphics.Blit(screenTex, rt);
            Texture2D scaledTex = new Texture2D(256, 256, TextureFormat.RGB24, false);
            scaledTex.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
            scaledTex.Apply();
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);

            byte[] imageBytes = scaledTex.EncodeToJPG(30); // Heavily compress for header
            base64Image = Convert.ToBase64String(imageBytes);

            Destroy(screenTex);
            Destroy(scaledTex);
        }

        string url = $"{serverUrl.TrimEnd('/')}/api/ask";

        using var request = new UnityWebRequest(url, "POST");
        request.uploadHandler = new UploadHandlerRaw(wavBytes);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/octet-stream");
        request.SetRequestHeader("x-artifact-id", artifactId);

        if (!string.IsNullOrEmpty(base64Image))
        {
            request.SetRequestHeader("x-image-base64", base64Image);
        }

        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[ServerRestClient] Request failed: {request.error}");
            uiManager.SetState(GuideState.Ready);
            yield break;
        }

        yield return HandleAudioResponse(request.downloadHandler.data);
    }

    private IEnumerator HandleAudioResponse(byte[] responseBytes)
    {
        Debug.Log($"[ServerRestClient] Received {responseBytes.Length} bytes audio response.");

        AudioClip clip = DecodeWav(responseBytes);
        if (clip == null)
        {
            Debug.LogError("[ServerRestClient] Failed to decode response audio.");
            uiManager.SetState(GuideState.Ready);
            yield break;
        }

        uiManager.SetState(GuideState.Speaking);
        AudioSource audio = uiManager.AudioOut;
        audio.clip = clip;
        audio.Play();

        yield return new WaitWhile(() => audio.isPlaying);
        uiManager.SetState(GuideState.Ready);
    }

    private static byte[] EncodeToWav(float[] samples, int channels, int sampleRate)
    {
        int sampleCount = samples.Length;
        int bitsPerSample = 16;
        int byteRate = sampleRate * channels * (bitsPerSample / 8);
        int blockAlign = channels * (bitsPerSample / 8);
        int dataSize = sampleCount * (bitsPerSample / 8);
        int fileSize = 44 + dataSize;

        byte[] wav = new byte[fileSize];

        // RIFF header
        System.Text.Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0);
        BitConverter.GetBytes(fileSize - 8).CopyTo(wav, 4);
        System.Text.Encoding.ASCII.GetBytes("WAVE").CopyTo(wav, 8);

        // fmt chunk
        System.Text.Encoding.ASCII.GetBytes("fmt ").CopyTo(wav, 12);
        BitConverter.GetBytes(16).CopyTo(wav, 16);
        BitConverter.GetBytes((short)1).CopyTo(wav, 20);
        BitConverter.GetBytes((short)channels).CopyTo(wav, 22);
        BitConverter.GetBytes(sampleRate).CopyTo(wav, 24);
        BitConverter.GetBytes(byteRate).CopyTo(wav, 28);
        BitConverter.GetBytes((short)blockAlign).CopyTo(wav, 32);
        BitConverter.GetBytes((short)bitsPerSample).CopyTo(wav, 34);

        // data chunk
        System.Text.Encoding.ASCII.GetBytes("data").CopyTo(wav, 36);
        BitConverter.GetBytes(dataSize).CopyTo(wav, 40);

        // Convert float samples to 16-bit PCM
        int offset = 44;
        for (int i = 0; i < sampleCount; i++)
        {
            float clamped = Mathf.Clamp(samples[i], -1f, 1f);
            short pcm = (short)(clamped * 32767);
            BitConverter.GetBytes(pcm).CopyTo(wav, offset);
            offset += 2;
        }

        return wav;
    }

    private static AudioClip DecodeWav(byte[] wavData)
    {
        if (wavData.Length < 44) return null;

        int channels = BitConverter.ToInt16(wavData, 22);
        int sampleRate = BitConverter.ToInt32(wavData, 24);
        int bitsPerSample = BitConverter.ToInt16(wavData, 34);
        int dataSize = BitConverter.ToInt32(wavData, 40);
        int sampleCount = dataSize / (bitsPerSample / 8);

        float[] samples = new float[sampleCount];

        if (bitsPerSample == 16)
        {
            for (int i = 0; i < sampleCount; i++)
            {
                int byteIndex = 44 + i * 2;
                if (byteIndex + 1 >= wavData.Length) break;
                short pcm = BitConverter.ToInt16(wavData, byteIndex);
                samples[i] = pcm / 32768f;
            }
        }
        else if (bitsPerSample == 24)
        {
            for (int i = 0; i < sampleCount; i++)
            {
                int byteIndex = 44 + i * 3;
                if (byteIndex + 2 >= wavData.Length) break;
                int val = wavData[byteIndex] | (wavData[byteIndex + 1] << 8) | (wavData[byteIndex + 2] << 16);
                if ((val & 0x800000) != 0) val |= unchecked((int)0xFF000000);
                samples[i] = val / 8388608f;
            }
        }

        AudioClip clip = AudioClip.Create("ServerResponse", sampleCount / channels, channels, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    [Serializable]
    private struct TextAskRequest
    {
        public string artifactId;
        public string question;
        public string imageBase64;
    }
}
