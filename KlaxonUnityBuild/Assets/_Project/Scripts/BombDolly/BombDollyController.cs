using System;
using Klaxon.Acoustics;
using Klaxon.Core;
using Klaxon.Data;
using UnityEngine;

namespace Klaxon.BombDolly
{
    public readonly struct GripScalingProfile
    {
        public readonly float MaxSpeedMult;
        public readonly float LinearForceMult;
        public readonly float SwayTorqueAmpNm;
        public readonly float BalanceStabilityMult;
        public readonly float NoiseMult;

        public GripScalingProfile(
            float maxSpeedMult,
            float linearForceMult,
            float swayTorqueAmpNm,
            float balanceStabilityMult,
            float noiseMult)
        {
            MaxSpeedMult = maxSpeedMult;
            LinearForceMult = linearForceMult;
            SwayTorqueAmpNm = swayTorqueAmpNm;
            BalanceStabilityMult = balanceStabilityMult;
            NoiseMult = noiseMult;
        }
    }

    /// <summary>
    /// Heavy 380 kg 4-point raycast/spring-suspension wobbly bomb dolly with sluggish inertia,
    /// braking coast/slide, pitch-dip on hard stops, deeper suspension sag/rebound, directional
    /// rolling vs lateral caster-slide friction, clamped PD handle springs, cradle sway clunk,
    /// low-frequency caster rumble, wet/sharp-turn spray, and player overlap-safe IgnoreCollision.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class BombDollyController : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private BombDollyConfigSO config;
        [SerializeField] private PhysicsFeelConfigSO feelConfig;

        [Header("References")]
        [SerializeField] private Rigidbody body;
        [SerializeField] private DollyHandleAnchor[] handles = new DollyHandleAnchor[4];
        [SerializeField] private Transform[] casterPivots = new Transform[4];
        [SerializeField] private Transform[] wheelVisuals = new Transform[4];
        [SerializeField] private Transform warheadCasingTransform;
        [SerializeField] private Renderer statusLampRenderer;
        [SerializeField] private Light statusLampLight;
        [SerializeField] private AudioSource wheelRattleSource;
        [SerializeField] private AudioSource clunkSource;

        [Header("Behavior")]
        [SerializeField] private bool enablePassiveHeat = true;
        [SerializeField] private float squeakEmissionIntervalSec = 1.6f;

        private float _heatPct = GameConstants.BOMB_HEAT_START;
        private float _integrityHp = GameConstants.INTEGRITY_START_HP;
        private DollyState _state = DollyState.Idle;
        private IntegrityTier _integrityTier = IntegrityTier.Tier0_Nominal;
        private int _activeGripMask;
        private int _dropCount;
        private float _dropCooldownTimer;
        private float _scrapeCooldownTimer;
        private float _runawayFuseTimer;
        private float _squeakTimer;

        private float _heatRateModifierMult = 1.0f;
        private float _heatRateModifierTimer;
        private float _noiseMultOverride = 1.0f;
        private float _noiseMultOverrideTimer;

        private int _puddleOverlapCount;
        private float _puddleFrictionMult = GameConstants.PUDDLE_LATERAL_FRICTION_MULT;
        private bool _forceWetSurfaceForDebug;

        private Vector3 _initialPosition;
        private Quaternion _initialRotation;
        private Collider[] _ownColliders;
        private bool _transportLocked;
        private bool _clientNetMirror;
        private Vector3 _netTargetPos;
        private Quaternion _netTargetRot = Quaternion.identity;
        private float _coolantPulse01;
        private float _runawayVentTimer;
        private string _lastFailureCause = "THERMAL RUNAWAY";

        // Suspension & live physics telemetry
        private int _groundContactCount;
        private float _lastMaxHandleForceN;
        private bool _isCasterSliding;
        private bool _isSharpTurnStraining;
        private float _wheelSpinRad;
        private float _wobblePhase;
        private float _wheelRattlePitch = 0.60f;
        private float _currentStrain01;
        private bool _brakingInputActive;

        // Warhead cradle sway & clunk state
        private Vector3 _prevVelocity;
        private Vector3 _smoothedAccelWorld;
        private Vector2 _casingSwayAngleDeg;
        private Vector2 _casingSwayVel;
        private Quaternion _casingBaseLocalRot = Quaternion.identity;
        private float _clunkCooldownTimer;
        private bool _wasBeyondClunkAngle;

        // Runtime-generated dev audio/particles (zero shipped AI assets)
        private ParticleSystem _scrapeSparkPs;
        private ParticleSystem _wheelSprayPs;
        private AudioClip _proceduralRumbleClip;
        private AudioClip _proceduralClunkClip;
        private AudioClip _proceduralSpringRattleClip;
        private AudioClip _proceduralGeigerBurstClip;
        private AudioClip _proceduralGroanClip;
        private AudioClip _proceduralHandbrakeClip;
        private AudioSource _stressAudioSource;
        private AudioSource _handbrakeSource;
        private float _sprayTimer;
        private float _bumpCooldownTimer;
        private float[] _prevWheelComp = new float[4];
        private float _impactFlare01;
        private float _needleSnapDeg;
        private float _tierCrackFlickerTimer;
        private int _lastRecordedTierIdx;

        // Critically damped 6-DOF omnidirectional swivel-caster drive + fine pivot + handbrake + wet tracks
        private struct CrewDriveIntent
        {
            public Vector3 MoveDirWorld;
            public float LookYawDeg;
            public bool FreeLookActive;
            public bool HandbrakeHeld;
            public float RotateInput; // -1 CCW (Q), +1 CW (R)
        }

        private readonly float[] _casterYawDeg = new float[4];
        private readonly float[] _casterSpinRad = new float[4];
        private Vector3 _clientDerivedVel;

        private readonly System.Collections.Generic.Dictionary<ulong, CrewDriveIntent> _crewIntents =
            new System.Collections.Generic.Dictionary<ulong, CrewDriveIntent>(4);
        private Vector3 _smoothedDriveForce;
        private Vector3 _driveForceVel;
        private bool _handbrakeActive;
        private float _wetTrackRemainTimer;
        private Vector3 _lastTrackPos;
        private Material _wetTrackMat;

        private MaterialPropertyBlock _lampMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // Canonical events
        public event Action<DollyState> OnDollyStateChanged;
        public event Action<IntegrityTier> OnIntegrityTierChanged;
        public event Action<float> OnWallScrape;
        public event Action<Vector3> OnDollyDropped;
        public event Action OnBombRunaway;
        public event Action OnBombDetonated;
        public event Action<float> OnHeatDeltaApplied;
        public event Action<float, float> OnImpactFeedback; // (intensity, durationSec)

        // Public read-only state & telemetry
        public DollyState State => _state;
        public IntegrityTier Tier => _integrityTier;
        public float HeatPct => _heatPct;
        public float IntegrityHp => _integrityHp;
        public int ActiveGripMask => _activeGripMask;
        public int ActiveGripCount => CountBits(_activeGripMask);
        public int DropCount => _dropCount;
        public float RunawayFuseRemainingSec => _runawayFuseTimer;
        public bool IsKinematic => body != null && body.isKinematic;
        public Vector3 CurrentVelocity => body != null ? body.linearVelocity : Vector3.zero;
        public float CurrentSpeedMps => body != null ? body.linearVelocity.magnitude : 0f;
        public float CurrentTiltDeg => Vector3.Angle(transform.up, Vector3.up);
        public float CurrentRollSignedDeg => Vector3.SignedAngle(Vector3.up, Vector3.ProjectOnPlane(transform.up, transform.forward), transform.forward);
        public float CurrentYawRateDegPerSec => body != null ? body.angularVelocity.y * Mathf.Rad2Deg : 0f;
        public bool IsOnWetSurface => _puddleOverlapCount > 0 || _forceWetSurfaceForDebug;
        public float LateralFrictionMultiplier => IsOnWetSurface ? _puddleFrictionMult : 1.0f;
        public int GroundContactCount => _groundContactCount;
        public float LastMaxHandleForceN => _lastMaxHandleForceN;
        public bool IsCasterSliding => _isCasterSliding;
        public bool IsSharpTurnStraining => _isSharpTurnStraining;
        public float WheelRattlePitch => _wheelRattlePitch;
        public float CurrentStrain01 => _currentStrain01;
        public bool IsHandbrakeActive => _handbrakeActive;
        public float CoolantPulse01 => _coolantPulse01;
        public float ImpactFlare01 => _impactFlare01;
        public float NeedleSnapDeg => _needleSnapDeg;
        public float TierCrackFlickerTimer => _tierCrackFlickerTimer;
        public bool IsTransportLocked => _transportLocked;
        public string LastFailureCause => _lastFailureCause;
        public Rigidbody Body => body;
        public DollyHandleAnchor[] Handles => handles;
        public BombDollyConfigSO Config => config;
        public PhysicsFeelConfigSO FeelConfig => feelConfig;

        public GripScalingProfile CurrentGripProfile => GetGripScalingProfile(ActiveGripCount);

        public static GripScalingProfile GetGripScalingProfile(int activeGrips)
        {
            switch (Mathf.Clamp(activeGrips, 0, 4))
            {
                case 4:
                    return new GripScalingProfile(1.15f, 1.32f, 0.0f, 1.50f, 0.75f);
                case 3:
                    return new GripScalingProfile(1.00f, 0.90f, 18.0f, 1.15f, 1.00f);
                case 2:
                    return new GripScalingProfile(0.80f, 0.62f, 45.0f, 0.85f, 1.30f);
                case 1:
                    return new GripScalingProfile(0.48f, 0.36f, 92.0f, 0.45f, 1.75f);
                default:
                    return new GripScalingProfile(0.00f, 0.00f, 0.0f, 1.00f, 0.20f);
            }
        }

        public float GetMaxHaulSpeedMps(int activeGrips)
        {
            // Single source of truth: PhysicsFeelConfig governs live cart feel (BombDollyConfig is fallback only).
            if (feelConfig != null)
            {
                switch (Mathf.Clamp(activeGrips, 0, 4))
                {
                    case 4: return feelConfig.maxSpeed4Hand;
                    case 3: return feelConfig.maxSpeed3Hand;
                    case 2: return feelConfig.maxSpeed2Hand;
                    case 1: return feelConfig.maxSpeed1Hand;
                    default: return 0f;
                }
            }

            BombDollyConfigSO cfg = config;
            switch (Mathf.Clamp(activeGrips, 0, 4))
            {
                case 4: return cfg != null ? cfg.fourGripMaxSpeedMps : 2.85f;
                case 3: return cfg != null ? cfg.threeGripMaxSpeedMps : 2.35f;
                case 2: return cfg != null ? cfg.twoGripMaxSpeedMps : 1.85f;
                case 1: return cfg != null ? cfg.soloMaxSpeedMps : 1.35f;
                default: return 0f;
            }
        }

        private float GetForceMultiplier(int activeGrips)
        {
            BombDollyConfigSO cfg = config;
            switch (Mathf.Clamp(activeGrips, 0, 4))
            {
                case 4: return cfg != null ? cfg.fourGripForceMult : 1.32f;
                case 3: return cfg != null ? cfg.threeGripForceMult : 0.90f;
                case 2: return cfg != null ? cfg.twoGripForceMult : 0.62f;
                case 1: return cfg != null ? cfg.soloForceMult : 0.36f;
                default: return 0f;
            }
        }

        public void SetBrakingIntent(bool braking)
        {
            _brakingInputActive = braking;
        }

        public void SetTransportLocked(bool locked)
        {
            _transportLocked = locked;
            if (body != null)
            {
                if (locked)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.isKinematic = true;
                }
                else
                {
                    body.isKinematic = false;
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.WakeUp();
                }
            }
        }

        public void SetInitialPose(Vector3 worldPos, Quaternion worldRot)
        {
            _initialPosition = worldPos;
            _initialRotation = worldRot;
        }

        public void NotifyCoolantPulse(float strength01 = 1f)
        {
            _coolantPulse01 = Mathf.Clamp01(Mathf.Max(_coolantPulse01, strength01));
        }

        public void EmitRunawayVentBurst()
        {
            PlayScrapeSparks(transform.position + Vector3.up * 0.85f + transform.right * UnityEngine.Random.Range(-0.28f, 0.28f));
            if (_wheelSprayPs != null)
            {
                var main = _wheelSprayPs.main;
                main.startColor = new Color(0.96f, 0.94f, 0.88f, 0.78f);
                _wheelSprayPs.transform.position = transform.position + Vector3.up * 0.92f;
                _wheelSprayPs.Emit(6);
            }
        }

        public void SilenceAudioForDetonation(bool silenced)
        {
            if (wheelRattleSource != null) wheelRattleSource.mute = silenced;
            if (clunkSource != null) clunkSource.mute = silenced;
            if (_stressAudioSource != null) _stressAudioSource.mute = silenced;
            if (_handbrakeSource != null) _handbrakeSource.mute = silenced;
        }

        /// <summary>
        /// Triggers cooldown-gated, impulse-scaled bump/scrape reaction on the bomb:
        /// violent cradle rock, spark burst, inspection-window amber/red flare,
        /// heat-needle snap-jump, micro camera punch, and layered steel/spring/geiger/groan audio.
        /// </summary>
        public void TriggerBumpImpact(float impulse01, Vector3 contactPoint, bool applyHeatPenalty = true)
        {
            if (_state == DollyState.Detonated || _state == DollyState.Disarmed || _bumpCooldownTimer > 0f)
            {
                return;
            }

            float imp = Mathf.Clamp(impulse01, 0.22f, 1.0f);
            _bumpCooldownTimer = Mathf.Lerp(0.62f, 0.42f, imp);

            // Violent bomb casing jolt inside its steel cradle!
            Vector2 kickSign = new Vector2(
                UnityEngine.Random.value > 0.5f ? 1f : -1f,
                UnityEngine.Random.value > 0.5f ? 1f : -1f);
            _casingSwayVel += new Vector2(kickSign.x * Mathf.Lerp(42f, 115f, imp), kickSign.y * Mathf.Lerp(54f, 138f, imp));

            // Brief amber/red inspection-window + dome flare and unmistakable heat-needle snap-jump.
            _impactFlare01 = Mathf.Max(_impactFlare01, Mathf.Lerp(0.55f, 1.0f, imp));
            _needleSnapDeg = Mathf.Max(_needleSnapDeg, Mathf.Lerp(10f, 26f, imp));

            if (applyHeatPenalty)
            {
                float bumpHeat = Mathf.Lerp(1.6f, 5.5f, imp);
                float bumpDmg = Mathf.Lerp(1.5f, 6.0f, imp);
                _integrityHp = Mathf.Max(0f, _integrityHp - bumpDmg);
                ApplyHeatDelta(bumpHeat);
            }

            PlayScrapeSparks(contactPoint, (int)Mathf.Lerp(8f, 24f, imp));
            PlayLayeredImpactAudio(imp);

            float shakeAmt = (config != null ? config.cameraShakeIntensity : 0.16f) * Mathf.Lerp(0.55f, 1.65f, imp);
            float shakeDur = (config != null ? config.cameraShakeDurationSec : 0.28f) * Mathf.Lerp(0.75f, 1.25f, imp);
            OnImpactFeedback?.Invoke(shakeAmt, shakeDur);
            TraumaCamera.AddTraumaAt(Mathf.Lerp(0.18f, 0.50f, imp), contactPoint, 20f);
            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, contactPoint, Mathf.Lerp(10f, 22f, imp) * _noiseMultOverride, 0, 0);
        }

        private void Awake()
        {
            if (body == null)
            {
                body = GetComponent<Rigidbody>();
            }

            if (config == null)
            {
                config = ScriptableObject.CreateInstance<BombDollyConfigSO>();
            }

            ConfigureRigidbody();
            _ownColliders = GetComponentsInChildren<Collider>(true);
            _initialPosition = transform.position;
            _initialRotation = transform.rotation;
            _lampMpb = new MaterialPropertyBlock();

            if (warheadCasingTransform != null)
            {
                _casingBaseLocalRot = warheadCasingTransform.localRotation;
            }

            if (handles == null || handles.Length != 4)
            {
                handles = GetComponentsInChildren<DollyHandleAnchor>(true);
            }

            EnsureSparkParticleSystem();
            EnsureSprayParticleSystem();
            EnsureProceduralDevAudio();
            UpdateIntegrityTier();
            RefreshLampVisual();
        }

        private void OnDestroy()
        {
            if (_proceduralRumbleClip != null)
            {
                Destroy(_proceduralRumbleClip);
            }

            if (_proceduralClunkClip != null)
            {
                Destroy(_proceduralClunkClip);
            }

            if (_proceduralSpringRattleClip != null)
            {
                Destroy(_proceduralSpringRattleClip);
            }

            if (_proceduralGeigerBurstClip != null)
            {
                Destroy(_proceduralGeigerBurstClip);
            }

            if (_proceduralGroanClip != null)
            {
                Destroy(_proceduralGroanClip);
            }

            if (_proceduralHandbrakeClip != null)
            {
                Destroy(_proceduralHandbrakeClip);
            }

            if (_wetTrackMat != null)
            {
                Destroy(_wetTrackMat);
            }
        }

        private void ConfigureRigidbody()
        {
            body.isKinematic = false;
            body.constraints = RigidbodyConstraints.None; // Full 6-DOF unlocked!
            body.mass = feelConfig != null ? feelConfig.dollyMassKg : (config != null ? config.massKg : 360f);
            body.linearDamping = config != null ? config.linearAirDamping : 0.14f;
            body.angularDamping = feelConfig != null ? feelConfig.crewAngularDamp : 3.6f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.centerOfMass = feelConfig != null ? feelConfig.dollyCenterOfMassOffset : new Vector3(0f, -0.34f, 0f);
            body.useGravity = true;
            body.WakeUp();
        }

        public void SetConfig(BombDollyConfigSO dollyConfig, PhysicsFeelConfigSO feel = null)
        {
            config = dollyConfig;
            if (feel != null) feelConfig = feel;
            if (body != null)
            {
                ConfigureRigidbody();
            }
        }

        public void SetFeelConfig(PhysicsFeelConfigSO feel)
        {
            feelConfig = feel;
            if (body != null && feelConfig != null)
            {
                body.mass = feelConfig.dollyMassKg;
            }
        }

        public void SetCrewDriveIntent(ulong occupantId, Vector3 moveDirWorld, float lookYawDeg, bool freeLookActive, bool handbrakeHeld, float rotateInput = 0f)
        {
            moveDirWorld.y = 0f;
            if (moveDirWorld.sqrMagnitude > 1f) moveDirWorld.Normalize();
            _crewIntents[occupantId] = new CrewDriveIntent
            {
                MoveDirWorld = moveDirWorld,
                LookYawDeg = lookYawDeg,
                FreeLookActive = freeLookActive,
                HandbrakeHeld = handbrakeHeld,
                RotateInput = Mathf.Clamp(rotateInput, -1f, 1f)
            };
        }

        public void SetCasterPivots(Transform[] pivots)
        {
            casterPivots = pivots;
        }

        public float GetCasterYawDeg(int index)
        {
            if (index < 0 || index >= _casterYawDeg.Length) return 0f;
            return _casterYawDeg[index];
        }

        public void ClearCrewDriveIntent(ulong occupantId)
        {
            _crewIntents.Remove(occupantId);
        }

        public void SetVisualRefs(
            DollyHandleAnchor[] newHandles,
            Transform[] newWheelVisuals,
            Transform casingTransform,
            Renderer lampRenderer,
            Light lampLight)
        {
            handles = newHandles;
            wheelVisuals = newWheelVisuals;
            warheadCasingTransform = casingTransform;
            if (warheadCasingTransform != null)
            {
                _casingBaseLocalRot = warheadCasingTransform.localRotation;
            }

            if (lampRenderer != null)
            {
                statusLampRenderer = lampRenderer;
            }

            if (lampLight != null)
            {
                statusLampLight = lampLight;
            }

            _ownColliders = GetComponentsInChildren<Collider>(true);
            RefreshLampVisual();
        }

        public void SetHandles(DollyHandleAnchor[] newHandles, Renderer lampRenderer = null, Light lampLight = null)
        {
            handles = newHandles;
            if (lampRenderer != null)
            {
                statusLampRenderer = lampRenderer;
            }

            if (lampLight != null)
            {
                statusLampLight = lampLight;
            }

            _ownColliders = GetComponentsInChildren<Collider>(true);
            RefreshLampVisual();
        }

        public void SetPlayerCollisionIgnored(Collider playerCollider, bool ignored)
        {
            if (playerCollider == null)
            {
                return;
            }

            if (_ownColliders == null || _ownColliders.Length == 0)
            {
                _ownColliders = GetComponentsInChildren<Collider>(true);
            }

            for (int i = 0; i < _ownColliders.Length; i++)
            {
                Collider col = _ownColliders[i];
                if (col != null && col != playerCollider && !col.isTrigger)
                {
                    Physics.IgnoreCollision(playerCollider, col, ignored);
                }
            }
        }

        /// <summary>
        /// Checks whether a player capsule overlaps any solid collider on this dolly,
        /// inflated by clearanceMarginM, so collision is only re-enabled when cleanly outside.
        /// </summary>
        public bool IsCapsuleOverlappingSolid(Vector3 point1, Vector3 point2, float radius, float clearanceMarginM)
        {
            if (_ownColliders == null || _ownColliders.Length == 0)
            {
                _ownColliders = GetComponentsInChildren<Collider>(true);
            }

            Collider[] hits = Physics.OverlapCapsule(point1, point2, radius + clearanceMarginM, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider h = hits[i];
                if (h == null || h.isTrigger)
                {
                    continue;
                }

                if (h.transform.IsChildOf(transform))
                {
                    return true;
                }
            }

            return false;
        }

        public int FindNearestFreeHandle(Vector3 worldPos, bool preferFrontBar)
        {
            if (handles == null)
            {
                return -1;
            }

            int bestIdx = -1;
            float bestScore = float.MaxValue;

            for (int i = 0; i < handles.Length; i++)
            {
                DollyHandleAnchor h = handles[i];
                if (h == null || h.IsOccupied)
                {
                    continue;
                }

                bool isFrontSlot = i == 0 || i == 1;
                float dist = Vector3.Distance(worldPos, h.transform.position);
                float bias = isFrontSlot == preferFrontBar ? 0f : 10f;
                float score = dist + bias;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        public bool TryAttachHandle(int handleIdx, ulong playerNetId)
        {
            return TryAttachHandle(handleIdx, playerNetId, null, false, null);
        }

        public bool TryAttachHandle(
            int handleIdx,
            ulong occupantId,
            Transform followTransform,
            bool isSimulated,
            Vector3? customLocalOffset = null)
        {
            if (!IsValidHandleIndex(handleIdx) || handles[handleIdx] == null)
            {
                return false;
            }

            if (_state == DollyState.Dropped ||
                _state == DollyState.Cradled ||
                _state == DollyState.Disarmed ||
                _state == DollyState.Detonated)
            {
                return false;
            }

            if (handles[handleIdx].IsOccupied)
            {
                return false;
            }

            handles[handleIdx].Attach(occupantId, followTransform, isSimulated, customLocalOffset);
            _activeGripMask |= 1 << handleIdx;
            if (body != null)
            {
                body.WakeUp();
            }

            if (_state == DollyState.Idle && ActiveGripCount > 0)
            {
                TransitionState(DollyState.Hauled);
            }

            return true;
        }

        public void DetachHandle(int handleIdx)
        {
            if (!IsValidHandleIndex(handleIdx) || handles[handleIdx] == null || !handles[handleIdx].IsOccupied)
            {
                return;
            }

            _crewIntents.Remove(handles[handleIdx].OccupantId);
            handles[handleIdx].Detach();
            _activeGripMask &= ~(1 << handleIdx);

            if (_state == DollyState.Hauled && ActiveGripCount == 0)
            {
                TransitionState(DollyState.Idle);
            }
        }

        public void DetachAllHandles()
        {
            if (handles != null)
            {
                for (int i = 0; i < handles.Length; i++)
                {
                    if (handles[i] != null && handles[i].IsOccupied)
                    {
                        handles[i].Detach();
                    }
                }
            }

            _crewIntents.Clear();
            _smoothedDriveForce = Vector3.zero;
            _driveForceVel = Vector3.zero;
            _handbrakeActive = false;
            _activeGripMask = 0;
            _lastMaxHandleForceN = 0f;
            _currentStrain01 = 0f;
            if (_state == DollyState.Hauled)
            {
                TransitionState(DollyState.Idle);
            }
        }

        public int FindHandleHeldBy(ulong occupantId)
        {
            if (handles == null)
            {
                return -1;
            }

            for (int i = 0; i < handles.Length; i++)
            {
                if (handles[i] != null && handles[i].IsOccupied && handles[i].OccupantId == occupantId)
                {
                    return i;
                }
            }

            return -1;
        }

        public void SetHandleTargetWorldPos(int handleIdx, Vector3 worldPos)
        {
            if (IsValidHandleIndex(handleIdx) && handles[handleIdx] != null)
            {
                handles[handleIdx].SetTargetWorldPosition(worldPos);
            }
        }

        public void ApplyHeatDelta(float delta)
        {
            if (_state == DollyState.Detonated || _state == DollyState.Disarmed)
            {
                return;
            }

            if (_state == DollyState.Runaway && delta < 0f)
            {
                return;
            }

            float previous = _heatPct;
            _heatPct = Mathf.Clamp(_heatPct + delta, GameConstants.BOMB_HEAT_MIN, GameConstants.BOMB_HEAT_MAX);
            if (!Mathf.Approximately(previous, _heatPct))
            {
                OnHeatDeltaApplied?.Invoke(_heatPct - previous);
                if (delta < -1f)
                {
                    NotifyCoolantPulse(Mathf.Clamp01(-delta / 25f));
                }
            }

            UpdateIntegrityTier();
            CheckRunawayThreshold();
        }

        public void ApplyHeatRateModifier(float mult, float durationSec)
        {
            _heatRateModifierMult = Mathf.Max(0.0f, mult);
            _heatRateModifierTimer = Mathf.Max(0.0f, durationSec);
        }

        public void ApplyNoiseModifier(float mult, float durationSec)
        {
            _noiseMultOverride = Mathf.Max(0.1f, mult);
            _noiseMultOverrideTimer = Mathf.Max(0.0f, durationSec);
        }

        public void RegisterPuddleEnter(float lateralFrictionMult)
        {
            _puddleOverlapCount++;
            _puddleFrictionMult = Mathf.Clamp(lateralFrictionMult, 0.25f, 1.0f);
        }

        public void RegisterPuddleExit()
        {
            _puddleOverlapCount = Mathf.Max(0, _puddleOverlapCount - 1);
            if (_puddleOverlapCount == 0)
            {
                _puddleFrictionMult = config != null ? config.puddleLateralFrictionMult : GameConstants.PUDDLE_LATERAL_FRICTION_MULT;
            }
        }

        public void SetDebugWetSurface(bool wet)
        {
            _forceWetSurfaceForDebug = wet;
        }

        public void SetPassiveHeatEnabled(bool enabled)
        {
            enablePassiveHeat = enabled;
        }

        public void SetDebugHeat(float heatPct)
        {
            _heatPct = Mathf.Clamp(heatPct, GameConstants.BOMB_HEAT_MIN, GameConstants.BOMB_HEAT_MAX);
            if ((_state == DollyState.Runaway || _state == DollyState.Detonated) &&
                _heatPct < GameConstants.RUNAWAY_THRESHOLD_HEAT && _integrityHp > 0f)
            {
                _runawayFuseTimer = 0f;
                TransitionState(ActiveGripCount > 0 ? DollyState.Hauled : DollyState.Idle);
            }

            UpdateIntegrityTier();
            CheckRunawayThreshold();
            RefreshLampVisual();
        }

        public void ApplyIntegrityRepair(float hpDelta)
        {
            if (_state == DollyState.Detonated || _state == DollyState.Disarmed) return;
            _integrityHp = Mathf.Clamp(_integrityHp + Mathf.Max(0f, hpDelta), 0f, GameConstants.INTEGRITY_START_HP);
            UpdateIntegrityTier();
            RefreshLampVisual();
            PlayMetallicClunk(0.75f, 1.08f);
        }

        public bool HasCartBell { get; private set; }
        private GameObject _cartBellObj;

        public void InstallCartBell()
        {
            if (HasCartBell) return;
            HasCartBell = true;
            if (_cartBellObj == null)
            {
                _cartBellObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _cartBellObj.name = "Installed_CartBell";
                Destroy(_cartBellObj.GetComponent<Collider>());
                _cartBellObj.transform.SetParent(transform, false);
                _cartBellObj.transform.localPosition = new Vector3(0.28f, 1.08f, -0.78f);
                _cartBellObj.transform.localScale = new Vector3(0.11f, 0.08f, 0.11f);
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material brass = new Material(sh);
                brass.SetColor("_BaseColor", new Color(0.92f, 0.72f, 0.22f, 1f));
                brass.SetFloat("_Metallic", 0.90f);
                brass.SetFloat("_Smoothness", 0.65f);
                _cartBellObj.GetComponent<Renderer>().sharedMaterial = brass;
            }
            _cartBellObj.SetActive(true);
            PlayMetallicClunk(0.65f, 1.85f);
        }

        public void RingCartBell()
        {
            PlayMetallicClunk(0.95f, 2.35f);
            AcousticBus.Emit(AcousticEventId.ACT_TIMER_RING, transform.position, 26.0f, 1, 1);
            Debug.Log("[KLAXON CartBell] *RING-RING!* (r=26m noise)");
        }

        public void TriggerDoorBump(Vector3 contactPoint, float heatDelta = 4.0f, float hpDmg = 6.0f)
        {
            if (_state == DollyState.Detonated || _state == DollyState.Disarmed || _scrapeCooldownTimer > 0f) return;
            float cd = feelConfig != null ? feelConfig.doorBumpCooldownSec : 1.25f;
            float h = feelConfig != null ? feelConfig.doorBumpHeatPenalty : heatDelta;
            float d = feelConfig != null ? feelConfig.doorBumpIntegrityDamage : hpDmg;
            _scrapeCooldownTimer = cd;
            _integrityHp = Mathf.Max(0f, _integrityHp - d);
            ApplyHeatDelta(h);
            _casingSwayVel += new Vector2(UnityEngine.Random.Range(-1f, 1f) * 58f, UnityEngine.Random.Range(-1f, 1f) * 85f);
            _impactFlare01 = Mathf.Max(_impactFlare01, 0.72f);
            _needleSnapDeg = Mathf.Max(_needleSnapDeg, 16f);
            PlayScrapeSparks(contactPoint, 12);
            PlayLayeredImpactAudio(0.60f);
            OnImpactFeedback?.Invoke(0.14f, 0.24f);
            TraumaCamera.AddTraumaAt(0.28f, contactPoint, 18f);
            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, contactPoint, 16f * _noiseMultOverride, 0, 0);
        }

        public void TriggerHunterSlash(Vector3 contactPoint)
        {
            if (_state == DollyState.Detonated || _state == DollyState.Disarmed) return;
            float h = feelConfig != null ? feelConfig.hunterBombSlashHeat : 12.0f;
            float d = feelConfig != null ? feelConfig.hunterBombSlashDamage : 18.0f;
            _integrityHp = Mathf.Max(0f, _integrityHp - d);
            ApplyHeatDelta(h);
            _casingSwayVel += new Vector2(UnityEngine.Random.Range(-1f, 1f) * 145f, 175f);
            _impactFlare01 = 1.0f;
            _needleSnapDeg = 32f;
            PlayScrapeSparks(contactPoint, 28);
            PlayLayeredImpactAudio(1.0f);
            OnImpactFeedback?.Invoke(0.28f, 0.36f);
            TraumaCamera.AddTraumaAt(0.62f, contactPoint, 24f);
            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, contactPoint, 28f, 0, 0);
        }

        public void LockInCradle(Vector3 worldPos)
        {
            transform.SetPositionAndRotation(new Vector3(worldPos.x, transform.position.y, worldPos.z), Quaternion.identity);
            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }

            _transportLocked = true;
            TransitionState(DollyState.Cradled);
            PlayMetallicClunk(0.95f, 0.72f);
        }

        public void ForceImmediateDetonation(string cause = "EVACUATION WINDOW EXPIRED")
        {
            if (_state == DollyState.Detonated) return;
            _lastFailureCause = cause;
            _heatPct = 100f;
            _integrityHp = 0f;
            _runawayFuseTimer = 0f;
            TransitionState(DollyState.Detonated);
            OnBombDetonated?.Invoke();
        }

        public void TriggerWallScrape(float impactSpeedMps, Vector3 contactPoint)
        {
            if (_state == DollyState.Detonated || _state == DollyState.Disarmed || _scrapeCooldownTimer > 0f)
            {
                return;
            }

            float cooldown = config != null ? config.wallScrapeCooldownSec : GameConstants.DOLLY_WALL_SCRAPE_COOLDOWN_SEC;
            float dmg = feelConfig != null ? feelConfig.wallScrapeIntegrityDamage : (config != null ? config.wallScrapeIntegrityDamage : GameConstants.SCRAPE_INTEGRITY_DAMAGE);
            float heatPenalty = feelConfig != null ? feelConfig.wallScrapeHeatPenalty : (config != null ? config.wallScrapeHeatPenalty : GameConstants.WALL_SCRAPE_HEAT_PENALTY);
            float shakeAmt = config != null ? config.cameraShakeIntensity : 0.16f;
            float shakeDur = config != null ? config.cameraShakeDurationSec : 0.28f;
            float imp = Mathf.Clamp01((impactSpeedMps - 0.35f) / 3.2f);
            imp = Mathf.Max(0.35f, imp);

            _scrapeCooldownTimer = cooldown;
            _integrityHp = Mathf.Max(0f, _integrityHp - dmg * Mathf.Lerp(0.65f, 1.3f, imp));
            ApplyHeatDelta(heatPenalty * Mathf.Lerp(0.65f, 1.3f, imp));

            // Violent casing kick, flare & analog needle snap-jump.
            _casingSwayVel += new Vector2(UnityEngine.Random.Range(-1f, 1f) * 85f * imp, (UnityEngine.Random.value > 0.5f ? 1f : -1f) * 145f * imp);
            _impactFlare01 = Mathf.Max(_impactFlare01, Mathf.Lerp(0.75f, 1.0f, imp));
            _needleSnapDeg = Mathf.Max(_needleSnapDeg, Mathf.Lerp(14f, 30f, imp));

            PlayScrapeSparks(contactPoint, (int)Mathf.Lerp(14f, 30f, imp));
            PlayLayeredImpactAudio(imp);
            OnImpactFeedback?.Invoke(shakeAmt * Mathf.Lerp(0.95f, 2.0f, imp), shakeDur * 1.15f);
            TraumaCamera.AddTraumaAt(Mathf.Lerp(0.24f, 0.58f, imp), contactPoint, 22f);

            float radius = Mathf.Lerp(18f, 26f, imp) * _noiseMultOverride;
            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_WALL_SCRAPE, contactPoint, radius, 0, 0);
            OnWallScrape?.Invoke(impactSpeedMps);
        }

        public void TriggerDrop(Vector3 worldPos)
        {
            if (_state == DollyState.Dropped || _state == DollyState.Detonated || _state == DollyState.Disarmed)
            {
                return;
            }

            float cooldown = config != null ? config.dropCooldownSec : GameConstants.DOLLY_DROP_COOLDOWN_SEC;
            float dmg = config != null ? config.dropIntegrityDamage : GameConstants.DROP_INTEGRITY_DAMAGE;
            float heatPenalty = config != null ? config.dropHeatPenalty : GameConstants.DROP_HEAT_PENALTY;
            float shakeAmt = (config != null ? config.cameraShakeIntensity : 0.16f) * 2.0f;
            float shakeDur = (config != null ? config.cameraShakeDurationSec : 0.28f) * 1.5f;

            DetachAllHandles();
            _dropCount++;
            _dropCooldownTimer = cooldown;
            _integrityHp = Mathf.Max(0f, _integrityHp - dmg);
            TransitionState(DollyState.Dropped);

            ApplyHeatDelta(heatPenalty);
            PlayScrapeSparks(worldPos + Vector3.up * 0.25f);
            PlayMetallicClunk(1.0f, 0.55f);
            OnImpactFeedback?.Invoke(shakeAmt, shakeDur);
            TraumaCamera.AddTraumaAt(0.65f, worldPos, 28f);
            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_DROP, worldPos, 30.0f, 0, 0);
            OnDollyDropped?.Invoke(worldPos);
        }

        public void ResetDolly()
        {
            DetachAllHandles();
            if (body != null)
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }

                body.position = _initialPosition;
                body.rotation = _initialRotation;
                transform.SetPositionAndRotation(_initialPosition, _initialRotation);
                if (!body.isKinematic) body.WakeUp();
            }
            else
            {
                transform.SetPositionAndRotation(_initialPosition, _initialRotation);
            }

            _prevVelocity = Vector3.zero;
            _smoothedAccelWorld = Vector3.zero;
            _casingSwayAngleDeg = Vector2.zero;
            _casingSwayVel = Vector2.zero;
            _heatPct = GameConstants.BOMB_HEAT_START;
            _integrityHp = GameConstants.INTEGRITY_START_HP;
            _dropCount = 0;
            _dropCooldownTimer = 0f;
            _scrapeCooldownTimer = 0f;
            _runawayFuseTimer = 0f;
            _heatRateModifierMult = 1.0f;
            _heatRateModifierTimer = 0f;
            _noiseMultOverride = 1.0f;
            _noiseMultOverrideTimer = 0f;
            _forceWetSurfaceForDebug = false;
            _isCasterSliding = false;
            _isSharpTurnStraining = false;
            _currentStrain01 = 0f;
            _coolantPulse01 = 0f;
            _impactFlare01 = 0f;
            _needleSnapDeg = 0f;
            _tierCrackFlickerTimer = 0f;
            _bumpCooldownTimer = 0f;
            _lastRecordedTierIdx = 0;
            _brakingInputActive = false;
            _transportLocked = false;
            _lastFailureCause = "THERMAL RUNAWAY";
            SilenceAudioForDetonation(false);
            if (body != null)
            {
                body.isKinematic = false;
            }
            _state = DollyState.Idle;
            UpdateIntegrityTier();
            RefreshLampVisual();
            OnDollyStateChanged?.Invoke(_state);
        }

        public bool IsClientNetworkMirror => _clientNetMirror;

        public void SetClientNetworkMirror(bool mirror)
        {
            _clientNetMirror = mirror;
            if (body != null)
            {
                body.isKinematic = mirror || _transportLocked;
                body.interpolation = mirror ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
            }

            if (mirror)
            {
                _netTargetPos = transform.position;
                _netTargetRot = transform.rotation;
            }
        }

        public void ApplyNetworkSnapshot(Vector3 pos, Quaternion rot, float heatPct, float hp, IntegrityTier tier, DollyState state, int gripMask)
        {
            _netTargetPos = pos;
            _netTargetRot = rot;
            _heatPct = heatPct;
            _integrityHp = hp;
            bool tierChanged = _integrityTier != tier;
            bool stateChanged = _state != state;
            _integrityTier = tier;
            _state = state;
            _activeGripMask = gripMask;
            RefreshLampVisual();
            if (tierChanged) OnIntegrityTierChanged?.Invoke(_integrityTier);
            if (stateChanged)
            {
                OnDollyStateChanged?.Invoke(_state);
                if (_state == DollyState.Runaway) OnBombRunaway?.Invoke();
            }
        }

        private void FixedUpdate()
        {
            if (_transportLocked || _clientNetMirror)
            {
                return;
            }

            float dt = Time.fixedDeltaTime;

            // Support live Play-mode config tuning immediately! (PhysicsFeelConfig governs live mass.)
            if (body != null)
            {
                if (feelConfig != null)
                {
                    body.mass = feelConfig.dollyMassKg;
                    body.angularDamping = feelConfig.crewAngularDamp;
                    body.centerOfMass = feelConfig.dollyCenterOfMassOffset;
                }
                else if (config != null)
                {
                    body.mass = config.massKg;
                    body.angularDamping = config.angularAirDamping;
                    body.centerOfMass = config.centerOfMassOffset;
                }

                if (config != null) body.linearDamping = config.linearAirDamping;
            }

            if (_scrapeCooldownTimer > 0f) _scrapeCooldownTimer = Mathf.Max(0f, _scrapeCooldownTimer - dt);
            if (_bumpCooldownTimer > 0f) _bumpCooldownTimer = Mathf.Max(0f, _bumpCooldownTimer - dt);
            if (_clunkCooldownTimer > 0f) _clunkCooldownTimer = Mathf.Max(0f, _clunkCooldownTimer - dt);

            if (_heatRateModifierTimer > 0f)
            {
                _heatRateModifierTimer -= dt;
                if (_heatRateModifierTimer <= 0f) _heatRateModifierMult = 1.0f;
            }

            if (_noiseMultOverrideTimer > 0f)
            {
                _noiseMultOverrideTimer -= dt;
                if (_noiseMultOverrideTimer <= 0f) _noiseMultOverride = 1.0f;
            }

            Vector3 rawAccel = (body.linearVelocity - _prevVelocity) / Mathf.Max(0.008f, dt);
            _smoothedAccelWorld = Vector3.Lerp(_smoothedAccelWorld, rawAccel, Mathf.Clamp01(dt * 12f));

            TickStateMachine(dt);
            TickRaycastSuspensionAndFriction(dt);
            TickHandleSprings(dt);
            TickWobblePitchAndSelfRighting(dt);
            TickRollingSqueakAndRattle(dt);
            _prevVelocity = body.linearVelocity;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_clientNetMirror)
            {
                float t = 1f - Mathf.Exp(-14f * dt);
                Vector3 prevPos = transform.position;
                transform.SetPositionAndRotation(
                    Vector3.Lerp(transform.position, _netTargetPos, t),
                    Quaternion.Slerp(transform.rotation, _netTargetRot, t));
                if (dt > 0.0001f) _clientDerivedVel = Vector3.Lerp(_clientDerivedVel, (transform.position - prevPos) / dt, t);
                UpdateCasterVisualsFromVelocity(_clientDerivedVel, dt, config != null ? config.wheelRadiusM : 0.16f);
            }
            if (_coolantPulse01 > 0f)
            {
                _coolantPulse01 = Mathf.Max(0f, _coolantPulse01 - dt * 0.24f);
            }

            if (_impactFlare01 > 0f)
            {
                _impactFlare01 = Mathf.Max(0f, _impactFlare01 - dt * 2.1f);
            }

            if (_needleSnapDeg > 0f)
            {
                _needleSnapDeg = Mathf.Max(0f, _needleSnapDeg - dt * 42f);
            }

            if (_tierCrackFlickerTimer > 0f)
            {
                _tierCrackFlickerTimer = Mathf.Max(0f, _tierCrackFlickerTimer - dt);
            }

            if (_state == DollyState.Runaway)
            {
                _runawayVentTimer -= dt;
                if (_runawayVentTimer <= 0f)
                {
                    _runawayVentTimer = 0.11f;
                    EmitRunawayVentBurst();
                }

                // Violent casing rattle during runaway countdown.
                if (warheadCasingTransform != null)
                {
                    float j = Mathf.Sin(Time.time * 58f) * 3.8f;
                    warheadCasingTransform.localRotation = _casingBaseLocalRot * Quaternion.Euler(j * 0.65f, 0f, j);
                }

                RefreshLampVisual();
                return;
            }

            TickCasingSway(dt);
            RefreshLampVisual();
        }

        private void TickStateMachine(float dt)
        {
            float heatScale = feelConfig != null ? feelConfig.sector1PassiveHeatScale : (config != null ? config.sectorPassiveHeatScale : 0.72f);
            float dropTilt = feelConfig != null ? feelConfig.dropTiltTriggerDeg : (config != null ? config.dropTiltDeg : 32.0f);

            switch (_state)
            {
                case DollyState.Idle:
                case DollyState.Hauled:
                case DollyState.Cradled:
                    if (enablePassiveHeat)
                    {
                        float tierMult = _integrityTier == IntegrityTier.Tier2_Critical ? 1.25f
                            : _integrityTier == IntegrityTier.Tier1_Elevated ? 1.10f
                            : 1.0f;
                        float rate = GameConstants.BASE_PASSIVE_HEAT_RATE_PER_SEC
                            * heatScale
                            * tierMult
                            * _heatRateModifierMult;
                        ApplyHeatDelta(rate * dt);
                    }

                    if (_state == DollyState.Hauled && CurrentTiltDeg >= dropTilt)
                    {
                        TriggerDrop(transform.position);
                    }
                    break;

                case DollyState.Dropped:
                    _dropCooldownTimer = Mathf.Max(0f, _dropCooldownTimer - dt);
                    if (_dropCooldownTimer <= 0f && CurrentTiltDeg < GameConstants.DOLLY_MAX_TILT_DEG)
                    {
                        TransitionState(DollyState.Idle);
                    }
                    break;

                case DollyState.Runaway:
                    _runawayFuseTimer -= dt;
                    if (_runawayFuseTimer <= 0f)
                    {
                        _runawayFuseTimer = 0f;
                        TransitionState(DollyState.Detonated);
                        UpdateIntegrityTier();
                        OnBombDetonated?.Invoke();
                    }
                    break;
            }
        }

        private void TickRaycastSuspensionAndFriction(float dt)
        {
            if (body == null || config == null)
            {
                return;
            }

            Vector3[] mounts = config.wheelMountLocalPositions;
            float restLen = config.suspensionRestLengthM;
            float wheelR = config.wheelRadiusM;
            float maxRayLen = restLen + wheelR;

            int contacts = 0;
            Vector3 avgGroundNormal = Vector3.zero;
            Vector3 castDir = -transform.up;

            float fwdSpeed = Vector3.Dot(body.linearVelocity, transform.forward);
            _wheelSpinRad += (fwdSpeed / Mathf.Max(0.05f, wheelR)) * dt;

            for (int i = 0; i < mounts.Length; i++)
            {
                Vector3 mountWorld = transform.TransformPoint(mounts[i]);
                bool hitGround = TryRaycastIgnoreSelf(mountWorld, castDir, maxRayLen, out RaycastHit hit);

                float wheelDistFromMount = restLen;
                if (hitGround)
                {
                    contacts++;
                    avgGroundNormal += hit.normal;

                    float currentSpringLen = Mathf.Max(0f, hit.distance - wheelR);
                    float compression = Mathf.Clamp(restLen - currentSpringLen, 0f, restLen);
                    wheelDistFromMount = currentSpringLen;

                    // Detect sharp expansion-joint speed bumps & ramp drop-offs!
                    float prevComp = _prevWheelComp[i];
                    _prevWheelComp[i] = compression;
                    float compSpike = (compression - prevComp) / Mathf.Max(0.008f, dt);
                    if (compSpike > 1.35f && CurrentSpeedMps > 0.35f && _bumpCooldownTimer <= 0f)
                    {
                        float imp = Mathf.Clamp01((compSpike - 1.25f) / 3.8f);
                        TriggerBumpImpact(imp, hit.point, applyHeatPenalty: true);
                    }

                    Vector3 pointVel = body.GetPointVelocity(mountWorld);
                    float vertVel = Vector3.Dot(pointVel, hit.normal);
                    float springForce = (config.suspensionSpringK * compression) - (config.suspensionDamperC * vertVel);
                    springForce = Mathf.Clamp(springForce, 0f, config.maxSuspensionForceN);

                    body.AddForceAtPosition(hit.normal * springForce, mountWorld, ForceMode.Force);
                }

                if (casterPivots != null && i < casterPivots.Length && casterPivots[i] != null)
                {
                    Vector3 ptVel = body.GetPointVelocity(mountWorld);
                    Vector3 localPtVel = transform.InverseTransformDirection(ptVel);
                    float ptSpeedXZ = new Vector2(localPtVel.x, localPtVel.z).magnitude;
                    // 0.16 m/s deadzone + clamped angular turn rate prevents 180° caster-fork jitter at rest!
                    if (ptSpeedXZ > 0.16f)
                    {
                        float targetYaw = Mathf.Atan2(localPtVel.x, localPtVel.z) * Mathf.Rad2Deg;
                        _casterYawDeg[i] = Mathf.MoveTowardsAngle(_casterYawDeg[i], targetYaw, 320f * dt);
                    }

                    _casterSpinRad[i] += (ptSpeedXZ / Mathf.Max(0.05f, wheelR)) * dt;
                    casterPivots[i].localPosition = mounts[i] + Vector3.down * wheelDistFromMount;
                    casterPivots[i].localRotation = Quaternion.Euler(0f, _casterYawDeg[i], 0f);
                    if (wheelVisuals != null && i < wheelVisuals.Length && wheelVisuals[i] != null)
                    {
                        wheelVisuals[i].localRotation = Quaternion.Euler(_casterSpinRad[i] * Mathf.Rad2Deg, 0f, 90f);
                    }
                }
                else if (wheelVisuals != null && i < wheelVisuals.Length && wheelVisuals[i] != null)
                {
                    wheelVisuals[i].localPosition = mounts[i] + Vector3.down * wheelDistFromMount;
                    wheelVisuals[i].localRotation = Quaternion.Euler(_wheelSpinRad * Mathf.Rad2Deg, 0f, 90f);
                }
            }

            _groundContactCount = contacts;
            if (contacts == 0)
            {
                _isCasterSliding = false;
                _isSharpTurnStraining = false;
                return;
            }

            avgGroundNormal.Normalize();
            Vector3 planarGroundVel = Vector3.ProjectOnPlane(body.linearVelocity, avgGroundNormal);
            float planarSpeed = planarGroundVel.magnitude;
            Vector3 groundRight = Vector3.ProjectOnPlane(transform.right, avgGroundNormal).normalized;
            Vector3 groundFwd = Vector3.ProjectOnPlane(transform.forward, avgGroundNormal).normalized;
            float forwardSpeed = Vector3.Dot(planarGroundVel, groundFwd);
            float lateralSpeed = Vector3.Dot(planarGroundVel, groundRight);
            float contactFrac = contacts / 4.0f;
            int grips = ActiveGripCount;

            // TRUE 4-WHEEL SWIVEL-CASTER ISOTROPIC FRICTION (dense planted feel — zero ice skating!)
            float isoCoeff = feelConfig != null ? feelConfig.isotropicRollingFriction : 0.94f;
            float idleStopMult = feelConfig != null ? feelConfig.idleStopDampingMult : 2.6f;
            float rollCoeff = isoCoeff;
            if (grips == 0)
            {
                // Heavy steel cart plants firmly (~0.35-0.55m coast) when released instead of gliding forever!
                rollCoeff *= idleStopMult;
            }
            else if (_brakingInputActive)
            {
                rollCoeff *= Mathf.Lerp(1.65f, config.fourGripBrakeMult, (Mathf.Clamp(grips, 1, 4) - 1) / 3f) * (idleStopMult * 0.65f);
            }

            float puddleGrip = feelConfig != null ? feelConfig.puddleGripMult : 0.48f;
            float surfGripMult = IsOnWetSurface ? puddleGrip : 1.0f;
            _isSharpTurnStraining = Mathf.Abs(body.angularVelocity.y) >= config.sharpTurnStrainThreshold && planarSpeed > 0.35f;
            _isCasterSliding = (IsOnWetSurface && planarSpeed > 0.35f) || Mathf.Abs(lateralSpeed) >= config.lateralSlideThresholdMps;

            Vector3 isotropicDragForce = -planarGroundVel * (rollCoeff * surfGripMult * body.mass * contactFrac);
            body.AddForce(isotropicDragForce, ForceMode.Force);

            // Wet puddle / sharp-turn wheel spray + persistent wet skid/track decals after exiting puddles!
            float trackDur = feelConfig != null ? feelConfig.puddleTrackDurationSec : 10f;
            if (IsOnWetSurface)
            {
                _wetTrackRemainTimer = trackDur;
            }
            else if (_wetTrackRemainTimer > 0f)
            {
                _wetTrackRemainTimer = Mathf.Max(0f, _wetTrackRemainTimer - dt);
            }

            float trackSpacing = feelConfig != null ? feelConfig.puddleTrackSpacingM : 0.44f;
            if (_wetTrackRemainTimer > 0f && Mathf.Abs(forwardSpeed) > 0.25f &&
                Vector3.Distance(transform.position, _lastTrackPos) >= trackSpacing)
            {
                _lastTrackPos = transform.position;
                SpawnWetTrackDecals(Mathf.Clamp01(_wetTrackRemainTimer / Mathf.Max(1f, trackDur)));
            }

            if ((IsOnWetSurface && Mathf.Abs(forwardSpeed) > 0.35f) || _isCasterSliding)
            {
                _sprayTimer -= dt;
                if (_sprayTimer <= 0f)
                {
                    _sprayTimer = 0.08f;
                    EmitWheelSpray(IsOnWetSurface);
                }
            }
        }

        private void UpdateCasterVisualsFromVelocity(Vector3 worldVel, float dt, float wheelR)
        {
            if (casterPivots == null || wheelVisuals == null) return;
            Vector3 localVel = transform.InverseTransformDirection(worldVel);
            float spdXZ = new Vector2(localVel.x, localVel.z).magnitude;
            for (int i = 0; i < casterPivots.Length; i++)
            {
                if (casterPivots[i] == null) continue;
                if (spdXZ > 0.16f)
                {
                    float targetYaw = Mathf.Atan2(localVel.x, localVel.z) * Mathf.Rad2Deg;
                    _casterYawDeg[i] = Mathf.MoveTowardsAngle(_casterYawDeg[i], targetYaw, 320f * dt);
                }

                _casterSpinRad[i] += (spdXZ / Mathf.Max(0.05f, wheelR)) * dt;
                casterPivots[i].localRotation = Quaternion.Euler(0f, _casterYawDeg[i], 0f);
                if (i < wheelVisuals.Length && wheelVisuals[i] != null)
                {
                    wheelVisuals[i].localRotation = Quaternion.Euler(_casterSpinRad[i] * Mathf.Rad2Deg, 0f, 90f);
                }
            }
        }

        private void SpawnWetTrackDecals(float alpha01)
        {
            if (_wetTrackMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                _wetTrackMat = new Material(sh);
                _wetTrackMat.SetFloat("_Surface", 1f);
                _wetTrackMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _wetTrackMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _wetTrackMat.SetInt("_ZWrite", 0);
                _wetTrackMat.renderQueue = 2990;
                Color c = new Color(0.05f, 0.08f, 0.09f, 0.42f);
                _wetTrackMat.color = c;
                if (_wetTrackMat.HasProperty("_BaseColor")) _wetTrackMat.SetColor("_BaseColor", c);
            }

            float[] sideXs = { -0.48f, +0.48f };
            for (int i = 0; i < sideXs.Length; i++)
            {
                Vector3 pos = transform.TransformPoint(new Vector3(sideXs[i], 0.0f, -0.78f));
                pos.y = 0.014f;
                GameObject track = GameObject.CreatePrimitive(PrimitiveType.Cube);
                track.name = "WetWheelTrack";
                Collider col = track.GetComponent<Collider>();
                if (col != null) Destroy(col);
                track.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
                track.transform.localScale = new Vector3(0.11f, 0.006f, 0.34f);
                Renderer r = track.GetComponent<Renderer>();
                r.sharedMaterial = _wetTrackMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Destroy(track, 6.5f + alpha01 * 2.5f);
            }
        }

        private void TickHandleSprings(float dt)
        {
            _lastMaxHandleForceN = 0f;

            if (handles == null || config == null ||
                _state == DollyState.Cradled || _state == DollyState.Disarmed || _state == DollyState.Detonated)
            {
                _currentStrain01 = 0f;
                _handbrakeActive = false;
                _smoothedDriveForce = Vector3.zero;
                _driveForceVel = Vector3.zero;
                UpdateHandbrakeAudio(false, 0f);
                return;
            }

            int gripCount = ActiveGripCount;
            float rampSec = feelConfig != null ? Mathf.Max(0.06f, feelConfig.forceRampSec) : 0.16f;

            if (gripCount <= 0)
            {
                _currentStrain01 = 0f;
                _handbrakeActive = false;
                _smoothedDriveForce = Vector3.SmoothDamp(_smoothedDriveForce, Vector3.zero, ref _driveForceVel, rampSec, Mathf.Infinity, dt);
                UpdateHandbrakeAudio(false, 0f);
                return;
            }

            // Aggregate handbrake, fine Q/R pivot, and per-handle AddForceAtPosition intents!
            bool anyHandbrake = false;
            float sumRotInput = 0f;
            int rotCount = 0;
            for (int i = 0; i < handles.Length; i++)
            {
                DollyHandleAnchor h = handles[i];
                if (h == null || !h.IsOccupied) continue;
                if (_crewIntents.TryGetValue(h.OccupantId, out CrewDriveIntent intent))
                {
                    if (intent.HandbrakeHeld) anyHandbrake = true;
                    if (Mathf.Abs(intent.RotateInput) > 0.01f)
                    {
                        sumRotInput += intent.RotateInput;
                        rotCount++;
                    }
                }
            }

            _handbrakeActive = anyHandbrake;
            Vector3 planarVel = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
            float planarSpeed = planarVel.magnitude;

            // Emergency Cart Handbrake (Shift/Space while gripping): strong 11.0 m/s^2 clamp, slight nose pitch, screech & heat!
            if (_handbrakeActive)
            {
                float clampRate = feelConfig != null ? feelConfig.handbrakeClampRate : 11.0f;
                Vector3 clampedVel = Vector3.MoveTowards(planarVel, Vector3.zero, clampRate * dt);
                body.linearVelocity = new Vector3(clampedVel.x, body.linearVelocity.y, clampedVel.z);
                body.angularVelocity = Vector3.Lerp(body.angularVelocity, Vector3.zero, dt * 9f);
                _smoothedDriveForce = Vector3.SmoothDamp(_smoothedDriveForce, Vector3.zero, ref _driveForceVel, 0.08f, Mathf.Infinity, dt);

                float heatMinSpd = feelConfig != null ? feelConfig.handbrakeMinSpeedForHeat : 1.0f;
                if (planarSpeed >= heatMinSpd)
                {
                    float hRate = feelConfig != null ? feelConfig.handbrakeHeatPerSec : 4.5f;
                    ApplyHeatDelta(hRate * dt);
                    body.AddTorque(transform.right * (planarSpeed * 260f), ForceMode.Force);
                    _impactFlare01 = Mathf.Max(_impactFlare01, 0.35f);
                }

                UpdateHandbrakeAudio(true, planarSpeed);
                _currentStrain01 = 0.65f;
                return;
            }

            UpdateHandbrakeAudio(false, 0f);

            // Omnidirectional 6-DOF Force-at-Grip physics (1..4 hands) — forward, back, diagonal, AND lateral crab!
            float maxAccel = gripCount switch
            {
                4 => feelConfig != null ? feelConfig.maxAccel4Hand : 4.25f,
                3 => feelConfig != null ? feelConfig.maxAccel3Hand : 3.65f,
                2 => feelConfig != null ? feelConfig.maxAccel2Hand : 3.05f,
                _ => feelConfig != null ? feelConfig.maxAccel1Hand : 2.40f
            };
            float maxSpeed = feelConfig != null ? gripCount switch
            {
                4 => feelConfig.maxSpeed4Hand,
                3 => feelConfig.maxSpeed3Hand,
                2 => feelConfig.maxSpeed2Hand,
                _ => feelConfig.maxSpeed1Hand
            } : GetMaxHaulSpeedMps(gripCount);

            float maxTotalForceN = body.mass * maxAccel;
            float perHandCapN = maxTotalForceN / Mathf.Max(1f, gripCount);
            Vector3 combinedDesiredForce = Vector3.zero;
            float lateralComfort = feelConfig != null ? feelConfig.lateralCrabComfortMult : 0.85f;
            float totalMag = 0f;

            for (int i = 0; i < handles.Length; i++)
            {
                DollyHandleAnchor h = handles[i];
                if (h == null || !h.IsOccupied) continue;
                if (!_crewIntents.TryGetValue(h.OccupantId, out CrewDriveIntent intent)) continue;

                Vector3 moveWorld = intent.MoveDirWorld;
                float mag = Mathf.Clamp01(moveWorld.magnitude);
                totalMag = Mathf.Max(totalMag, mag);

                // Subtle comfort factor on pure lateral crabbing so sideways slides feel planted and controlled!
                float lateralRatio = Mathf.Abs(Vector3.Dot(moveWorld.normalized, transform.right));
                float effSpeed = maxSpeed * Mathf.Lerp(1.0f, lateralComfort, lateralRatio * lateralRatio);
                Vector3 desiredVel = mag > 0.04f ? moveWorld.normalized * (effSpeed * mag) : Vector3.zero;

                Vector3 anchorPos = h.CurrentAnchorWorldPosition;
                Vector3 ptVel = body.GetPointVelocity(anchorPos);
                ptVel.y = 0f;
                Vector3 velErr = desiredVel - ptVel;

                // Smoothly damped force applied AT THAT PLAYER'S HANDLE/RAIL ANCHOR (emergent spinning & drifting!).
                Vector3 handForce = Vector3.ClampMagnitude(velErr * (body.mass * 4.2f / Mathf.Max(1f, gripCount)), perHandCapN);
                // Use slight leverage blend (0.45 offset leverage when solo, 1.0 full emergent leverage when 2+ crew!).
                Vector3 applyPos = gripCount >= 2 ? anchorPos : Vector3.Lerp(body.worldCenterOfMass, anchorPos, 0.30f);
                applyPos.y = anchorPos.y; // preserves realistic push-height pitch & lateral roll!
                body.AddForceAtPosition(handForce, applyPos, ForceMode.Force);
                combinedDesiredForce += handForce;
            }

            _smoothedDriveForce = Vector3.SmoothDamp(_smoothedDriveForce, combinedDesiredForce, ref _driveForceVel, rampSec, maxTotalForceN * 8.0f, dt);
            _lastMaxHandleForceN = _smoothedDriveForce.magnitude;

            // Fine pivot torque via Q (CCW) / R (CW) while gripping so solo players pivot smoothly around tight bends!
            if (rotCount > 0)
            {
                float pivotNm = feelConfig != null ? feelConfig.rotateTorqueNm : 1450f;
                float avgRot = sumRotInput / rotCount;
                body.AddTorque(Vector3.up * (avgRot * pivotNm), ForceMode.Force);
            }

            float maxYawRad = (feelConfig != null ? feelConfig.maxTurnRateDegPerSec : 58f) * Mathf.Deg2Rad;
            if (Mathf.Abs(body.angularVelocity.y) > maxYawRad)
            {
                Vector3 av = body.angularVelocity;
                av.y = Mathf.Sign(av.y) * maxYawRad;
                body.angularVelocity = av;
            }

            // Compute normalized strain cleanly.
            float missingWeight = (4 - gripCount) / 3f;
            float forceNorm = Mathf.Clamp01(_lastMaxHandleForceN / Mathf.Max(1f, maxTotalForceN));
            float wetBoost = (IsOnWetSurface || _isSharpTurnStraining) ? 0.22f : 0f;
            _currentStrain01 = Mathf.Clamp01(missingWeight * 0.45f + forceNorm * 0.40f + wetBoost);

            // Soft omni speed cap (never snaps violently).
            if (maxSpeed > 0.01f && planarSpeed > maxSpeed * 1.04f)
            {
                Vector3 clamped = Vector3.Lerp(planarVel, planarVel.normalized * maxSpeed, Mathf.Clamp01(dt * 8f));
                body.linearVelocity = new Vector3(clamped.x, body.linearVelocity.y, clamped.z);
            }
        }

        private void UpdateHandbrakeAudio(bool braking, float speedMps)
        {
            if (_handbrakeSource == null) return;
            float targetVol = braking && speedMps > 0.35f ? Mathf.Clamp01(speedMps / 2.2f) * 0.65f : 0f;
            _handbrakeSource.volume = Mathf.Lerp(_handbrakeSource.volume, targetVol, Time.fixedDeltaTime * 10f);
            _handbrakeSource.pitch = Mathf.Lerp(0.88f, 1.38f, Mathf.Clamp01(speedMps / 3.5f));
        }

        private void TickWobblePitchAndSelfRighting(float dt)
        {
            if (body == null || config == null ||
                _state == DollyState.Cradled || _state == DollyState.Disarmed || _state == DollyState.Detonated)
            {
                return;
            }

            int gripCount = ActiveGripCount;
            GripScalingProfile profile = GetGripScalingProfile(gripCount);

            // Progressive anti-flip restoring damper (lets cart rock 18–25° dramatically without ever softlocking upside-down!).
            float upSpring = feelConfig != null ? feelConfig.uprightSpringNm : 2050f;
            float upDamp = feelConfig != null ? feelConfig.uprightDamperNm : 440f;
            Vector3 tiltAxis = Vector3.Cross(transform.up, Vector3.up);
            float tiltRad = Vector3.Angle(transform.up, Vector3.up) * Mathf.Deg2Rad;
            if (tiltRad > 0.001f)
            {
                // Progressive nonlinear boost past ~20 deg so even if dropped, the dolly self-rights cleanly!
                float progMult = tiltRad > 0.35f ? (1f + (tiltRad - 0.35f) * 3.2f) : 1f;
                float stabMult = _state == DollyState.Dropped ? 1.4f : profile.BalanceStabilityMult;
                Vector3 righting = tiltAxis.normalized * (tiltRad * upSpring * stabMult * progMult)
                    - (body.angularVelocity * upDamp * stabMult);
                righting.y = 0f;
                body.AddTorque(righting, ForceMode.Force);
            }

            // Heavy pitch-dip on hard stops & rear squat on acceleration.
            Vector3 localAccel = transform.InverseTransformDirection(_smoothedAccelWorld);
            float pitchTorque = Mathf.Clamp(-localAccel.z * config.pitchDipTorquePerMps2, -1600f, 1600f);
            float rollTorqueFromTurn = Mathf.Clamp(localAccel.x * config.pitchDipTorquePerMps2 * 0.7f, -1100f, 1100f);
            body.AddTorque(transform.right * pitchTorque + transform.forward * rollTorqueFromTurn, ForceMode.Force);

            // Fun jank: subtle rhythmic chassis wobble when hands are missing (gentler so 4-hand stays planted & silky!).
            if (gripCount > 0 && gripCount < 4)
            {
                float speed = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z).magnitude;
                if (speed > 0.10f)
                {
                    float missingFrac = (4 - gripCount) / 3.0f;
                    _wobblePhase += dt * (config.wobbleFrequencyHz * Mathf.PI * 2f) * (0.65f + speed * 0.20f);
                    float rollWobble = Mathf.Sin(_wobblePhase) * config.rhythmicWobbleTorqueNm * 0.48f * missingFrac;
                    float yawPull = (gripCount == 1 ? 0.55f : 0.22f) * Mathf.Cos(_wobblePhase * 0.65f)
                        * config.soloOffAxisPullTorqueNm * missingFrac;
                    body.AddTorque(transform.forward * rollWobble + Vector3.up * yawPull, ForceMode.Force);
                }
            }
        }

        private void TickCasingSway(float dt)
        {
            if (warheadCasingTransform == null || config == null || body == null)
            {
                return;
            }

            Vector3 localAccel = transform.InverseTransformDirection(_smoothedAccelWorld);
            Vector2 targetDeg = new Vector2(
                Mathf.Clamp(-localAccel.z * 1.1f, -config.casingSwayMaxDeg, config.casingSwayMaxDeg),
                Mathf.Clamp(localAccel.x * 1.6f, -config.casingSwayMaxDeg, config.casingSwayMaxDeg));

            Vector2 accel = (targetDeg - _casingSwayAngleDeg) * config.casingSwaySpringK
                - (_casingSwayVel * config.casingSwayDamperC);
            _casingSwayVel += accel * dt;
            _casingSwayAngleDeg += _casingSwayVel * dt;

            warheadCasingTransform.localRotation = _casingBaseLocalRot
                * Quaternion.Euler(_casingSwayAngleDeg.x, 0f, _casingSwayAngleDeg.y);

            // Heavy metallic clunk when the warhead swings hard inside its steel cradle.
            float swayMag = _casingSwayAngleDeg.magnitude;
            bool beyond = swayMag >= config.cradleClunkAngleDeg;
            if (beyond && !_wasBeyondClunkAngle && _clunkCooldownTimer <= 0f)
            {
                _clunkCooldownTimer = config.cradleClunkCooldownSec;
                PlayMetallicClunk(Mathf.Clamp01(swayMag / config.casingSwayMaxDeg) * 0.65f, 0.88f);
            }

            _wasBeyondClunkAngle = beyond;
        }

        private void TickRollingSqueakAndRattle(float dt)
        {
            float speed = CurrentSpeedMps;
            if (config != null)
            {
                float speedFrac = Mathf.Clamp01(speed / Mathf.Max(0.1f, config.fourGripMaxSpeedMps));
                float strainBoost = (_isCasterSliding || _isSharpTurnStraining || IsOnWetSurface) ? 0.22f : 0f;
                _wheelRattlePitch = Mathf.Lerp(config.wheelRattleBasePitch, config.wheelRattleMaxPitch, speedFrac) + strainBoost;

                if (wheelRattleSource != null)
                {
                    wheelRattleSource.pitch = _wheelRattlePitch;
                    float targetVol = _groundContactCount > 0 && speed > 0.06f
                        ? Mathf.Lerp(config.rumbleBaseVolume, config.rumbleMaxVolume, speedFrac) + strainBoost * 0.35f
                        : 0f;
                    wheelRattleSource.volume = Mathf.Lerp(wheelRattleSource.volume, Mathf.Clamp01(targetVol), dt * 8f);
                }
            }

            if (_state != DollyState.Hauled || speed < 0.28f)
            {
                _squeakTimer = squeakEmissionIntervalSec * 0.5f;
                return;
            }

            _squeakTimer -= dt;
            if (_squeakTimer <= 0f)
            {
                _squeakTimer = squeakEmissionIntervalSec;
                GripScalingProfile profile = CurrentGripProfile;
                float radius = 12.0f * profile.NoiseMult * _noiseMultOverride;
                AcousticBus.Emit(AcousticEventId.ACT_DOLLY_SQUEAK, transform.position, radius, 0, 0);
            }
        }

        private bool TryRaycastIgnoreSelf(Vector3 origin, Vector3 dir, float maxDist, out RaycastHit bestHit)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
            bestHit = default;
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.transform.IsChildOf(transform) || col.CompareTag("Player"))
                {
                    continue;
                }

                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    bestHit = hits[i];
                    found = true;
                }
            }

            return found;
        }

        private void OnCollisionEnter(Collision collision)
        {
            TryHandleWallScrapeCollision(collision);
        }

        private void OnCollisionStay(Collision collision)
        {
            TryHandleWallScrapeCollision(collision);
        }

        private void TryHandleWallScrapeCollision(Collision collision)
        {
            if (collision == null || collision.contactCount == 0 || collision.collider.CompareTag("Player"))
            {
                return;
            }

            ContactPoint contact = collision.GetContact(0);
            if (contact.normal.y > 0.65f)
            {
                return;
            }

            float minSpeed = config != null ? config.wallScrapeMinSpeedMps : GameConstants.DOLLY_WALL_SCRAPE_MIN_SPEED_MPS;
            float impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed >= minSpeed)
            {
                TriggerWallScrape(impactSpeed, contact.point);
            }
        }

        private void EnsureProceduralDevAudio()
        {
            if (wheelRattleSource == null)
            {
                wheelRattleSource = gameObject.AddComponent<AudioSource>();
                wheelRattleSource.loop = true;
                wheelRattleSource.playOnAwake = false;
                wheelRattleSource.spatialBlend = 0.85f;
                wheelRattleSource.minDistance = 1.5f;
                wheelRattleSource.maxDistance = 18f;
                wheelRattleSource.volume = 0f;
            }

            KlaxonAudioGroups.Route(wheelRattleSource, KlaxonAudioChannel.SFX);

            if (wheelRattleSource.clip == null)
            {
                // Minimal procedural low-frequency caster rumble placeholder (Greybox dev only).
                const int sr = 22050;
                int len = sr;
                float[] samples = new float[len];
                float lp = 0f;
                var rng = new System.Random(1337);
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp = Mathf.Lerp(lp, noise, 0.045f);
                    float hum = Mathf.Sin(t * Mathf.PI * 2f * 46f) * 0.25f + Mathf.Sin(t * Mathf.PI * 2f * 92f) * 0.12f;
                    samples[i] = Mathf.Clamp((lp * 1.3f + hum) * 0.45f, -1f, 1f);
                }

                _proceduralRumbleClip = AudioClip.Create("Greybox_CasterRumble", len, 1, sr, false);
                _proceduralRumbleClip.SetData(samples, 0);
                wheelRattleSource.clip = _proceduralRumbleClip;
                wheelRattleSource.Play();
            }

            if (clunkSource == null)
            {
                clunkSource = gameObject.AddComponent<AudioSource>();
                clunkSource.loop = false;
                clunkSource.playOnAwake = false;
                clunkSource.spatialBlend = 0.85f;
                clunkSource.minDistance = 1.5f;
                clunkSource.maxDistance = 20f;
            }

            KlaxonAudioGroups.Route(clunkSource, KlaxonAudioChannel.SFX);

            if (clunkSource.clip == null)
            {
                // Minimal procedural metallic cradle clunk placeholder (Greybox dev only).
                const int sr = 22050;
                int len = (int)(sr * 0.18f);
                float[] samples = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 28f);
                    float bodyTone = Mathf.Sin(t * Mathf.PI * 2f * 135f) * 0.6f + Mathf.Sin(t * Mathf.PI * 2f * 310f) * 0.35f;
                    samples[i] = Mathf.Clamp(bodyTone * env, -1f, 1f);
                }

                _proceduralClunkClip = AudioClip.Create("Greybox_CradleClunk", len, 1, sr, false);
                _proceduralClunkClip.SetData(samples, 0);
                clunkSource.clip = _proceduralClunkClip;
            }

            if (_stressAudioSource == null)
            {
                _stressAudioSource = gameObject.AddComponent<AudioSource>();
                _stressAudioSource.loop = false;
                _stressAudioSource.playOnAwake = false;
                _stressAudioSource.spatialBlend = 0.8f;
                _stressAudioSource.minDistance = 1.5f;
                _stressAudioSource.maxDistance = 24f;
            }

            KlaxonAudioGroups.Route(_stressAudioSource, KlaxonAudioChannel.SFX);

            const int ssr = 22050;
            var sRng = new System.Random(5512);

            // Layered metallic spring rattle
            int rLen = (int)(ssr * 0.36f);
            float[] rBuf = new float[rLen];
            for (int i = 0; i < rLen; i++)
            {
                float t = i / (float)ssr;
                float env = Mathf.Exp(-t * 9f);
                float twang = Mathf.Sin(t * Mathf.PI * 2f * (290f + 95f * Mathf.Sin(t * 78f)));
                float jitter = (float)(sRng.NextDouble() * 2.0 - 1.0) * 0.25f;
                rBuf[i] = Mathf.Clamp((twang * 0.55f + jitter) * env, -1f, 1f);
            }

            _proceduralSpringRattleClip = AudioClip.Create("Greybox_SpringRattle", rLen, 1, ssr, false);
            _proceduralSpringRattleClip.SetData(rBuf, 0);

            // Sharp rising Geiger / stress tick burst
            int gLen = (int)(ssr * 0.42f);
            float[] gBuf = new float[gLen];
            for (int c = 0; c < 11; c++)
            {
                int idx = (int)((c / 11f) * gLen * 0.88f + sRng.Next(0, 120));
                for (int k = 0; k < 28 && idx + k < gLen; k++)
                {
                    float e = Mathf.Exp(-k * 0.25f);
                    gBuf[idx + k] = Mathf.Clamp(Mathf.Sin(k * 1.9f) * e * 0.85f, -1f, 1f);
                }
            }

            _proceduralGeigerBurstClip = AudioClip.Create("Greybox_GeigerBurst", gLen, 1, ssr, false);
            _proceduralGeigerBurstClip.SetData(gBuf, 0);

            // Short metallic groan
            int mLen = (int)(ssr * 0.48f);
            float[] mBuf = new float[mLen];
            for (int i = 0; i < mLen; i++)
            {
                float t = i / (float)ssr;
                float env = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 5.2f);
                float f = Mathf.Lerp(118f, 68f, t / 0.48f);
                float sig = Mathf.Sin(t * Mathf.PI * 2f * f) * 0.55f + Mathf.Sin(t * Mathf.PI * 2f * (f * 1.49f)) * 0.3f;
                mBuf[i] = Mathf.Clamp(sig * env, -1f, 1f);
            }

            _proceduralGroanClip = AudioClip.Create("Greybox_MetalGroan", mLen, 1, ssr, false);
            _proceduralGroanClip.SetData(mBuf, 0);

            // Metallic brake screech loop for emergency cart handbrake
            if (_handbrakeSource == null)
            {
                _handbrakeSource = gameObject.AddComponent<AudioSource>();
                _handbrakeSource.loop = true;
                _handbrakeSource.playOnAwake = false;
                _handbrakeSource.spatialBlend = 0.8f;
                _handbrakeSource.minDistance = 1.5f;
                _handbrakeSource.maxDistance = 20f;
                _handbrakeSource.volume = 0f;
            }

            KlaxonAudioGroups.Route(_handbrakeSource, KlaxonAudioChannel.SFX);

            int hbLen = ssr;
            float[] hbBuf = new float[hbLen];
            for (int i = 0; i < hbLen; i++)
            {
                float t = i / (float)ssr;
                float n = (float)(sRng.NextDouble() * 2.0 - 1.0);
                float squeal = Mathf.Sin(t * Mathf.PI * 2f * 1340f) * 0.35f + Mathf.Sin(t * Mathf.PI * 2f * 1890f) * 0.2f;
                hbBuf[i] = Mathf.Clamp((squeal + n * 0.16f) * 0.55f, -1f, 1f);
            }

            _proceduralHandbrakeClip = AudioClip.Create("Greybox_HandbrakeScreech", hbLen, 1, ssr, false);
            _proceduralHandbrakeClip.SetData(hbBuf, 0);
            _handbrakeSource.clip = _proceduralHandbrakeClip;
            _handbrakeSource.Play();
        }

        private void PlayLayeredImpactAudio(float impulse01)
        {
            PlayMetallicClunk(Mathf.Lerp(0.55f, 1.0f, impulse01), Mathf.Lerp(0.92f, 0.58f, impulse01));
            if (_stressAudioSource != null)
            {
                if (_proceduralSpringRattleClip != null)
                {
                    _stressAudioSource.pitch = Mathf.Lerp(0.85f, 1.25f, impulse01);
                    _stressAudioSource.PlayOneShot(_proceduralSpringRattleClip, Mathf.Lerp(0.35f, 0.78f, impulse01));
                }

                if (_proceduralGeigerBurstClip != null)
                {
                    _stressAudioSource.pitch = Mathf.Lerp(0.95f, 1.45f, Mathf.Clamp01(_heatPct / 100f * 0.6f + impulse01 * 0.4f));
                    _stressAudioSource.PlayOneShot(_proceduralGeigerBurstClip, Mathf.Lerp(0.28f, 0.72f, impulse01));
                }

                if (impulse01 > 0.42f && _proceduralGroanClip != null)
                {
                    _stressAudioSource.pitch = Mathf.Lerp(1.05f, 0.78f, impulse01);
                    _stressAudioSource.PlayOneShot(_proceduralGroanClip, Mathf.Lerp(0.25f, 0.68f, impulse01));
                }
            }
        }

        private void PlayMetallicClunk(float volume, float pitch)
        {
            if (clunkSource != null && clunkSource.clip != null)
            {
                clunkSource.pitch = pitch;
                clunkSource.PlayOneShot(clunkSource.clip, Mathf.Clamp01(volume));
            }
        }

        private void EnsureSparkParticleSystem()
        {
            if (_scrapeSparkPs != null)
            {
                return;
            }

            GameObject go = new GameObject("ScrapeSparks");
            go.transform.SetParent(transform, false);
            _scrapeSparkPs = go.AddComponent<ParticleSystem>();
            var main = _scrapeSparkPs.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = 0.28f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            main.startSize = 0.055f;
            main.startColor = new Color(1.0f, 0.72f, 0.22f, 1.0f);
            main.gravityModifier = 1.4f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = _scrapeSparkPs.emission;
            emission.enabled = false;
            var shape = _scrapeSparkPs.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.06f;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (KlaxonVfxMaterials.ImpactSparks != null)
            {
                rend.sharedMaterial = KlaxonVfxMaterials.ImpactSparks;
            }
        }

        private void EnsureSprayParticleSystem()
        {
            if (_wheelSprayPs != null)
            {
                return;
            }

            GameObject go = new GameObject("WheelStrainSpray");
            go.transform.SetParent(transform, false);
            _wheelSprayPs = go.AddComponent<ParticleSystem>();
            var main = _wheelSprayPs.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = 0.35f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.1f);
            main.startSize = 0.09f;
            main.gravityModifier = 0.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = _wheelSprayPs.emission;
            emission.enabled = false;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (KlaxonVfxMaterials.WaterSpray != null)
            {
                rend.sharedMaterial = KlaxonVfxMaterials.WaterSpray;
            }
        }

        private void PlayScrapeSparks(Vector3 worldPos, int count = 14)
        {
            EnsureSparkParticleSystem();
            if (_scrapeSparkPs != null)
            {
                _scrapeSparkPs.transform.position = worldPos;
                _scrapeSparkPs.Emit(count);
            }
        }

        private void EmitWheelSpray(bool wet)
        {
            if (_wheelSprayPs == null || config == null)
            {
                return;
            }

            var main = _wheelSprayPs.main;
            main.startColor = wet
                ? new Color(0.38f, 0.72f, 0.88f, 0.7f)
                : new Color(0.75f, 0.72f, 0.64f, 0.45f);

            Vector3[] mounts = config.wheelMountLocalPositions;
            for (int i = 0; i < mounts.Length; i++)
            {
                _wheelSprayPs.transform.position = transform.TransformPoint(mounts[i] + Vector3.down * 0.25f);
                _wheelSprayPs.Emit(2);
            }
        }

        private void CheckRunawayThreshold()
        {
            if (_state == DollyState.Runaway || _state == DollyState.Detonated || _state == DollyState.Disarmed)
            {
                return;
            }

            if (_heatPct >= GameConstants.RUNAWAY_THRESHOLD_HEAT || _integrityHp <= 0f)
            {
                _lastFailureCause = _integrityHp <= 0f ? "STRUCTURAL CASING FAILURE" : "THERMAL RUNAWAY (100% HEAT)";
                _runawayFuseTimer = GameConstants.RUNAWAY_FUSE_SEC;
                TransitionState(DollyState.Runaway);
                UpdateIntegrityTier();
                OnBombRunaway?.Invoke();
            }
        }

        private void UpdateIntegrityTier()
        {
            IntegrityTier next;
            if (_state == DollyState.Detonated) next = IntegrityTier.Detonated;
            else if (_state == DollyState.Runaway) next = IntegrityTier.Runaway;
            else if (_heatPct >= GameConstants.INTEGRITY_TIER_2_MIN_HEAT || _integrityHp <= GameConstants.INTEGRITY_TIER_2_MAX_HP) next = IntegrityTier.Tier2_Critical;
            else if (_heatPct >= GameConstants.INTEGRITY_TIER_1_MIN_HEAT || _integrityHp <= GameConstants.INTEGRITY_TIER_1_MAX_HP) next = IntegrityTier.Tier1_Elevated;
            else next = IntegrityTier.Tier0_Nominal;

            if (next != _integrityTier)
            {
                if ((int)next > _lastRecordedTierIdx)
                {
                    _tierCrackFlickerTimer = 1.4f;
                }

                _lastRecordedTierIdx = (int)next;
                _integrityTier = next;
                OnIntegrityTierChanged?.Invoke(_integrityTier);
            }
        }

        private void TransitionState(DollyState next)
        {
            if (_state == next)
            {
                return;
            }

            _state = next;
            OnDollyStateChanged?.Invoke(_state);
        }

        private void RefreshLampVisual()
        {
            Color lampColor;
            float emissionIntensity = 1.8f;

            switch (_integrityTier)
            {
                case IntegrityTier.Tier0_Nominal:
                    lampColor = new Color(0.24f, 0.85f, 0.32f, 1f);
                    break;
                case IntegrityTier.Tier1_Elevated:
                    float amberPulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 6.0f);
                    lampColor = new Color(1.0f, 0.65f, 0.10f, 1f) * amberPulse;
                    break;
                case IntegrityTier.Tier2_Critical:
                    float redStrobe = Mathf.Sin(Time.time * 16.0f) > 0f ? 1.0f : 0.2f;
                    lampColor = new Color(1.0f, 0.16f, 0.12f, 1f) * redStrobe;
                    emissionIntensity = 3.0f;
                    break;
                case IntegrityTier.Runaway:
                    float runawayStrobe = Mathf.Sin(Time.time * 32.0f) > 0f ? 1.0f : 0.1f;
                    lampColor = new Color(1.0f, 0.08f, 0.08f, 1f) * runawayStrobe;
                    emissionIntensity = 5.0f;
                    break;
                case IntegrityTier.Detonated:
                    lampColor = new Color(0.15f, 0.15f, 0.15f, 1f);
                    emissionIntensity = 0f;
                    break;
                default:
                    lampColor = Color.green;
                    break;
            }

            if (statusLampRenderer != null)
            {
                if (_lampMpb == null) _lampMpb = new MaterialPropertyBlock();
                statusLampRenderer.GetPropertyBlock(_lampMpb);
                _lampMpb.SetColor(BaseColorId, lampColor);
                _lampMpb.SetColor(EmissionColorId, lampColor * emissionIntensity);
                statusLampRenderer.SetPropertyBlock(_lampMpb);
            }

            if (statusLampLight != null)
            {
                statusLampLight.color = lampColor;
                statusLampLight.intensity = _integrityTier == IntegrityTier.Detonated ? 0f : 0.95f * emissionIntensity * 0.5f;
            }
        }

        private bool IsValidHandleIndex(int idx) => handles != null && idx >= 0 && idx < handles.Length;

        private static int CountBits(int mask)
        {
            int count = 0;
            while (mask != 0)
            {
                count += mask & 1;
                mask >>= 1;
            }

            return count;
        }
    }
}
