using System;
using Klaxon.Acoustics;
using Klaxon.Networking;
using Klaxon.Settings;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Klaxon.Voice
{
    /// <summary>
    /// Persistent FishNet 3D Proximity VOIP engine implementing IVoiceSystem (zero paid assets, zero DLLs).
    /// Coordinates LocalMicCapture, SettingsData bindings, live Mic Test loopback, PTT input (default 'T',
    /// never conflicting with 'V'), local AcousticBus fallback, Quartermaster loud-voice event,
    /// IVoiceRingBuffer forwarding (future RadioImpostor hook), and detonation hard mute.
    /// </summary>
    public sealed class FishNetProximityVoiceSystem : MonoBehaviour, IVoiceSystem
    {
        private static FishNetProximityVoiceSystem _instance;
        private static NetworkVoiceBridge _localBridge;
        private static IVoiceRingBuffer _boundRingBuffer;
        private static bool _globalHardMuted;
        private static bool _isLocalPlayerDead;

        private LocalMicCapture _mic;
        private RemoteVoicePlayer _loopbackPlayer;
        private bool _loopbackEnabled;
        private bool _detonationMuted;
        private float _localAcousticTimer;
        private float _quartermasterYellCooldown;
        private float _lastKnownRms;
        private bool _wasTransmitting;
        private readonly float[] _loopbackDecodePcm = new float[VoiceConstants.FrameSamples];

        // Hot-cached settings
        private string _voiceDevice = string.Empty;
        private KlaxonVoiceMode _voiceMode = KlaxonVoiceMode.OpenMic;
        private string _pttKeyName = VoiceConstants.DefaultPttKey;
        private float _inputGain = VoiceConstants.DefaultInputGain;
        private float _noiseGate = VoiceConstants.DefaultNoiseGate;

        public static FishNetProximityVoiceSystem Instance
        {
            get
            {
                if (_instance == null) EnsureInitialized();
                return _instance;
            }
        }

        public static bool GlobalHardMuted => _globalHardMuted;
        public static bool IsLocalPlayerDead
        {
            get => _isLocalPlayerDead;
            set => _isLocalPlayerDead = value;
        }

        public static float LocalCurrentRms => _instance != null && _instance._mic != null ? _instance._mic.CurrentRms : 0f;
        public static float LocalSmoothedRms => _instance != null && _instance._mic != null ? _instance._mic.SmoothedRms : 0f;
        public static bool IsLocalTransmitting => _instance != null && _instance._mic != null && _instance._mic.IsTransmitting && !_globalHardMuted;
        public static bool HasLocalMicrophone => _instance != null && _instance._mic != null && _instance._mic.HasMicrophone;
        public static string ActiveMicDeviceName => _instance != null && _instance._mic != null ? _instance._mic.ActiveDeviceName : string.Empty;
        public static bool IsLocalGateOpen => _instance != null && _instance._mic != null && _instance._mic.IsGateOpen;

        /// <summary>Fired whenever a local player speaks loudly enough to poke QuartermasterNPC (worldPos, smoothedRms).</summary>
        public static event Action<Vector3, float> OnLoudVoiceNearWorldPos;

        public bool IsActive => _mic != null && _mic.IsCapturing;
        public bool IsMuted => _detonationMuted || _globalHardMuted;
        public bool IsLoopbackEnabled => _loopbackEnabled;
        public LocalMicCapture MicCapture => _mic;

        public static void RegisterLocalBridge(NetworkVoiceBridge bridge) => _localBridge = bridge;

        public static void UnregisterLocalBridge(NetworkVoiceBridge bridge)
        {
            if (_localBridge == bridge) _localBridge = null;
        }

        public static void ForwardToRingBuffer(ulong speakerId, float[] pcm16k, int sampleCount)
        {
            if (_boundRingBuffer == null || pcm16k == null || sampleCount <= 0) return;
            _boundRingBuffer.PushPcm(speakerId, new ReadOnlySpan<float>(pcm16k, 0, sampleCount), VoiceConstants.SampleRate);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void EnsureInitialized()
        {
            if (_instance != null) return;
            GameObject go = new GameObject("[Klaxon_ProximityVoice]");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            _instance = go.AddComponent<FishNetProximityVoiceSystem>();
            _instance.InitInternal();
        }

        private void InitInternal()
        {
            _mic = new LocalMicCapture();
            SettingsManager.OnSettingsApplied -= HandleSettingsApplied;
            SettingsManager.OnSettingsApplied += HandleSettingsApplied;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;

            ApplySettings(SettingsManager.Instance.Current, restartMicIfChanged: true);
        }

        private void OnDestroy()
        {
            SettingsManager.OnSettingsApplied -= HandleSettingsApplied;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            _mic?.Dispose();
            _mic = null;
            if (_instance == this) _instance = null;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _isLocalPlayerDead = false;
            _detonationMuted = false;
            _globalHardMuted = false;
            _localAcousticTimer = 0f;
            if (_mic != null && !_mic.IsCapturing)
            {
                _mic.StartCapture(_voiceDevice);
            }
        }

        private void HandleSettingsApplied(SettingsData data)
        {
            ApplySettings(data, restartMicIfChanged: true);
        }

        public void ApplySettings(SettingsData data, bool restartMicIfChanged)
        {
            if (data == null) return;
            string nextDevice = data.voiceInputDevice ?? string.Empty;
            bool deviceChanged = !string.Equals(_voiceDevice, nextDevice, StringComparison.Ordinal);

            _voiceDevice = nextDevice;
            _voiceMode = data.voiceMode;
            _pttKeyName = string.IsNullOrEmpty(data.voicePttKey) ? VoiceConstants.DefaultPttKey : data.voicePttKey;
            _inputGain = Mathf.Clamp(data.micInputGain, VoiceConstants.MinInputGain, VoiceConstants.MaxInputGain);
            _noiseGate = Mathf.Clamp(data.voiceNoiseGate, VoiceConstants.MinNoiseGate, VoiceConstants.MaxNoiseGate);

            if (restartMicIfChanged && _mic != null && (deviceChanged || !_mic.IsCapturing))
            {
                _mic.StartCapture(_voiceDevice);
            }
        }

        public static void StopLoopbackIfActive()
        {
            if (_instance != null && _instance._loopbackEnabled)
            {
                _instance.SetLoopbackEnabled(false);
            }
        }

        public void SetLoopbackEnabled(bool enabled)
        {
            _loopbackEnabled = enabled;
            if (enabled)
            {
                EnsureLoopbackPlayer();
                if (_mic != null && !_mic.IsCapturing)
                {
                    _mic.StartCapture(_voiceDevice);
                }

                if (_loopbackPlayer != null) _loopbackPlayer.SetMuted(false);
            }
            else if (_loopbackPlayer != null)
            {
                _loopbackPlayer.SetMuted(true);
            }
        }

        private void EnsureLoopbackPlayer()
        {
            if (_loopbackPlayer != null) return;
            GameObject go = new GameObject("LocalMicLoopback");
            go.transform.SetParent(transform, false);
            _loopbackPlayer = go.AddComponent<RemoteVoicePlayer>();
            _loopbackPlayer.Initialize(isSpatial3D: false);
            _loopbackPlayer.SetVolumeMultiplier(0.95f);
        }

        private void Update()
        {
            if (_mic == null) return;
            if (_quartermasterYellCooldown > 0f) _quartermasterYellCooldown -= Time.unscaledDeltaTime;

            bool requirePtt = _voiceMode == KlaxonVoiceMode.PushToTalk;
            bool pttHeld = !requirePtt || IsPttPressed(_pttKeyName);

            _mic.PollFrames(
                Time.unscaledDeltaTime,
                _inputGain,
                _noiseGate,
                requirePtt,
                pttHeld,
                _detonationMuted || _globalHardMuted,
                loopbackBypassMute: _loopbackEnabled,
                onFrameReady: HandleMicFrameReady);

            if (_wasTransmitting && !_mic.IsTransmitting)
            {
                _localBridge?.NotifyLocalSilenceOnServer();
            }

            _wasTransmitting = _mic.IsTransmitting;
            _lastKnownRms = _mic.SmoothedRms;
        }

        private void HandleMicFrameReady(float[] pcm16k, int sampleCount, byte[] encoded, int encodedBytes, float rms, float peak)
        {
            // Local Settings [TEST MIC] loopback runs through the REAL IMA ADPCM codec so users hear exact quality!
            if (_loopbackEnabled && _loopbackPlayer != null)
            {
                int dec = ImaAdpcmCodec.DecodeFrame(new ArraySegment<byte>(encoded, 0, encodedBytes), _loopbackDecodePcm);
                if (dec > 0) _loopbackPlayer.PushDecodedFrame(_loopbackDecodePcm, dec, rms);
            }

            if (_detonationMuted || _globalHardMuted) return;

            ForwardToRingBuffer(0UL, pcm16k, sampleCount);

            // Transmit over FishNet when spawned
            bool sentOverNet = false;
            if (_localBridge != null && _localBridge.IsSpawned && _localBridge.IsClientInitialized)
            {
                _localBridge.SendLocalEncodedFrame(encoded, encodedBytes, rms);
                sentOverNet = true;
            }

            // World-space speaker position (Camera.main or local bridge)
            Camera cam = Camera.main;
            Vector3 worldPos = _localBridge != null
                ? _localBridge.transform.position
                : (cam != null ? cam.transform.position : Vector3.zero);

            float smoothed = _mic.SmoothedRms;

            // Offline / non-networked solo host fallback -> direct AcousticBus injection (rate-limited 0.45s!)
            if (!sentOverNet && !_isLocalPlayerDead)
            {
                _localAcousticTimer -= VoiceConstants.FrameDurationSec;
                if (_localAcousticTimer <= 0f && smoothed >= VoiceConstants.WhisperMinRms)
                {
                    VoiceConstants.MapVoiceRmsToAcoustic(smoothed, out float radiusM, out int prio);
                    if (radiusM > 0f)
                    {
                        _localAcousticTimer = VoiceConstants.AcousticEmitIntervalSec;
                        AcousticBus.Emit(AcousticEventId.ACT_PLAYER_VOICE, worldPos, radiusM, prio, 0UL);
                    }
                }
            }

            // Quartermaster yell reaction (QuartermasterNPC checks <=4.5m distance & owns 8s cooldown!)
            if (smoothed >= VoiceConstants.QuartermasterYellRms && _quartermasterYellCooldown <= 0f)
            {
                _quartermasterYellCooldown = 0.40f;
                OnLoudVoiceNearWorldPos?.Invoke(worldPos, smoothed);
            }
        }

        public static bool IsPttPressed(string keyName)
        {
            if (string.IsNullOrEmpty(keyName)) keyName = VoiceConstants.DefaultPttKey;
            string k = keyName.Trim().ToLowerInvariant();

            Mouse m = Mouse.current;
            if (m != null)
            {
                if (k == "mouse4" || k == "xbutton1" || k == "backbutton") return m.backButton.isPressed;
                if (k == "mouse5" || k == "xbutton2" || k == "forwardbutton") return m.forwardButton.isPressed;
                if (k == "mouse3" || k == "middlebutton") return m.middleButton.isPressed;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null) return false;

            if (k == "leftalt" || k == "alt") return kb.leftAltKey.isPressed;
            if (k == "leftctrl" || k == "ctrl") return kb.leftCtrlKey.isPressed;
            if (k == "capslock") return kb.capsLockKey.isPressed;

            if (Enum.TryParse(k, ignoreCase: true, out Key parsed) && parsed != Key.None)
            {
                var ctrl = kb[parsed];
                return ctrl != null && ctrl.isPressed;
            }

            return kb.tKey.isPressed;
        }

        public static string FormatPttDisplay(string keyName)
        {
            if (string.IsNullOrEmpty(keyName)) return "T";
            string k = keyName.Trim().ToLowerInvariant();
            if (k == "mouse4" || k == "xbutton1" || k == "backbutton") return "MOUSE 4";
            if (k == "mouse5" || k == "xbutton2" || k == "forwardbutton") return "MOUSE 5";
            if (k == "mouse3" || k == "middlebutton") return "MOUSE 3";
            return keyName.ToUpperInvariant();
        }

        // ====== IVoiceSystem Implementation ======

        public void SetProximityOcclusion(ulong targetPlayerId, int occludedWallCount)
        {
            NetworkVoiceBridge b = FindBridge(targetPlayerId);
            if (b != null && b.Occlusion != null)
            {
                b.Occlusion.SetManualOccludedWalls(occludedWallCount);
            }
        }

        public void SetRadioFilter(ulong targetPlayerId, bool muffled)
        {
            NetworkVoiceBridge b = FindBridge(targetPlayerId);
            if (b != null && b.Occlusion != null)
            {
                b.Occlusion.SetExternalCutoffCap(muffled ? 1850f : VoiceConstants.OpenCutoffHz);
            }
        }

        public void SetAirlockOutsideCutoff(ulong targetPlayerId, bool cutoffWithStatic)
        {
            NetworkVoiceBridge b = FindBridge(targetPlayerId);
            if (b != null && b.Occlusion != null)
            {
                b.Occlusion.SetExternalCutoffCap(cutoffWithStatic ? 620f : VoiceConstants.OpenCutoffHz);
            }
        }

        public void SetDetonationMute(bool muted)
        {
            _detonationMuted = muted;
            _globalHardMuted = muted;
            RefreshAllBridgeMuteStates();
        }

        public void CutAllVoice()
        {
            _globalHardMuted = true;
            RefreshAllBridgeMuteStates();
        }

        public void RestoreVoice()
        {
            _detonationMuted = false;
            _globalHardMuted = false;
            RefreshAllBridgeMuteStates();
        }

        public void BindRingBuffer(IVoiceRingBuffer buffer)
        {
            _boundRingBuffer = buffer;
        }

        private static void RefreshAllBridgeMuteStates()
        {
            for (int i = 0; i < NetworkPlayer.ActivePlayers.Count; i++)
            {
                NetworkPlayer np = NetworkPlayer.ActivePlayers[i];
                if (np != null && np.TryGetComponent(out NetworkVoiceBridge bridge))
                {
                    bridge.ApplyLocalMuteState();
                }
            }
        }

        private static NetworkVoiceBridge FindBridge(ulong targetPlayerId)
        {
            for (int i = 0; i < NetworkPlayer.ActivePlayers.Count; i++)
            {
                NetworkPlayer np = NetworkPlayer.ActivePlayers[i];
                if (np != null && (ulong)np.OwnerId == targetPlayerId && np.TryGetComponent(out NetworkVoiceBridge bridge))
                {
                    return bridge;
                }
            }

            return null;
        }
    }
}
