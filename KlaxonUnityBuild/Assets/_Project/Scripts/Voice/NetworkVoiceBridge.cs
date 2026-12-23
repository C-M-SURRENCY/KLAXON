using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using Klaxon.Acoustics;
using Klaxon.Networking;
using UnityEngine;

namespace Klaxon.Voice
{
    /// <summary>
    /// FishNet NetworkBehaviour attached to NetworkPlayer alongside RemoteVoicePlayer on child VoiceEmitter.
    /// Owns unreliable 324-byte IMA ADPCM frame relay, anti-flood rate cap (35 pkt/s),
    /// server-side Alive/Dead &amp; 36m spatial filtering, client-side mute list filtering,
    /// wrap-safe sequence tracking, speaking RMS SyncVar, and rate-limited AcousticBus voice detection!
    /// </summary>
    [RequireComponent(typeof(NetworkPlayer))]
    public sealed class NetworkVoiceBridge : NetworkBehaviour
    {
        public static readonly HashSet<int> MutedClientIds = new HashSet<int>();
        public static readonly HashSet<ulong> MutedSteamIds = new HashSet<ulong>();

        public static bool IsClientMuted(int clientId) => MutedClientIds.Contains(clientId);

        public static void SetClientMuted(int clientId, bool muted)
        {
            if (muted) MutedClientIds.Add(clientId);
            else MutedClientIds.Remove(clientId);

            // Immediately silence & flush matching active remote voice emitter
            for (int i = 0; i < NetworkPlayer.ActivePlayers.Count; i++)
            {
                NetworkPlayer np = NetworkPlayer.ActivePlayers[i];
                if (np != null && np.OwnerId == clientId && np.TryGetComponent(out NetworkVoiceBridge bridge))
                {
                    bridge.ApplyLocalMuteState();
                }
            }
        }

        public static void ToggleClientMuted(int clientId) => SetClientMuted(clientId, !IsClientMuted(clientId));

        [SerializeField] private RemoteVoicePlayer remoteVoicePlayer;
        [SerializeField] private VoiceOcclusionFilter occlusionFilter;

        // Throttled speaking intensity SyncVar (0..255 -> 0..1 RMS) for LEDs, head talk bob & Pause UI pips
        public readonly SyncVar<byte> SyncVoiceRmsQuantized = new SyncVar<byte>(0);

        private NetworkPlayer _netPlayer;
        private Klaxon.Data.CharacterAppearanceApplier _appearanceApplier;
        private ushort _txSequence;
        private ushort _lastRxSequence;
        private bool _hasRxSequence;

        // Server anti-flood & AcousticBus rate limiting
        private float _serverRateWindowStart;
        private int _serverPacketsInWindow;
        private float _serverSmoothedRms;
        private float _serverNextAcousticTime;
        private float _serverRmsSyncTimer;
        private byte _serverLastRmsByte;

        // Client speaking display smoothing
        private float _clientSmoothedRms;
        private float _clientLastPacketTime = -10f;

        // Pre-allocated decode buffer (zero GC per frame!)
        private readonly float[] _decodePcm = new float[VoiceConstants.FrameSamples];
        private readonly byte[] _relayScratch = new byte[VoiceConstants.EncodedFrameBytes];

        public RemoteVoicePlayer VoicePlayer => remoteVoicePlayer;
        public VoiceOcclusionFilter Occlusion => occlusionFilter;
        public float SmoothedRms => IsOwner ? FishNetProximityVoiceSystem.LocalSmoothedRms : _clientSmoothedRms;
        public bool IsSpeaking => IsOwner
            ? FishNetProximityVoiceSystem.IsLocalTransmitting
            : (Time.unscaledTime - _clientLastPacketTime < 0.22f && !IsLocallyMuted);
        public bool IsLocallyMuted => _netPlayer != null && MutedClientIds.Contains(_netPlayer.OwnerId);

        private void Awake()
        {
            _netPlayer = GetComponent<NetworkPlayer>();
            _appearanceApplier = GetComponentInChildren<Klaxon.Data.CharacterAppearanceApplier>(true);
            EnsureVoiceEmitterRefs();
            SyncVoiceRmsQuantized.OnChange += HandleRmsSyncChanged;
        }

        private void HandleRmsSyncChanged(byte prev, byte next, bool asServer)
        {
            if (!asServer && !IsOwner && next == 0 && Time.unscaledTime - _clientLastPacketTime > 0.25f)
            {
                _clientSmoothedRms = 0f;
            }
        }

        private void EnsureVoiceEmitterRefs()
        {
            if (remoteVoicePlayer == null)
            {
                remoteVoicePlayer = GetComponentInChildren<RemoteVoicePlayer>(true);
            }

            if (remoteVoicePlayer == null)
            {
                Transform emitter = transform.Find("VoiceEmitter");
                if (emitter == null)
                {
                    GameObject go = new GameObject("VoiceEmitter");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(0f, VoiceConstants.EmitterHeightOffsetM, 0f);
                    emitter = go.transform;
                }

                remoteVoicePlayer = emitter.GetComponent<RemoteVoicePlayer>() ?? emitter.gameObject.AddComponent<RemoteVoicePlayer>();
            }

            if (occlusionFilter == null && remoteVoicePlayer != null)
            {
                occlusionFilter = remoteVoicePlayer.GetComponent<VoiceOcclusionFilter>()
                                  ?? remoteVoicePlayer.gameObject.AddComponent<VoiceOcclusionFilter>();
                occlusionFilter.SetVoicePlayer(remoteVoicePlayer);
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            EnsureVoiceEmitterRefs();

            if (IsOwner)
            {
                // Disable 3D remote emitter on our own NetworkPlayer (local playback handled only via Settings loopback)
                if (remoteVoicePlayer != null)
                {
                    remoteVoicePlayer.SetMuted(true);
                    remoteVoicePlayer.enabled = false;
                    if (remoteVoicePlayer.Source != null) remoteVoicePlayer.Source.enabled = false;
                }

                if (occlusionFilter != null) occlusionFilter.enabled = false;
                FishNetProximityVoiceSystem.RegisterLocalBridge(this);
            }
            else
            {
                if (remoteVoicePlayer != null)
                {
                    remoteVoicePlayer.enabled = true;
                    remoteVoicePlayer.Initialize(isSpatial3D: true);
                    ApplyLocalMuteState();
                }

                if (occlusionFilter != null) occlusionFilter.enabled = true;
            }
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (IsOwner)
            {
                FishNetProximityVoiceSystem.UnregisterLocalBridge(this);
            }

            if (remoteVoicePlayer != null)
            {
                remoteVoicePlayer.ClearBuffer();
            }
        }

        private void Update()
        {
            if (IsServerInitialized && _serverLastRmsByte > 0 && Time.unscaledTime - _serverRateWindowStart > 0.35f && _serverPacketsInWindow == 0)
            {
                _serverSmoothedRms = Mathf.Lerp(_serverSmoothedRms, 0f, Time.unscaledDeltaTime * 8f);
                if (_serverSmoothedRms < 0.01f)
                {
                    _serverSmoothedRms = 0f;
                    _serverLastRmsByte = 0;
                    SyncVoiceRmsQuantized.Value = 0;
                }
            }

            if (!IsOwner)
            {
                if (Time.unscaledTime - _clientLastPacketTime > 0.22f)
                {
                    _clientSmoothedRms = Mathf.Lerp(_clientSmoothedRms, SyncVoiceRmsQuantized.Value / 255f, Time.unscaledDeltaTime * 10f);
                }

                if (_netPlayer != null && remoteVoicePlayer != null && remoteVoicePlayer.enabled)
                {
                    // Ghost chat: dead speakers stay crisp & non-spatial to dead listeners!
                    bool localDead = FishNetProximityVoiceSystem.IsLocalPlayerDead;
                    bool speakerDead = _netPlayer.SyncIsDead.Value;
                    bool ghostChannel = localDead && speakerDead;
                    remoteVoicePlayer.SetSpatialMode(!ghostChannel);
                    if (occlusionFilter != null) occlusionFilter.enabled = !ghostChannel;
                }

                if (_appearanceApplier != null)
                {
                    _appearanceApplier.SetRadioSpeaking(IsLocallyMuted ? 0f : _clientSmoothedRms);
                }
            }
        }

        public void ApplyLocalMuteState()
        {
            if (remoteVoicePlayer == null) return;
            bool muted = IsOwner || IsLocallyMuted || FishNetProximityVoiceSystem.GlobalHardMuted;
            remoteVoicePlayer.SetMuted(muted);
            if (muted) _clientSmoothedRms = 0f;
        }

        public void SendLocalEncodedFrame(byte[] encoded, int encodedLen, float rms)
        {
            if (!IsOwner || !IsClientInitialized || IsDeinitializing || !IsSpawned) return;
            if (encoded == null || encodedLen <= VoiceConstants.HeaderBytes || encodedLen > VoiceConstants.EncodedFrameBytes) return;

            byte rmsByte = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(rms) * 255f), 0, 255);
            ushort seq = ++_txSequence;
            ServerRelayVoiceFrameRpc(seq, rmsByte, new ArraySegment<byte>(encoded, 0, encodedLen), Channel.Unreliable);
        }

        public void NotifyLocalSilenceOnServer()
        {
            if (!IsOwner || !IsClientInitialized || IsDeinitializing || !IsSpawned) return;
            if (SyncVoiceRmsQuantized.Value != 0)
            {
                ServerClearSpeakingRpc(Channel.Unreliable);
            }
        }

        [ServerRpc(RequireOwnership = true)]
        private void ServerClearSpeakingRpc(Channel channel = Channel.Unreliable)
        {
            _serverSmoothedRms = 0f;
            _serverLastRmsByte = 0;
            SyncVoiceRmsQuantized.Value = 0;
        }

        [ServerRpc(RequireOwnership = true)]
        private void ServerRelayVoiceFrameRpc(
            ushort sequence,
            byte rmsQuantized,
            ArraySegment<byte> encodedFrame,
            Channel channel = Channel.Unreliable)
        {
            if (ServerManager == null || IsDeinitializing || !IsSpawned || _netPlayer == null) return;
            if (encodedFrame.Array == null || encodedFrame.Count <= VoiceConstants.HeaderBytes || encodedFrame.Count > VoiceConstants.EncodedFrameBytes)
            {
                return;
            }

            // Anti-flood rate guard (max 35 packets/sec per speaker)
            float now = Time.unscaledTime;
            if (now - _serverRateWindowStart >= 1.0f)
            {
                _serverRateWindowStart = now;
                _serverPacketsInWindow = 0;
            }

            _serverPacketsInWindow++;
            if (_serverPacketsInWindow > VoiceConstants.MaxServerPacketsPerSec)
            {
                return;
            }

            // Copy into reusable buffer so FishNet can safely send to multiple TargetRpcs
            Buffer.BlockCopy(encodedFrame.Array, encodedFrame.Offset, _relayScratch, 0, encodedFrame.Count);
            ArraySegment<byte> payload = new ArraySegment<byte>(_relayScratch, 0, encodedFrame.Count);

            float rms = rmsQuantized / 255f;
            _serverSmoothedRms = Mathf.Lerp(_serverSmoothedRms, rms, VoiceConstants.AcousticRmsSmoothAlpha);

            // Throttled speaking SyncVar (~10 Hz)
            if (now - _serverRmsSyncTimer >= 0.10f || Mathf.Abs(rmsQuantized - _serverLastRmsByte) >= 24)
            {
                _serverRmsSyncTimer = now;
                _serverLastRmsByte = rmsQuantized;
                SyncVoiceRmsQuantized.Value = rmsQuantized;
            }

            // Alive / Dead channel & 36m spatial distance relay filtering
            bool speakerDead = _netPlayer.SyncIsDead.Value;
            Vector3 speakerPos = transform.position;

            // Server-authoritative AcousticBus voice injection (only when ALIVE & rate-limited!)
            if (!speakerDead && now >= _serverNextAcousticTime && _serverSmoothedRms >= VoiceConstants.WhisperMinRms)
            {
                VoiceConstants.MapVoiceRmsToAcoustic(_serverSmoothedRms, out float radiusM, out int prio);
                if (radiusM > 0f)
                {
                    _serverNextAcousticTime = now + VoiceConstants.AcousticEmitIntervalSec;
                    AcousticBus.Emit(AcousticEventId.ACT_PLAYER_VOICE, speakerPos, radiusM, prio, (ulong)_netPlayer.OwnerId);
                }
            }

            for (int i = 0; i < NetworkPlayer.ActivePlayers.Count; i++)
            {
                NetworkPlayer listener = NetworkPlayer.ActivePlayers[i];
                if (listener == null || listener == _netPlayer || listener.Owner == null || !listener.Owner.IsActive)
                {
                    continue;
                }

                bool listenerDead = listener.SyncIsDead.Value;
                if (speakerDead)
                {
                    // Dead speakers ONLY talk to other dead/spectating players (unlimited distance ghost chat!)
                    if (!listenerDead) continue;
                }
                else
                {
                    // Living speakers relay to alive & dead listeners within 36.0m (saves bandwidth!)
                    if ((listener.transform.position - speakerPos).sqrMagnitude > VoiceConstants.ServerRelayMaxDistSqr)
                    {
                        continue;
                    }
                }

                TargetReceiveVoiceFrameRpc(listener.Owner, sequence, rmsQuantized, payload, Channel.Unreliable);
            }
        }

        [TargetRpc]
        private void TargetReceiveVoiceFrameRpc(
            NetworkConnection target,
            ushort sequence,
            byte rmsQuantized,
            ArraySegment<byte> encodedFrame,
            Channel channel = Channel.Unreliable)
        {
            if (IsOwner || IsLocallyMuted || FishNetProximityVoiceSystem.GlobalHardMuted) return;
            if (remoteVoicePlayer == null || !remoteVoicePlayer.enabled) return;

            // Wrap-safe duplicate/stale sequence drop (allows clean reset if gap > 20 packets)
            if (_hasRxSequence)
            {
                short diff = (short)(sequence - _lastRxSequence);
                if (diff <= 0 && diff > -VoiceConstants.StaleSequenceWindow)
                {
                    return;
                }
            }

            _lastRxSequence = sequence;
            _hasRxSequence = true;

            float rms = rmsQuantized / 255f;
            _clientSmoothedRms = Mathf.Lerp(_clientSmoothedRms, rms, VoiceConstants.AcousticRmsSmoothAlpha);
            _clientLastPacketTime = Time.unscaledTime;

            int samples = ImaAdpcmCodec.DecodeFrame(encodedFrame, _decodePcm);
            if (samples > 0)
            {
                remoteVoicePlayer.PushDecodedFrame(_decodePcm, samples, rms);
                FishNetProximityVoiceSystem.ForwardToRingBuffer((ulong)(_netPlayer != null ? _netPlayer.OwnerId : 0), _decodePcm, samples);
            }
        }
    }
}
