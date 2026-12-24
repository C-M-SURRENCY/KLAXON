using System;
using Klaxon.Acoustics;
using Klaxon.Core;
using Klaxon.Voice;
using UnityEngine;

namespace Klaxon.Containment
{
    public enum BlastDoorState
    {
        Closed,
        Opening,
        Open,
        AmberWarning,
        Closing,
        Sealed
    }

    /// <summary>
    /// Reusable heavy industrial hydraulic blast door &amp; Act 3 sequential bulkhead.
    /// Root-cause fix: distinguishes re-openable Entry Blast Doors (allowReopen = true)
    /// from Act 3 permanently locking evacuation seals (locksPermanentlyWhenSealed = true),
    /// supports both exterior &amp; interior Hold-E control wheels, smooth continuous hold decay,
    /// crisp hydraulic slide + pneumatic hiss, and optional FishNet BlastDoorNetSync routing.
    /// </summary>
    public sealed class BlastDoorBulkhead : MonoBehaviour, IProgressInteractable, IVoiceOccluder
    {
        [Header("Door Geometry & Clearance")]
        [SerializeField] private Transform doorLeafLeft;
        [SerializeField] private Transform doorLeafRight;
        [SerializeField] private Collider[] leafColliders;
        [SerializeField] private float slideDistanceM = 2.2f; // >= 4.4m clear opening for bomb dolly + turn clearance
        [SerializeField] private float openCloseDurationSec = 1.65f;
        [SerializeField] private float holdDurationSec = 0.85f;
        [SerializeField] private string doorLabel = "ENTRY BLAST DOOR";
        [SerializeField] private bool startsOpen;
        [SerializeField] private bool allowReopen = true;
        [SerializeField] private bool isAirlockSeal;
        [SerializeField] private bool locksPermanentlyWhenSealed;

        [Header("Amber Beacon & Audio Hook")]
        [SerializeField] private Light warningBeaconLight;
        [SerializeField] private Renderer warningBeaconRenderer;
        [SerializeField] private AudioSource hydraulicAudioSource;
        [SerializeField] private AudioClip customHydraulicClip;

        private BlastDoorState _state;
        private float _openAmount01; // 0 = closed, 1 = open
        private float _holdProgressSec;
        private bool _isBeingHeld;
        private float _warningTimerSec;
        private Vector3 _leftClosedLocal;
        private Vector3 _rightClosedLocal;
        private AudioClip _proceduralHissClip;
        private IVoiceSystem _voiceSystem;
        private BlastDoorNetSync _netSync;
        private MaterialPropertyBlock _beaconMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public event Action<BlastDoorState> OnDoorStateChanged;
        public event Action<float> OnHoldProgressChanged;
        public event Action OnDoorSealed;

        public BlastDoorState State => _state;
        public bool IsOpen => _state == BlastDoorState.Open;
        public bool IsClosed => _state == BlastDoorState.Closed;
        public bool IsSealed => _state == BlastDoorState.Sealed;
        public bool IsOccluding => _openAmount01 < 0.72f;
        public float OcclusionCutoffHz => 850f;
        public float OcclusionVolumeMult => 0.56f;
        public bool AllowReopen => allowReopen;
        public float OpenAmount01 => _openAmount01;
        public float HoldDurationSec => holdDurationSec;
        public float HoldProgressNormalized => holdDurationSec > 0.01f ? Mathf.Clamp01(_holdProgressSec / holdDurationSec) : 0f;
        public float WarningRemainingSec => _warningTimerSec;

        public string PromptKey
        {
            get
            {
                if (_state == BlastDoorState.Sealed) return $"{doorLabel} — SEALED";
                if (_state == BlastDoorState.Opening) return $"{doorLabel} — OPENING...";
                if (_state == BlastDoorState.Closing) return $"{doorLabel} — CLOSING...";
                string verb = _openAmount01 > 0.5f ? (allowReopen ? "Close" : "Seal") : "Open";
                string prettyLabel = string.Equals(doorLabel, "ENTRY BLAST DOOR", StringComparison.OrdinalIgnoreCase)
                    ? "Blast Door"
                    : doorLabel;
                if (holdDurationSec <= 0.05f)
                {
                    return $"[E] {verb} {prettyLabel}";
                }

                return _holdProgressSec > 0.02f
                    ? $"[Hold E] {verb} {prettyLabel} ({Mathf.Clamp01(_holdProgressSec / holdDurationSec) * 100f:0}%)"
                    : $"[Hold E] {verb} {prettyLabel}";
            }
        }

        private void Awake()
        {
            CacheClosedPositions();
            _netSync = GetComponent<BlastDoorNetSync>();
            _beaconMpb = new MaterialPropertyBlock();
            _openAmount01 = startsOpen ? 1f : 0f;
            _state = startsOpen ? BlastDoorState.Open : BlastDoorState.Closed;
            EnsureHydraulicAudio();
            ApplyLeafPositions();
            UpdateLeafColliders();
        }

        private void OnDestroy()
        {
            if (_proceduralHissClip != null)
            {
                Destroy(_proceduralHissClip);
            }
        }

        public void Configure(
            Transform leftLeaf,
            Transform rightLeaf,
            string label,
            float slideDistM,
            float interactHoldSec,
            bool startOpen,
            bool airlockSeal,
            Light beaconLight = null,
            Renderer beaconRend = null,
            bool canReopen = true,
            bool permanentSeal = false)
        {
            doorLeafLeft = leftLeaf;
            doorLeafRight = rightLeaf;
            doorLabel = label;
            slideDistanceM = slideDistM;
            holdDurationSec = interactHoldSec;
            startsOpen = startOpen;
            isAirlockSeal = airlockSeal;
            allowReopen = canReopen;
            locksPermanentlyWhenSealed = permanentSeal;
            warningBeaconLight = beaconLight;
            warningBeaconRenderer = beaconRend;
            CacheClosedPositions();
            _openAmount01 = startOpen ? 1f : 0f;
            _state = startOpen ? BlastDoorState.Open : BlastDoorState.Closed;
            ApplyLeafPositions();
            UpdateLeafColliders();
        }

        private void CacheClosedPositions()
        {
            if (doorLeafLeft != null) _leftClosedLocal = doorLeafLeft.localPosition;
            if (doorLeafRight != null) _rightClosedLocal = doorLeafRight.localPosition;

            if (leafColliders == null || leafColliders.Length == 0)
            {
                var list = new System.Collections.Generic.List<Collider>();
                if (doorLeafLeft != null)
                {
                    list.AddRange(doorLeafLeft.GetComponentsInChildren<Collider>(true));
                }

                if (doorLeafRight != null)
                {
                    list.AddRange(doorLeafRight.GetComponentsInChildren<Collider>(true));
                }

                leafColliders = list.ToArray();
            }
        }

        public void BindVoiceSystem(IVoiceSystem voiceSystem)
        {
            _voiceSystem = voiceSystem;
        }

        public void StartAmberWarningThenClose(float warningSec = GameConstants.AMBER_WARNING_SEC)
        {
            if (_state == BlastDoorState.Sealed || _state == BlastDoorState.Closing)
            {
                return;
            }

            _warningTimerSec = Mathf.Max(0.1f, warningSec);
            SetState(BlastDoorState.AmberWarning);
            AcousticBus.Emit(AcousticEventId.ACT_BLAST_DOOR_WHEEL, transform.position, 18f, 0, 0);
        }

        public void RequestToggle()
        {
            if (_state == BlastDoorState.Sealed || _state == BlastDoorState.Opening || _state == BlastDoorState.Closing)
            {
                return;
            }

            if (_netSync != null && _netSync.IsSpawned && !_netSync.IsServerInitialized)
            {
                _netSync.ServerRequestToggleDoor();
                return;
            }

            ExecuteLocalToggle();
        }

        public void ExecuteLocalToggle()
        {
            if (_state == BlastDoorState.Sealed || _state == BlastDoorState.Opening || _state == BlastDoorState.Closing)
            {
                return;
            }

            if (_openAmount01 > 0.5f)
            {
                PlayHydraulicSound(0.72f);
                SetState(BlastDoorState.Closing);
            }
            else
            {
                PlayHydraulicSound(1.0f);
                SetState(BlastDoorState.Opening);
            }
        }

        public void ForceOpen()
        {
            if (_state == BlastDoorState.Open || _state == BlastDoorState.Opening)
            {
                return;
            }

            PlayHydraulicSound(0.96f);
            SetState(BlastDoorState.Opening);
        }

        public void ForceClose()
        {
            if (_state == BlastDoorState.Closed || _state == BlastDoorState.Closing || _state == BlastDoorState.Sealed)
            {
                return;
            }

            PlayHydraulicSound(0.74f);
            SetState(BlastDoorState.Closing);
        }

        public void ForceCloseAndSeal()
        {
            if (_state == BlastDoorState.Sealed)
            {
                return;
            }

            allowReopen = false;
            locksPermanentlyWhenSealed = true;
            PlayHydraulicSound(0.70f);
            SetState(BlastDoorState.Closing);
        }

        public void ResetDoor()
        {
            _holdProgressSec = 0f;
            _isBeingHeld = false;
            _warningTimerSec = 0f;
            _openAmount01 = startsOpen ? 1f : 0f;
            SetState(startsOpen ? BlastDoorState.Open : BlastDoorState.Closed);
            ApplyLeafPositions();
            UpdateLeafColliders();
            OnHoldProgressChanged?.Invoke(0f);
        }

        public bool CanInteract(PlayerContext ctx)
        {
            if (_state == BlastDoorState.Sealed || _state == BlastDoorState.Opening || _state == BlastDoorState.Closing)
            {
                return false;
            }

            if (_state == BlastDoorState.AmberWarning && !allowReopen)
            {
                return false;
            }

            return true;
        }

        public void OnInteractStart(PlayerContext ctx)
        {
            if (!CanInteract(ctx))
            {
                return;
            }

            _isBeingHeld = true;
            AcousticBus.Emit(AcousticEventId.ACT_BLAST_DOOR_WHEEL, transform.position, 14f, 0, ctx?.PlayerId ?? 0);
            if (holdDurationSec <= 0.05f)
            {
                OnInteractComplete(ctx);
            }
        }

        public void OnInteractTick(PlayerContext ctx, float dt)
        {
            if (!CanInteract(ctx))
            {
                _isBeingHeld = false;
                return;
            }

            _isBeingHeld = true;
            _holdProgressSec = Mathf.Min(holdDurationSec, _holdProgressSec + dt);
            OnHoldProgressChanged?.Invoke(HoldProgressNormalized);
            if (_holdProgressSec >= holdDurationSec)
            {
                OnInteractComplete(ctx);
            }
        }

        public void OnInteractComplete(PlayerContext ctx)
        {
            _isBeingHeld = false;
            _holdProgressSec = 0f;
            OnHoldProgressChanged?.Invoke(0f);
            RequestToggle();
        }

        public void OnInteractCancel(PlayerContext ctx)
        {
            _isBeingHeld = false;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            // Continuous smooth decay when player stops turning the wheel mid-hold.
            if (!_isBeingHeld && _holdProgressSec > 0f)
            {
                _holdProgressSec = Mathf.Max(0f, _holdProgressSec - Mathf.Max(0.25f, holdDurationSec * 0.45f) * dt);
                OnHoldProgressChanged?.Invoke(HoldProgressNormalized);
            }

            if (_state == BlastDoorState.AmberWarning)
            {
                _warningTimerSec -= dt;
                if (_warningTimerSec <= 0f)
                {
                    _warningTimerSec = 0f;
                    PlayHydraulicSound(0.72f);
                    SetState(BlastDoorState.Closing);
                }
            }
            else if (_state == BlastDoorState.Opening)
            {
                _openAmount01 = Mathf.MoveTowards(_openAmount01, 1f, dt / Mathf.Max(0.15f, openCloseDurationSec));
                ApplyLeafPositions();
                UpdateLeafColliders();
                if (_openAmount01 >= 0.999f)
                {
                    _openAmount01 = 1f;
                    ApplyLeafPositions();
                    PlayHydraulicSound(1.22f);
                    SetState(BlastDoorState.Open);
                }
            }
            else if (_state == BlastDoorState.Closing)
            {
                _openAmount01 = Mathf.MoveTowards(_openAmount01, 0f, dt / Mathf.Max(0.15f, openCloseDurationSec));
                ApplyLeafPositions();
                UpdateLeafColliders();
                if (_openAmount01 <= 0.001f)
                {
                    _openAmount01 = 0f;
                    ApplyLeafPositions();
                    PlayHydraulicSound(0.55f);

                    // Only lock permanently when explicitly configured as an Act 3 irreversible seal.
                    if (locksPermanentlyWhenSealed || (isAirlockSeal && !allowReopen))
                    {
                        SetState(BlastDoorState.Sealed);
                        OnDoorSealed?.Invoke();
                        if (isAirlockSeal)
                        {
                            _voiceSystem?.SetAirlockOutsideCutoff(0, true);
                        }
                    }
                    else
                    {
                        SetState(BlastDoorState.Closed);
                    }
                }
            }

            UpdateBeaconVisual();
        }

        private void ApplyLeafPositions()
        {
            if (doorLeafLeft != null)
            {
                doorLeafLeft.localPosition = _leftClosedLocal + Vector3.left * (slideDistanceM * _openAmount01);
            }

            if (doorLeafRight != null)
            {
                doorLeafRight.localPosition = _rightClosedLocal + Vector3.right * (slideDistanceM * _openAmount01);
            }
        }

        private void UpdateLeafColliders()
        {
            if (leafColliders == null)
            {
                return;
            }

            // Solid blocking collision whenever not fully retracted; keep solid even while moving for safety.
            bool solid = true;
            for (int i = 0; i < leafColliders.Length; i++)
            {
                if (leafColliders[i] != null)
                {
                    leafColliders[i].enabled = solid;
                    leafColliders[i].isTrigger = false;
                }
            }
        }

        private void UpdateBeaconVisual()
        {
            Color c;
            float em = 1.6f;

            switch (_state)
            {
                case BlastDoorState.AmberWarning:
                case BlastDoorState.Opening:
                case BlastDoorState.Closing:
                    float flash = Mathf.Sin(Time.time * 12f) > 0f ? 1f : 0.14f;
                    c = new Color(1f, 0.62f, 0.08f, 1f) * flash;
                    em = 3.8f;
                    break;
                case BlastDoorState.Open:
                    c = new Color(0.24f, 0.88f, 0.36f, 1f);
                    em = 1.8f;
                    break;
                case BlastDoorState.Sealed:
                    c = new Color(0.95f, 0.16f, 0.12f, 1f);
                    em = 2.8f;
                    break;
                default:
                    c = new Color(0.90f, 0.56f, 0.14f, 1f);
                    em = 1.15f;
                    break;
            }

            if (warningBeaconLight != null)
            {
                warningBeaconLight.color = c;
                warningBeaconLight.intensity = em * 1.15f;
            }

            if (warningBeaconRenderer != null)
            {
                if (_beaconMpb == null) _beaconMpb = new MaterialPropertyBlock();
                warningBeaconRenderer.GetPropertyBlock(_beaconMpb);
                _beaconMpb.SetColor(BaseColorId, c);
                _beaconMpb.SetColor(EmissionColorId, c * em);
                warningBeaconRenderer.SetPropertyBlock(_beaconMpb);
            }
        }

        private void EnsureHydraulicAudio()
        {
            if (hydraulicAudioSource == null)
            {
                hydraulicAudioSource = gameObject.AddComponent<AudioSource>();
                hydraulicAudioSource.playOnAwake = false;
                hydraulicAudioSource.loop = false;
                hydraulicAudioSource.spatialBlend = 0.85f;
                hydraulicAudioSource.minDistance = 2f;
                hydraulicAudioSource.maxDistance = 26f;
            }

            KlaxonAudioGroups.Route(hydraulicAudioSource, KlaxonAudioChannel.SFX);

            if (customHydraulicClip != null)
            {
                hydraulicAudioSource.clip = customHydraulicClip;
                return;
            }

            const int sr = 22050;
            int len = (int)(sr * 1.05f);
            float[] samples = new float[len];
            var rng = new System.Random(4207);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.06f) * Mathf.Exp(-t * 1.9f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.22f);
                float pneumatic = (noise - lp) * 0.45f;
                float clang = Mathf.Sin(t * Mathf.PI * 2f * 64f) * Mathf.Exp(-t * 9f) * 0.55f;
                samples[i] = Mathf.Clamp((lp * 0.45f + pneumatic + clang) * env, -1f, 1f);
            }

            _proceduralHissClip = AudioClip.Create("Greybox_HydraulicBlastDoor", len, 1, sr, false);
            _proceduralHissClip.SetData(samples, 0);
            hydraulicAudioSource.clip = _proceduralHissClip;
        }

        private void PlayHydraulicSound(float pitch)
        {
            if (hydraulicAudioSource != null && hydraulicAudioSource.clip != null)
            {
                hydraulicAudioSource.pitch = pitch;
                hydraulicAudioSource.PlayOneShot(hydraulicAudioSource.clip, 0.78f);
            }
        }

        private void SetState(BlastDoorState next)
        {
            if (_state == next)
            {
                return;
            }

            _state = next;
            OnDoorStateChanged?.Invoke(_state);
        }
    }
}
