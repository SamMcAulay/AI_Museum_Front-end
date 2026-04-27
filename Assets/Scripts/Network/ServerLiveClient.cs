using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

/// <summary>
/// Streams microphone audio to the backend WebSocket proxy and plays back
/// Gemini Live API audio responses in real time. Supports barge-in interruption.
/// </summary>
public class ServerLiveClient : MonoBehaviour
{
    [Header("Server")]
    [SerializeField] private string serverUrl = "wss://your-railway-url.up.railway.app/ws";

    [Header("Microphone")]
    [SerializeField] private int sampleRate = 16000;
    [SerializeField] private int maxRecordingSeconds = 30;

    [Header("References")]
    [SerializeField] private UIManager uiManager;

    // WebSocket
    private ClientWebSocket _ws;
    private CancellationTokenSource _cts;
    private bool _isConnected;
    // ClientWebSocket.SendAsync is NOT thread-safe — serialize all sends through this lock
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    // Microphone
    private AudioClip _micClip;
    private bool _isRecording;
    private int _lastMicPosition;
    private Coroutine _micStreamCoroutine;
    private bool _micPermissionGranted;
    private int _permissionCheckCount;

    // Audio playback — ring buffer of received PCM chunks
    private readonly Queue<float[]> _audioQueue = new();
    private AudioSource _audioSource;
    private AudioClip _streamClip;
    private const int StreamClipSamples = 24000 * 60; // 60s buffer at 24kHz
    private const int StreamSampleRate = 24000;        // Gemini output rate
    private long _writeHead;
    private int _playLaps;
    private bool _isPlaying;

    // ──────────────────────────────────────────────
    // Lifecycle
    // ──────────────────────────────────────────────

    private IEnumerator Start()
    {
#if UNITY_ANDROID
        if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
        {
            Permission.RequestUserPermission(Permission.Microphone);
            yield return new WaitUntil(() =>
                Permission.HasUserAuthorizedPermission(Permission.Microphone) || _permissionCheckCount++ > 300);
        }
        _micPermissionGranted = Permission.HasUserAuthorizedPermission(Permission.Microphone);
        if (!_micPermissionGranted)
            Debug.LogError("[ServerLiveClient] Microphone permission denied.");
#else
        yield return Application.RequestUserAuthorization(UserAuthorization.Microphone);
        _micPermissionGranted = Application.HasUserAuthorization(UserAuthorization.Microphone);
        if (!_micPermissionGranted)
            Debug.LogError("[ServerLiveClient] Microphone authorization denied.");
#endif
    }

    private void OnEnable()
    {
        if (uiManager != null)
        {
            uiManager.OnSpeakPressed += HandleSpeakPressed;
            uiManager.OnSpeakReleased += HandleSpeakReleased;
            uiManager.OnTextSubmitted += HandleTextSubmitted;
        }
    }

    private void OnDisable()
    {
        if (uiManager != null)
        {
            uiManager.OnSpeakPressed -= HandleSpeakPressed;
            uiManager.OnSpeakReleased -= HandleSpeakReleased;
            uiManager.OnTextSubmitted -= HandleTextSubmitted;
        }
        Disconnect();
    }

    private void HandleTextSubmitted(string question)
    {
        if (!_isConnected || _ws == null || _ws.State != WebSocketState.Open)
        {
            Debug.LogWarning("[ServerLiveClient] Cannot send text — not connected.");
            return;
        }

        if (string.IsNullOrWhiteSpace(question)) return;

        // Interrupt any in-flight playback so the response replaces it.
        StopPlayback();

        Debug.Log($"[ServerLiveClient] Sending text question: {question}");
        uiManager.SetState(GuideState.Thinking);

        var msg = JsonUtility.ToJson(new WsTextMessage { type = "text", text = question });
        _ = SendText(msg);
    }

    private void OnDestroy()
    {
        Disconnect();
    }

    // ──────────────────────────────────────────────
    // Public API — called by ArtifactManager
    // ──────────────────────────────────────────────

    /// <summary>Connect to the live WebSocket and set up a session for the given artifact.</summary>
    public void ConnectForArtifact(string artifactId)
    {
        StartCoroutine(ConnectAndSetup(artifactId));
    }

    /// <summary>Disconnect the live session (e.g. when artifact is lost).</summary>
    public void Disconnect()
    {
        StopRecording();
        StopPlayback();
        if (_isConnected && uiManager != null)
            uiManager.SetModeLabel("LIVE: idle");
        _isConnected = false;

        if (_cts != null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
        }

        if (_ws != null)
        {
            if (_ws.State == WebSocketState.Open || _ws.State == WebSocketState.Connecting)
            {
                try { _ = _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None); }
                catch { /* ignore */ }
            }
            _ws.Dispose();
            _ws = null;
        }
    }

    // ──────────────────────────────────────────────
    // Connection
    // ──────────────────────────────────────────────

    private IEnumerator ConnectAndSetup(string artifactId)
    {
        Disconnect();

        _cts = new CancellationTokenSource();
        _ws = new ClientWebSocket();

        Debug.Log($"[ServerLiveClient] Connecting to {serverUrl}...");
        uiManager.SetModeLabel("LIVE: connecting...");

        var connectTask = _ws.ConnectAsync(new Uri(serverUrl), _cts.Token);
        yield return new WaitUntil(() => connectTask.IsCompleted);

        if (connectTask.IsFaulted || _ws.State != WebSocketState.Open)
        {
            Debug.LogError($"[ServerLiveClient] Connection failed: {connectTask.Exception?.InnerException?.Message}");
            uiManager.SetModeLabel("LIVE: connect failed");
            uiManager.SetState(GuideState.Ready);
            yield break;
        }

        _isConnected = true;
        Debug.Log("[ServerLiveClient] WebSocket connected.");
        uiManager.SetModeLabel("LIVE: setup...");

        // Start receive loop on background thread
        _ = ReceiveLoop(_cts.Token);

        // Send setup message
        var setup = JsonUtility.ToJson(new WsMessage { type = "setup", artifactId = artifactId });
        var sendTask = SendText(setup);
        yield return new WaitUntil(() => sendTask.IsCompleted);

        Debug.Log($"[ServerLiveClient] Setup sent for artifact: {artifactId}");
    }

    // ──────────────────────────────────────────────
    // Send / Receive
    // ──────────────────────────────────────────────

    private async Task SendText(string text)
    {
        if (_ws == null || _ws.State != WebSocketState.Open) return;
        var bytes = Encoding.UTF8.GetBytes(text);

        await _sendLock.WaitAsync(_cts.Token);
        try
        {
            if (_ws.State != WebSocketState.Open) return;
            await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, _cts.Token);
        }
        catch (OperationCanceledException) { /* expected on disconnect */ }
        catch (Exception ex)
        {
            Debug.LogError($"[ServerLiveClient] SendText failed: {ex.Message}");
        }
        finally
        {
            try { _sendLock.Release(); } catch { /* disposed */ }
        }
    }

    private async Task ReceiveLoop(CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        var msgBuffer = new List<byte>();

        try
        {
            while (_ws != null && _ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var result = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    Debug.Log("[ServerLiveClient] Server closed connection.");
                    break;
                }

                msgBuffer.AddRange(new ArraySegment<byte>(buffer, 0, result.Count));

                if (result.EndOfMessage)
                {
                    var json = Encoding.UTF8.GetString(msgBuffer.ToArray());
                    msgBuffer.Clear();
                    HandleServerMessage(json);
                }
            }
        }
        catch (OperationCanceledException) { /* expected on disconnect */ }
        catch (Exception ex)
        {
            Debug.LogError($"[ServerLiveClient] Receive error: {ex.Message}");
        }
    }

    private void HandleServerMessage(string json)
    {
        // Parse on main thread via dispatch
        MainThreadDispatcher.Enqueue(() =>
        {
            var msg = JsonUtility.FromJson<WsServerMessage>(json);

            if (msg.type == "ready")
            {
                Debug.Log("[ServerLiveClient] Session ready.");
                uiManager.SetModeLabel("LIVE: ready");
            }
            else if (msg.type == "audio")
            {
                EnqueueAudioChunk(msg.data);
                if (!_isPlaying)
                {
                    uiManager.SetState(GuideState.Speaking);
                    StartPlayback();
                }
            }
            else if (msg.type == "turnComplete")
            {
                Debug.Log("[ServerLiveClient] AI turn complete.");
                // Playback will finish naturally as the queue drains
            }
            else if (msg.type == "interrupted")
            {
                Debug.Log("[ServerLiveClient] AI generation interrupted.");
                ClearAudioQueue();
            }
            else if (msg.type == "error")
            {
                Debug.LogError($"[ServerLiveClient] Server error: {msg.message}");
                uiManager.SetModeLabel($"LIVE: error ({msg.message})");
                uiManager.SetState(GuideState.Ready);
            }
        });
    }

    // ──────────────────────────────────────────────
    // Microphone streaming
    // ──────────────────────────────────────────────

    private void HandleSpeakPressed()
    {
        if (!_isConnected || !_micPermissionGranted) return;

        // Barge-in: stop playback and notify server
        if (_isPlaying)
        {
            StopPlayback();
            ClearAudioQueue();
            _ = SendText(JsonUtility.ToJson(new WsMessage { type = "interrupt" }));
        }

        StartRecording();
    }

    private void HandleSpeakReleased()
    {
        StopRecording();
        if (_isConnected)
            _ = SendText(JsonUtility.ToJson(new WsMessage { type = "endAudio" }));
    }

    private void StartRecording()
    {
        if (_isRecording) return;

        string mic = Microphone.devices.Length > 0 ? Microphone.devices[0] : null;
        if (mic == null)
        {
            Debug.LogError("[ServerLiveClient] No microphone found.");
            return;
        }

        _micClip = Microphone.Start(mic, true, maxRecordingSeconds, sampleRate);
        _isRecording = true;
        _lastMicPosition = 0;
        uiManager.SetState(GuideState.Listening);
        Debug.Log("[ServerLiveClient] Recording started (streaming).");

        _micStreamCoroutine = StartCoroutine(StreamMicrophoneData());
    }

    private void StopRecording()
    {
        if (!_isRecording) return;

        if (_micStreamCoroutine != null)
        {
            StopCoroutine(_micStreamCoroutine);
            _micStreamCoroutine = null;
        }

        if (Microphone.devices.Length > 0)
            Microphone.End(Microphone.devices[0]);

        _isRecording = false;
        uiManager.SetState(GuideState.Thinking);
        Debug.Log("[ServerLiveClient] Recording stopped.");
    }

    /// <summary>Continuously sends microphone PCM chunks to the server while recording.</summary>
    private IEnumerator StreamMicrophoneData()
    {
        // Send chunks every ~100ms
        var interval = new WaitForSeconds(0.1f);
        string mic = Microphone.devices[0];

        while (_isRecording)
        {
            yield return interval;

            int currentPos = Microphone.GetPosition(mic);
            if (currentPos == _lastMicPosition) continue;

            int samplesToRead;
            if (currentPos > _lastMicPosition)
            {
                samplesToRead = currentPos - _lastMicPosition;
            }
            else
            {
                // Wrapped around the circular buffer
                samplesToRead = (_micClip.samples - _lastMicPosition) + currentPos;
            }

            if (samplesToRead <= 0) continue;

            float[] samples = new float[samplesToRead];
            _micClip.GetData(samples, _lastMicPosition);
            _lastMicPosition = currentPos;

            // Convert float PCM to 16-bit PCM bytes, then base64
            byte[] pcmBytes = FloatToPcm16(samples);
            string base64 = Convert.ToBase64String(pcmBytes);

            _ = SendText(JsonUtility.ToJson(new WsAudioMessage { type = "audio", data = base64 }));
        }
    }

    // ──────────────────────────────────────────────
    // Audio playback (streaming)
    // ──────────────────────────────────────────────

    private void EnqueueAudioChunk(string base64Pcm)
    {
        byte[] pcmBytes = Convert.FromBase64String(base64Pcm);
        float[] samples = Pcm16ToFloat(pcmBytes);
        _audioQueue.Enqueue(samples);
    }

    private void StartPlayback()
    {
        if (_isPlaying) return;
        _isPlaying = true;
        _writeHead = 0;
        _playLaps = 0;

        _audioSource = uiManager.AudioOut;

        // Create a streaming AudioClip
        _streamClip = AudioClip.Create("LiveStream", StreamClipSamples, 1, StreamSampleRate, false);
        _audioSource.clip = _streamClip;
        _audioSource.loop = true;

        // Pre-write any chunks already queued BEFORE Play(), so the play head
        // doesn't start on silence and race past the first real samples.
        while (_audioQueue.Count > 0)
        {
            float[] chunk = _audioQueue.Dequeue();
            _streamClip.SetData(chunk, (int)(_writeHead % StreamClipSamples));
            _writeHead += chunk.Length;
        }

        _audioSource.timeSamples = 0;
        _audioSource.Play();

        StartCoroutine(DrainAudioQueue());
    }

    private void StopPlayback()
    {
        _isPlaying = false;

        if (_audioSource != null && _audioSource.isPlaying)
            _audioSource.Stop();

        if (_audioSource != null)
            _audioSource.clip = null;

        if (!(_isRecording || (_ws != null && _isConnected)))
            uiManager.SetState(GuideState.Ready);
    }

    private void ClearAudioQueue()
    {
        _audioQueue.Clear();
    }

    /// <summary>Writes queued audio chunks into the streaming AudioClip ahead of the play head.</summary>
    private IEnumerator DrainAudioQueue()
    {
        // Track silence to detect when AI is done
        float silenceTimer = 0f;

        while (_isPlaying)
        {
            if (_audioQueue.Count > 0)
            {
                silenceTimer = 0f;

                while (_audioQueue.Count > 0)
                {
                    float[] chunk = _audioQueue.Dequeue();
                    _streamClip.SetData(chunk, (int)(_writeHead % StreamClipSamples));
                    _writeHead += chunk.Length;
                }
            }
            else
            {
                silenceTimer += 0.05f;
                // If no new audio for 1.5s after we started receiving, assume done
                if (silenceTimer > 1.5f && _writeHead > 0)
                {
                    // Wait for the play head to actually reach the write head before
                    // stopping. AudioSource.timeSamples wraps at StreamClipSamples when
                    // the clip loops, so count laps by watching for decreases.
                    int lastTs = _audioSource.timeSamples;
                    int laps = _playLaps;
                    while (_isPlaying && _audioQueue.Count == 0)
                    {
                        int ts = _audioSource.timeSamples;
                        if (ts < lastTs) laps++;           // wrapped
                        lastTs = ts;
                        long playedTotal = (long)laps * StreamClipSamples + ts;
                        if (playedTotal >= _writeHead) break;
                        yield return null;
                    }
                    _playLaps = laps;
                    if (_audioQueue.Count > 0) continue; // more audio arrived, keep playing
                    StopPlayback();
                    uiManager.SetState(GuideState.Ready);
                    yield break;
                }
            }

            yield return new WaitForSeconds(0.05f);
        }
    }

    // ──────────────────────────────────────────────
    // PCM conversion utilities
    // ──────────────────────────────────────────────

    private static byte[] FloatToPcm16(float[] samples)
    {
        byte[] bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short pcm = (short)(Mathf.Clamp(samples[i], -1f, 1f) * 32767);
            BitConverter.GetBytes(pcm).CopyTo(bytes, i * 2);
        }
        return bytes;
    }

    private static float[] Pcm16ToFloat(byte[] pcmBytes)
    {
        int sampleCount = pcmBytes.Length / 2;
        float[] samples = new float[sampleCount];
        for (int i = 0; i < sampleCount; i++)
        {
            short pcm = BitConverter.ToInt16(pcmBytes, i * 2);
            samples[i] = pcm / 32768f;
        }
        return samples;
    }

    // ──────────────────────────────────────────────
    // Message types
    // ──────────────────────────────────────────────

    [Serializable]
    private struct WsMessage
    {
        public string type;
        public string artifactId;
    }

    [Serializable]
    private struct WsAudioMessage
    {
        public string type;
        public string data;
    }

    [Serializable]
    private struct WsTextMessage
    {
        public string type;
        public string text;
    }

    [Serializable]
    private struct WsServerMessage
    {
        public string type;
        public string data;
        public string message;
    }
}

/// <summary>
/// Dispatches actions from background threads to the Unity main thread.
/// Attach this component to a persistent GameObject in the scene.
/// </summary>
public class MainThreadDispatcher : MonoBehaviour
{
    private static MainThreadDispatcher _instance;
    private static readonly Queue<Action> _queue = new();

    public static void Enqueue(Action action)
    {
        if (_instance == null)
        {
            var go = new GameObject("MainThreadDispatcher");
            _instance = go.AddComponent<MainThreadDispatcher>();
            DontDestroyOnLoad(go);
        }

        lock (_queue)
        {
            _queue.Enqueue(action);
        }
    }

    private void Update()
    {
        lock (_queue)
        {
            while (_queue.Count > 0)
                _queue.Dequeue()?.Invoke();
        }
    }
}
