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

        [Header("References")]
        [SerializeField] private Rigidbody body;
        [SerializeField] private DollyHandleAnchor[] handles = new DollyHandleAnchor[4];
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
        private AudioSource _stressAudioSource;
        private float _sprayTimer;
        private float _bumpCooldownTimer;
        private float[] _prevWheelComp = new float[4];
        private float _impactFlare01;
        private float _needleSnapDeg;
        private float _tierCrackFlickerTimer;
        private int _lastRecordedTierIdx;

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
        public float CoolantPulse01 => _coolantPulse01;
        public float ImpactFlare01 => _impactFlare01;
        public float NeedleSnapDeg => _needleSnapDeg;
        public float TierCrackFlickerTimer => _tierCrackFlickerTimer;
        public bool IsTransportLocked => _transportLocked;
        public string LastFailureCause => _lastFailureCause;
        public Rigidbody Body => body;
        public DollyHandleAnchor[] Handles => handles;
        public BombDollyConfigSO Config => config;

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
            BombDollyConfigSO cfg = config;
            switch (Mathf.Clamp(activeGrips, 0, 4))
            {
                case 4: return cfg != null ? cfg.fourGripMaxSpeedMps : 3.90f;
                case 3: return cfg != null ? cfg.threeGripMaxSpeedMps : 2.55f;
                case 2: return cfg != null ? cfg.twoGripMaxSpeedMps : 1.55f;
                case 1: return cfg != null ? cfg.soloMaxSpeedMps : 0.80f;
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
        }

        private void ConfigureRigidbody()
        {
            body.isKinematic = false;
            body.constraints = RigidbodyConstraints.None;
            body.mass = config != null ? config.massKg : 380f;
            body.linearDamping = config != null ? config.linearAirDamping : 0.14f;
            body.angularDamping = config != null ? config.angularAirDamping : 1.95f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.centerOfMass = config != null ? config.centerOfMassOffset : new Vector3(0f, -0.38f, 0f);
            body.useGravity = true;
            body.WakeUp();
        }

        public void SetConfig(BombDollyConfigSO dollyConfig)
        {
            config = dollyConfig;
            if (body != null)
            {
                ConfigureRigidbody();
            }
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

        public void TriggerWallScrape(float impactSpeedMps, Vector3 contactPoint)
        {
            if (_state == DollyState.Detonated || _state == DollyState.Disarmed || _scrapeCooldownTimer > 0f)
            {
                return;
            }

            float cooldown = config != null ? config.wallScrapeCooldownSec : GameConstants.DOLLY_WALL_SCRAPE_COOLDOWN_SEC;
            float dmg = config != null ? config.wallScrapeIntegrityDamage : GameConstants.SCRAPE_INTEGRITY_DAMAGE;
            float heatPenalty = config != null ? config.wallScrapeHeatPenalty : GameConstants.WALL_SCRAPE_HEAT_PENALTY;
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
            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_DROP, worldPos, 30.0f, 0, 0);
            OnDollyDropped?.Invoke(worldPos);
        }

        public void ResetDolly()
        {
            DetachAllHandles();
            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.position = _initialPosition;
                body.rotation = _initialRotation;
                transform.SetPositionAndRotation(_initialPosition, _initialRotation);
                body.WakeUp();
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

        private void FixedUpdate()
        {
            if (_transportLocked)
            {
                return;
            }

            float dt = Time.fixedDeltaTime;

            // Support live Play-mode config tuning immediately!
            if (config != null && body != null)
            {
                body.mass = config.massKg;
                body.linearDamping = config.linearAirDamping;
                body.angularDamping = config.angularAirDamping;
                body.centerOfMass = config.centerOfMassOffset;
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
            float heatScale = config != null ? config.sectorPassiveHeatScale : 0.85f;
            float dropTilt = config != null ? config.dropTiltDeg : GameConstants.DOLLY_DROP_TILT_DEG;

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

                if (wheelVisuals != null && i < wheelVisuals.Length && wheelVisuals[i] != null)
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
            Vector3 groundFwd = Vector3.ProjectOnPlane(transform.forward, avgGroundNormal).normalized;
            Vector3 groundRight = Vector3.ProjectOnPlane(transform.right, avgGroundNormal).normalized;

            float forwardSpeed = Vector3.Dot(body.linearVelocity, groundFwd);
            float lateralSpeed = Vector3.Dot(body.linearVelocity, groundRight);
            float contactFrac = contacts / 4.0f;
            int grips = ActiveGripCount;

            // Directional rolling friction: heavy coast/slide on release, crisp braking with 4 hands.
            float rollCoeff = config.rollingFrictionCoeff;
            if (grips == 0)
            {
                rollCoeff *= config.brakeSlideFactor;
            }
            else if (_brakingInputActive && grips >= 4)
            {
                rollCoeff *= config.fourGripBrakeMult;
            }
            else if (_brakingInputActive)
            {
                rollCoeff *= Mathf.Lerp(0.85f, config.fourGripBrakeMult, (grips - 1) / 3f);
            }

            Vector3 rollingForce = -groundFwd * (forwardSpeed * rollCoeff * body.mass * contactFrac);

            // Grippy lateral friction breaking into hilarious caster slide on sharp turns or wet puddles.
            bool fastLateral = Mathf.Abs(lateralSpeed) >= config.lateralSlideThresholdMps;
            _isSharpTurnStraining = Mathf.Abs(body.angularVelocity.y) >= config.sharpTurnStrainThreshold && Mathf.Abs(forwardSpeed) > 0.35f;
            _isCasterSliding = fastLateral || (IsOnWetSurface && Mathf.Abs(lateralSpeed) > 0.30f);

            float latMult = LateralFrictionMultiplier * (_isCasterSliding ? config.lateralSlideGripMult : 1.0f);
            Vector3 lateralForce = -groundRight * (lateralSpeed * config.lateralGripCoeff * latMult * body.mass * contactFrac);

            body.AddForce(rollingForce + lateralForce, ForceMode.Force);

            // Wet puddle / sharp-turn wheel spray feedback.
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

        private void TickHandleSprings(float dt)
        {
            _lastMaxHandleForceN = 0f;

            if (handles == null || config == null ||
                _state == DollyState.Cradled || _state == DollyState.Disarmed || _state == DollyState.Detonated)
            {
                _currentStrain01 = 0f;
                return;
            }

            int gripCount = ActiveGripCount;
            if (gripCount <= 0)
            {
                _currentStrain01 = 0f;
                return;
            }

            float forceMult = GetForceMultiplier(gripCount);

            for (int i = 0; i < handles.Length; i++)
            {
                DollyHandleAnchor handle = handles[i];
                if (handle == null || !handle.IsOccupied)
                {
                    continue;
                }

                Vector3 anchorPos = handle.CurrentAnchorWorldPosition;
                Vector3 targetPos = handle.GetCurrentTargetWorldPosition();
                Vector3 error = targetPos - anchorPos;
                error.y *= 0.10f;

                if (error.magnitude > config.handleBreakDistM)
                {
                    DetachHandle(i);
                    continue;
                }

                Vector3 relVel = body.GetPointVelocity(anchorPos);
                relVel.y = 0f;

                Vector3 pdForce = (error * config.handleSpringK) - (relVel * config.handleDamperC);
                pdForce = Vector3.ClampMagnitude(pdForce, config.handleMaxForceN) * forceMult;

                float mag = pdForce.magnitude;
                if (mag > _lastMaxHandleForceN)
                {
                    _lastMaxHandleForceN = mag;
                }

                body.AddForceAtPosition(pdForce, anchorPos, ForceMode.Force);
            }

            // Compute normalized strain (high when solo pulling hard, low when 4-hand cruising).
            float missingWeight = (4 - gripCount) / 3f;
            float forceNorm = Mathf.Clamp01(_lastMaxHandleForceN / Mathf.Max(1f, config.handleMaxForceN * forceMult));
            float wetBoost = (IsOnWetSurface || _isSharpTurnStraining) ? 0.25f : 0f;
            _currentStrain01 = Mathf.Clamp01(missingWeight * 0.55f + forceNorm * 0.45f + wetBoost);

            // Soft speed cap.
            Vector3 planarVel = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
            float planarSpeed = planarVel.magnitude;
            float maxSpeed = GetMaxHaulSpeedMps(gripCount);
            if (maxSpeed > 0.01f && planarSpeed > maxSpeed)
            {
                Vector3 clamped = planarVel.normalized * maxSpeed;
                body.linearVelocity = new Vector3(clamped.x, body.linearVelocity.y, clamped.z);
            }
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

            // Soft self-righting stabilization (dramatic tip without permanent flip).
            Vector3 tiltAxis = Vector3.Cross(transform.up, Vector3.up);
            float tiltRad = Vector3.Angle(transform.up, Vector3.up) * Mathf.Deg2Rad;
            if (tiltRad > 0.001f && _state != DollyState.Dropped)
            {
                Vector3 righting = tiltAxis.normalized * (tiltRad * config.uprightSpringNm * profile.BalanceStabilityMult)
                    - (body.angularVelocity * config.uprightDamperNm * profile.BalanceStabilityMult);
                righting.y = 0f;
                body.AddTorque(righting, ForceMode.Force);
            }

            // Heavy pitch-dip on hard stops & rear squat on acceleration.
            Vector3 localAccel = transform.InverseTransformDirection(_smoothedAccelWorld);
            float pitchTorque = Mathf.Clamp(-localAccel.z * config.pitchDipTorquePerMps2, -1600f, 1600f);
            float rollTorqueFromTurn = Mathf.Clamp(localAccel.x * config.pitchDipTorquePerMps2 * 0.7f, -1100f, 1100f);
            body.AddTorque(transform.right * pitchTorque + transform.forward * rollTorqueFromTurn, ForceMode.Force);

            // Fun jank: off-axis pull + rhythmic chassis wobble when hands are missing.
            if (gripCount > 0 && gripCount < 4)
            {
                float speed = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z).magnitude;
                if (speed > 0.06f)
                {
                    float missingFrac = (4 - gripCount) / 3.0f;
                    _wobblePhase += dt * (config.wobbleFrequencyHz * Mathf.PI * 2f) * (0.72f + speed * 0.25f);
                    float rollWobble = Mathf.Sin(_wobblePhase) * config.rhythmicWobbleTorqueNm * missingFrac;
                    float yawPull = (gripCount == 1 ? 1.0f : 0.45f) * Mathf.Cos(_wobblePhase * 0.65f)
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
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            if (shader != null)
            {
                rend.material = new Material(shader) { color = new Color(1.0f, 0.78f, 0.28f, 1.0f) };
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
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            if (shader != null)
            {
                rend.material = new Material(shader) { color = new Color(0.62f, 0.76f, 0.82f, 0.65f) };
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
