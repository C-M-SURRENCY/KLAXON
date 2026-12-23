using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Input;
using Klaxon.Items;
using Klaxon.Settings;
using UnityEngine;

namespace Klaxon.Player
{
    public enum PlayerGripState
    {
        Free,
        GrippingHandle,
        ClearingBumper
    }

    /// <summary>
    /// Overhauled first-person EOD-suit controller built for dark claustrophobic tunnel hauling &amp; cinematic runaways:
    /// - Empty-handed spawn (zero starting canteen) with Lethal Company-style 4-slot hand inventory (1–4 + scroll, E pickup, LMB use, G drop)
    /// - Helmet-mounted EOD flashlight (F toggle) casting real dynamic shadows with subtle head-turn lag
    /// - Weighty responsive movement (snappy accel/braking), surface-matched footsteps (concrete / puddle / steel truck bed)
    /// - Crisp Jump (0.12s coyote &amp; buffer, heavier descent gravity, landing dip + boot thud, locked while gripping dolly)
    /// - Sprint juice (+7° dynamic FOV boost layered over SettingsManager FOV, strafe roll, head-bob, heavy breathing when low stamina)
    /// - Seamless Handle Grip coupling (Free -> GrippingHandle -> ClearingBumper) with IgnoreCollision &amp; overlap-safe release.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class GreyboxPlayerController : MonoBehaviour
    {
        private const ulong LocalPlayerId = 1;

        [Header("Configuration")]
        [SerializeField] private PhysicsFeelConfigSO feelConfig;

        [Header("References")]
        [SerializeField] private KlaxonInputReader inputReader;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private Transform handTarget;
        [SerializeField] private BombDollyController bombDolly;
        [SerializeField] private SimulatedHandAnchor simulatedHands;
        [SerializeField] private CanteenItem canteen;
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private GreyboxPlayerArms playerArms;
        [SerializeField] private CharacterAppearanceApplier mirrorBodyApplier;
        [SerializeField] private CharacterCustomizationCatalogSO customizationCatalog;

        [Header("Movement & Heavy EOD Jump")]
        [SerializeField] private float walkSpeedMps = 3.9f;
        [SerializeField] private float sprintSpeedMps = 6.8f;
        [SerializeField] private float groundAccelMps2 = 28f;
        [SerializeField] private float groundDecelMps2 = 24f;
        [SerializeField] private float airAccelMps2 = 9.5f;
        [SerializeField] private float mouseSensitivity = 0.14f;
        [SerializeField] private float interactRangeM = 3.4f;
        [SerializeField] private float gravity = -21.5f;
        [SerializeField] private float fallGravityMult = 1.42f;
        [SerializeField] private float jumpHeightM = 1.12f;
        [SerializeField] private float coyoteTimeSec = 0.12f;
        [SerializeField] private float jumpBufferSec = 0.12f;
        [SerializeField] private float landingDipMaxM = 0.13f;

        [Header("Camera Juice & Flashlight")]
        [SerializeField] private float sprintFovBoostDeg = 7.0f;
        [SerializeField] private float strafeRollDeg = 0.45f;
        [SerializeField] private bool startFlashlightOn = false; // Buyable SovietFlashlight (45₽) required!

        private CharacterController _controller;
        private PlayerContext _context;
        private float _pitchDeg;
        private float _verticalVelocity;
        private Vector3 _planarVelocity;
        private float _footstepTimer;
        private float _walkBobPhase;
        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private bool _wasGrounded;
        private float _landingDipM;
        private float _landingDipVel;
        private float _stamina01 = 1.0f;
        private bool _isSprinting;
        private float _currentSprintFovOffset;
        private string _currentSurface = "concrete";

        private AudioSource _sfxSource;
        private AudioSource _breathSource;
        private AudioClip _stepConcreteClip;
        private AudioClip _stepPuddleClip;
        private AudioClip _stepMetalClip;
        private AudioClip _landingThudClip;
        private AudioClip _flashlightClickClip;
        private AudioClip _breathLoopClip;

        private Light _helmetFlashlight;
        private Transform _flashlightPivot;
        private ParticleSystem _dustMotesPs;
        private bool _flashlightOn;
        private float _flashlightBaseIntensity = 33.0f;
        private float _vodkaBuffTimer;
        private float _lastDollySpeedMps;
        private bool _handbrakeActiveNow;
        private float _pivotInputNow;
        public bool HasOwnedFlashlight => inventory != null && inventory.FindOwnedFlashlight() != null;
        public float FlashlightBattery01
        {
            get
            {
                SovietFlashlightItem f = inventory != null ? inventory.FindOwnedFlashlight() : null;
                return f != null ? f.Battery01 : 0f;
            }
        }
        public void ApplyVodkaMoraleBuff(float durSec = 15.0f)
        {
            _vodkaBuffTimer = Mathf.Max(_vodkaBuffTimer, durSec);
            _stamina01 = Mathf.Min(1f, _stamina01 + 0.35f);
            Debug.Log("[KLAXON Vodka] Morale tonic active! +15% sprint stamina & steadier hands for 15s.");
        }
        private float _hunterFlicker01;
        private float _flickerTimer;
        private float _flickerMult = 1f;
        private Quaternion _flashlightLagRot = Quaternion.identity;
        private SecondOrderDynamicsVec3 _flashlightFwdDyn;
        private bool _flashlightDynInit;
        private TraumaCamera _traumaCamera;
        private float _visualHitStopTimer;
        private SecondOrderDynamicsFloat _fovPunchDyn;
        private InputBuffer _interactBuffer;
        private InputBuffer _handbrakeBuffer;

        // Crouch, knockback impulse, Alt free-look & charged throwing
        private bool _isCrouching;
        private float _currentHeight = 1.85f;
        private float _standEyeY = 1.16f;
        private bool _isDancingJig;
        private float _jigBeatPhase01;

        public void SetDancingJigState(bool dancing, float beatPhase01)
        {
            _isDancingJig = dancing;
            _jigBeatPhase01 = beatPhase01;
        }
        private Vector3 _impulseVelocity;
        private bool _isFreeLooking;
        private float _freeLookYawOffsetDeg;
        private bool _isChargingThrow;
        private float _throwChargeSec;
        private float _steamHaze01;
        private float _co2BlindTimer;
        private float _playerHp = 100f;
        private float _maxPlayerHp = 100f;
        private float _timeSinceLastDamage = 99f;
        private float _damageFlash01;
        private float _hitStopTimer;
        private bool _isDead;
        private bool _isSeatedRide;
        private float _seatBaseYawDeg;
        private float _seatYawOffsetDeg;
        private float _seatVibrationAmp;

        public event System.Action OnPlayerDied;
        public CharacterAppearanceApplier MirrorBodyApplier => mirrorBodyApplier;
        public bool IsSeatedRide => _isSeatedRide;
        public float PlayerHp => _playerHp;
        public float MaxPlayerHp => _maxPlayerHp;
        public bool IsDead => _isDead;
        public float DamageFlash01 => _damageFlash01;

        private bool _cursorUnlockedByUi;
        private bool _cursorUnlockedByUser;
        private int _lastUiCloseFrame = -1;

        // Dedicated Handle Grip Coupling FSM
        private PlayerGripState _gripState = PlayerGripState.Free;
        private int _heldHandleIndex = -1;
        private Vector3 _heldBarLocalCenter;
        private Vector3 _heldBarLocalAxis = Vector3.right;
        private Vector3 _heldOutwardLocalNormal = Vector3.back;
        private float _heldHandHalfSpread = 0.24f;
        private float _gripLateralOffsetM;
        private float _clearTimer;

        // Camera sway, strain drop & impact shake
        private float _shakeTimer;
        private float _shakeDuration;
        private float _shakeIntensity;
        private float _punchPitchDeg;
        private float _punchRollDeg;
        private float _strainBobPhase;
        private float _smoothedCamDropM;
        private float _smoothedCamRollDeg;
        private float _lastYawDeltaDeg;
        private Vector3 _cameraBaseLocalPos = new Vector3(0f, 1.16f, 0f);

        private IInteractable _hoveredInteractable;
        private DollyHandleBar _hoveredHandleBar;
        private WorldItemPickup _hoveredPickup;
        private Vector3 _hoveredHitWorldPoint;
        private IInteractable _activeHoldInteractable;
        private bool _externalMovementLocked;
        private bool _externalCameraOverride;

        public string CurrentPrompt { get; private set; } = string.Empty;
        public PlayerGripState GripState => _gripState;
        public int HeldHandleIndex => _heldHandleIndex;
        public bool IsHoldingHandle => _gripState == PlayerGripState.GrippingHandle && _heldHandleIndex >= 0;
        public bool IsGrounded => _controller != null && _controller.isGrounded;
        public bool IsSprinting => _isSprinting;
        public bool IsFlashlightOn => _flashlightOn;
        public bool IsCrouching => _isCrouching;
        public bool IsFreeLooking => _isFreeLooking;
        public float VisorSteamHaze01 => _steamHaze01;
        public float ThrowCharge01 => feelConfig != null ? Mathf.Clamp01(_throwChargeSec / Mathf.Max(0.1f, feelConfig.throwChargeTimeSec)) : Mathf.Clamp01(_throwChargeSec / 1.05f);
        public bool IsExternalMovementLocked => _externalMovementLocked;
        public string CurrentSurface => _currentSurface;
        public float Stamina01 => _stamina01;
        public float HoldProgressNormalized { get; private set; }
        public CanteenItem Canteen => canteen;
        public PlayerInventory Inventory => inventory;
        public BombDollyController BombDolly => bombDolly;
        public KlaxonInputReader InputReader => inputReader;
        public Camera PlayerCamera => playerCamera;
        public IInteractable HoveredInteractable => _hoveredInteractable;
        public DollyHandleBar HoveredHandleBar => _hoveredHandleBar;
        public Vector3 HoveredHitWorldPoint => _hoveredHitWorldPoint;
        public GreyboxPlayerArms PlayerArms => playerArms;

        public void TriggerVisualHitStop(float durationSec = 0.060f, float fovPunchDeg = -3.0f)
        {
            _visualHitStopTimer = Mathf.Max(_visualHitStopTimer, Mathf.Clamp(durationSec, 0.035f, 0.095f));
            _fovPunchDyn.AddImpulse(fovPunchDeg * 24f);
        }

        public void TriggerFlashlightFlickOnce()
        {
            if (_helmetFlashlight == null || !_flashlightOn) return;
            _flickerMult = 0.12f;
            _flickerTimer = 0.14f;
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (inputReader == null) inputReader = GetComponent<KlaxonInputReader>() ?? gameObject.AddComponent<KlaxonInputReader>();
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
            if (playerCamera != null)
            {
                _cameraBaseLocalPos = playerCamera.transform.localPosition;
                // Cull LocalPlayerBody (Layer 9) from FPS camera so player never clips inside own helmet,
                // while keeping PlayerFirstPersonArms (Layer 10) visible!
                playerCamera.cullingMask &= ~(1 << KlaxonLayers.LocalPlayerBody);
                _traumaCamera = playerCamera.GetComponent<TraumaCamera>() ?? playerCamera.gameObject.AddComponent<TraumaCamera>();
                _fovPunchDyn = new SecondOrderDynamicsFloat(6.2f, 0.72f, 0.4f, 0f);
                _flashlightFwdDyn = new SecondOrderDynamicsVec3(3.2f, 0.82f, 0f, playerCamera.transform.forward);
                _flashlightDynInit = true;
            }

            if (mirrorBodyApplier == null) mirrorBodyApplier = GetComponentInChildren<CharacterAppearanceApplier>(true);
            ApplyPersistedAppearance();

            if (handTarget == null && playerCamera != null)
            {
                GameObject ht = new GameObject("HandTarget");
                ht.transform.SetParent(playerCamera.transform, false);
                ht.transform.localPosition = new Vector3(0f, -0.22f, 1.0f);
                handTarget = ht.transform;
            }

            if (inventory == null) inventory = GetComponent<PlayerInventory>() ?? gameObject.AddComponent<PlayerInventory>();
            if (playerArms == null) playerArms = GetComponent<GreyboxPlayerArms>() ?? gameObject.AddComponent<GreyboxPlayerArms>();
            playerArms.SetCamera(playerCamera);

            inventory.OnActiveItemChanged += HandleActiveItemChanged;

            if (bombDolly != null)
            {
                bombDolly.OnImpactFeedback += HandleDollyImpactFeedback;
            }

            // Empty-handed spawn: zero starting canteen!
            _context = new PlayerContext(LocalPlayerId, gameObject, handTarget)
            {
                EquippedItem = null,
                HasTwoHandItem = false
            };

            EnsureHelmetFlashlight();
            EnsureProceduralPlayerAudio();
            if (inputReader != null && inputReader.ActiveAsset != null)
            {
                SettingsManager.Instance.RegisterInputActionAsset(inputReader.ActiveAsset);
            }

            SetCursorLock(true);
        }

        private void HandleActiveItemChanged(int slot, WorldItemPickup item)
        {
            if (_context != null)
            {
                _context.EquippedItem = item;
                _context.HasTwoHandItem = item != null && item.LocksDollyHandles;
            }

            playerArms?.SetHeldItemVisual(item != null ? item.Kind : WorldItemKind.None, item != null ? item.Charges : 0, true);

            // Auto-release dolly handles if picking up a 2-hand item (safety net).
            if (item != null && item.LocksDollyHandles && _gripState == PlayerGripState.GrippingHandle)
            {
                BeginReleaseAndClearBumper();
            }
        }

        public void SetFeelConfig(PhysicsFeelConfigSO cfg)
        {
            feelConfig = cfg;
        }

        public void AddImpulse(Vector3 worldImpulse)
        {
            _impulseVelocity += Vector3.ClampMagnitude(worldImpulse, 18f);
        }

        public void SetFlashlightFlicker(float intensity01)
        {
            _hunterFlicker01 = Mathf.Clamp01(intensity01);
        }

        public void SetMouseSensitivity(float sens)
        {
            mouseSensitivity = Mathf.Clamp(sens, 0.03f, 0.6f);
        }

        private void OnDestroy()
        {
            if (inventory != null) inventory.OnActiveItemChanged -= HandleActiveItemChanged;
            if (bombDolly != null)
            {
                bombDolly.OnImpactFeedback -= HandleDollyImpactFeedback;
                if (_gripState != PlayerGripState.Free && _controller != null)
                {
                    bombDolly.SetPlayerCollisionIgnored(_controller, false);
                }
            }

            if (_stepConcreteClip != null) Destroy(_stepConcreteClip);
            if (_stepPuddleClip != null) Destroy(_stepPuddleClip);
            if (_stepMetalClip != null) Destroy(_stepMetalClip);
            if (_landingThudClip != null) Destroy(_landingThudClip);
            if (_flashlightClickClip != null) Destroy(_flashlightClickClip);
            if (_breathLoopClip != null) Destroy(_breathLoopClip);
        }

        public void SetReferences(
            BombDollyController dolly,
            SimulatedHandAnchor simHands,
            CanteenItem canteenItem,
            Camera cam,
            KlaxonInputReader reader,
            GreyboxPlayerArms arms = null,
            PlayerInventory playerInv = null)
        {
            if (bombDolly != null) bombDolly.OnImpactFeedback -= HandleDollyImpactFeedback;
            bombDolly = dolly;
            if (bombDolly != null) bombDolly.OnImpactFeedback += HandleDollyImpactFeedback;

            simulatedHands = simHands;
            canteen = canteenItem;
            playerCamera = cam;
            if (playerCamera != null)
            {
                _cameraBaseLocalPos = playerCamera.transform.localPosition;
                // Cull LocalPlayerBody (Layer 9) from FPS camera so player never clips inside own helmet,
                // while keeping PlayerFirstPersonArms (Layer 10) visible!
                playerCamera.cullingMask &= ~(1 << KlaxonLayers.LocalPlayerBody);
                _traumaCamera = playerCamera.GetComponent<TraumaCamera>() ?? playerCamera.gameObject.AddComponent<TraumaCamera>();
                _fovPunchDyn = new SecondOrderDynamicsFloat(6.2f, 0.72f, 0.4f, 0f);
                _flashlightFwdDyn = new SecondOrderDynamicsVec3(3.2f, 0.82f, 0f, playerCamera.transform.forward);
                _flashlightDynInit = true;
            }

            if (mirrorBodyApplier == null) mirrorBodyApplier = GetComponentInChildren<CharacterAppearanceApplier>(true);
            ApplyPersistedAppearance();
            inputReader = reader;
            if (arms != null) playerArms = arms;
            if (playerInv != null) inventory = playerInv;
        }

        public void ToggleFlashlight()
        {
            SovietFlashlightItem owned = inventory != null ? inventory.FindOwnedFlashlight() : null;
            if (owned == null || !owned.HasPower)
            {
                _flashlightOn = false;
                if (_helmetFlashlight != null) _helmetFlashlight.enabled = false;
                if (_sfxSource != null && _flashlightClickClip != null)
                {
                    _sfxSource.pitch = 0.65f;
                    _sfxSource.PlayOneShot(_flashlightClickClip, 0.35f);
                }
                _ = startFlashlightOn;
                return;
            }

            _flashlightOn = !_flashlightOn;
            if (_helmetFlashlight != null) _helmetFlashlight.enabled = _flashlightOn;
            if (_sfxSource != null && _flashlightClickClip != null)
            {
                _sfxSource.pitch = _flashlightOn ? 1.08f : 0.86f;
                _sfxSource.PlayOneShot(_flashlightClickClip, 0.65f);
            }
        }

        public void SetCursorUnlockedByUi(bool unlocked)
        {
            _cursorUnlockedByUi = unlocked;
            if (!unlocked)
            {
                // Closing any modal UI (shop/mirror/debug) must always restore gameplay cursor lock
                // and swallow same-frame Escape so ToggleCursor cannot flip the cursor back unlocked.
                _cursorUnlockedByUser = false;
                _lastUiCloseFrame = Time.frameCount;
            }

            UpdateCursorState();
        }

        public void SetMirrorBody(CharacterAppearanceApplier applier, CharacterCustomizationCatalogSO catalog = null)
        {
            mirrorBodyApplier = applier;
            if (catalog != null) customizationCatalog = catalog;
            if (mirrorBodyApplier != null)
            {
                KlaxonLayers.SetLayerRecursive(mirrorBodyApplier.gameObject, KlaxonLayers.LocalPlayerBody);
            }

            ApplyPersistedAppearance();
        }

        public void ApplyPersistedAppearance()
        {
            CharacterAppearanceState st = AppearancePersistence.Load();
            ApplyAppearanceLive(st, customizationCatalog);
        }

        public void ApplyAppearanceLive(CharacterAppearanceState state, CharacterCustomizationCatalogSO catalog = null)
        {
            CharacterCustomizationCatalogSO cat = catalog != null ? catalog : customizationCatalog;
            if (mirrorBodyApplier != null)
            {
                mirrorBodyApplier.Apply(state, cat);
            }

            if (playerArms != null && cat != null)
            {
                playerArms.SetSleeveTint(cat.GetSuitColor(state.suitColorIndex));
            }
        }

        public void SetSeatedRideMode(bool seated, float seatBaseYawDeg = 0f, float vibrationAmp = 0.012f)
        {
            _isSeatedRide = seated;
            _seatBaseYawDeg = seatBaseYawDeg;
            _seatYawOffsetDeg = 0f;
            _seatVibrationAmp = vibrationAmp;
            _externalMovementLocked = seated;
            if (seated)
            {
                transform.rotation = Quaternion.Euler(0f, seatBaseYawDeg, 0f);
                _pitchDeg = 0f;
                if (playerCamera != null) playerCamera.transform.localPosition = new Vector3(0f, 1.18f, 0f);
            }
            else if (playerCamera != null)
            {
                playerCamera.transform.localPosition = _cameraBaseLocalPos;
            }

            if (mirrorBodyApplier != null)
            {
                mirrorBodyApplier.SetSeatedPose(seated);
            }
        }

        public void SetExternalMovementLock(bool locked)
        {
            _externalMovementLocked = locked;
            if (locked && _gripState != PlayerGripState.Free) BeginReleaseAndClearBumper();
        }

        public void SetExternalCameraOverride(bool active)
        {
            _externalCameraOverride = active;
            if (playerCamera != null) playerCamera.enabled = !active;
        }

        public void ApplyExternalShake(float intensity, float durationSec)
        {
            HandleDollyImpactFeedback(intensity, durationSec);
        }

        public void TeleportPlayer(Vector3 worldPos, float yawDeg)
        {
            if (_gripState != PlayerGripState.Free) BeginReleaseAndClearBumper();

            if (_controller != null)
            {
                bool prevEnabled = _controller.enabled;
                _controller.enabled = false;
                transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDeg, 0f));
                _controller.enabled = prevEnabled;
            }
            else
            {
                transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDeg, 0f));
            }

            _verticalVelocity = 0f;
            _planarVelocity = Vector3.zero;
            _pitchDeg = 0f;
            if (playerCamera != null)
            {
                playerCamera.transform.localPosition = _cameraBaseLocalPos;
                playerCamera.transform.localRotation = Quaternion.identity;
            }
        }

        public void ResetPlayerVisualAndLook()
        {
            _shakeTimer = 0f;
            _shakeIntensity = 0f;
            _punchPitchDeg = 0f;
            _punchRollDeg = 0f;
            _smoothedCamDropM = 0f;
            _smoothedCamRollDeg = 0f;
            _landingDipM = 0f;
            _landingDipVel = 0f;
            _stamina01 = 1f;
            _isSprinting = false;
            _currentSprintFovOffset = 0f;
            _externalMovementLocked = false;
            _isCrouching = false;
            _isFreeLooking = false;
            _freeLookYawOffsetDeg = 0f;
            _impulseVelocity = Vector3.zero;
            _isChargingThrow = false;
            _throwChargeSec = 0f;
            _hunterFlicker01 = 0f;
            _steamHaze01 = 0f;
            _co2BlindTimer = 0f;
            _playerHp = _maxPlayerHp;
            _timeSinceLastDamage = 99f;
            _damageFlash01 = 0f;
            _hitStopTimer = 0f;
            _visualHitStopTimer = 0f;
            _fovPunchDyn.Reset(0f);
            _traumaCamera?.ResetTrauma();
            _isDead = false;
            if (_breathSource != null) _breathSource.volume = 0f;
            SetExternalCameraOverride(false);
            inventory?.ClearAllAndResetWorldItems();
        }

        public void ApplyCo2VisorFog(float durationSec = 1.5f)
        {
            _co2BlindTimer = Mathf.Max(_co2BlindTimer, durationSec);
            _steamHaze01 = Mathf.Max(_steamHaze01, 0.85f);
        }

        public void TakeHunterDamage(float dmg, Vector3 knockbackImpulse, bool isInPursuit)
        {
            if (_isDead) return;
            _playerHp = Mathf.Max(0f, _playerHp - dmg);
            _timeSinceLastDamage = 0f;
            _damageFlash01 = 1.0f;
            // Local visual hit-stop + FOV punch ONLY — never freeze Time.timeScale globally over FishNet!
            TriggerVisualHitStop(0.068f, -3.4f);
            AddImpulse(knockbackImpulse);
            ApplyExternalShake(0.24f, 0.30f);
            TraumaCamera.AddTrauma(0.55f);
            _punchPitchDeg = Mathf.Clamp(_punchPitchDeg + 9f, -10f, 10f);
            _punchRollDeg = Mathf.Clamp(_punchRollDeg + (Random.value > 0.5f ? 1f : -1f) * 14f, -14f, 14f);

            if (_playerHp <= 0f)
            {
                _isDead = true;
                _externalMovementLocked = true;
                _damageFlash01 = 1.0f;
                if (IsHoldingHandle) BeginReleaseAndClearBumper();
                OnPlayerDied?.Invoke();
            }
        }

        private void HandleDollyImpactFeedback(float intensity, float durationSec)
        {
            _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
            _shakeDuration = Mathf.Max(0.06f, durationSec);
            _shakeTimer = _shakeDuration;

            // Crisp micro camera punch + pitch/roll jolt on handle holders (scaled by SettingsManager!).
            float mult = IsHoldingHandle ? 1.0f : 0.45f;
            _punchPitchDeg = Mathf.Clamp(_punchPitchDeg + intensity * 14f * mult, -7f, 7f);
            _punchRollDeg = Mathf.Clamp(_punchRollDeg + (Random.value > 0.5f ? 1f : -1f) * intensity * 16f * mult, -8f, 8f);
        }

        private void Update()
        {
            // Local visual hit-stop (never modifies global Time.timeScale!).
            if (_visualHitStopTimer > 0f)
            {
                _visualHitStopTimer = Mathf.Max(0f, _visualHitStopTimer - Time.unscaledDeltaTime);
            }
            playerArms?.SetVisualHitStopFrozen(_visualHitStopTimer > 0f);
            _interactBuffer.Tick(Time.deltaTime);
            _handbrakeBuffer.Tick(Time.deltaTime);
            _ = _hitStopTimer;

            if (_damageFlash01 > 0f && !_isDead)
            {
                _damageFlash01 = Mathf.Max(0f, _damageFlash01 - Time.unscaledDeltaTime * 2.2f);
            }

            if (_co2BlindTimer > 0f)
            {
                _co2BlindTimer -= Time.deltaTime;
                _steamHaze01 = Mathf.Max(_steamHaze01, Mathf.Clamp01(_co2BlindTimer / 0.8f) * 0.85f);
            }

            if (!_isDead)
            {
                _timeSinceLastDamage += Time.deltaTime;
                // Slow passive recovery ONLY after 12s safe out of damage back to 60 HP cap!
                if (_timeSinceLastDamage >= 12f && _playerHp < 60f)
                {
                    _playerHp = Mathf.Min(60f, _playerHp + Time.deltaTime * 4.0f);
                }
            }
            else if (playerCamera != null)
            {
                playerCamera.transform.localPosition = Vector3.Lerp(playerCamera.transform.localPosition, new Vector3(0f, 0.35f, 0f), Time.unscaledDeltaTime * 5f);
                playerCamera.transform.localRotation = Quaternion.Slerp(playerCamera.transform.localRotation, Quaternion.Euler(28f, 0f, -42f), Time.unscaledDeltaTime * 4f);
                return;
            }

            if (inputReader == null) return;

            if (inputReader.ToggleCursorPressedThisFrame && !_cursorUnlockedByUi && _lastUiCloseFrame != Time.frameCount)
            {
                _cursorUnlockedByUser = !_cursorUnlockedByUser;
                UpdateCursorState();
            }

            if (_gripState == PlayerGripState.GrippingHandle && bombDolly != null)
            {
                int currentHeld = bombDolly.FindHandleHeldBy(LocalPlayerId);
                if (currentHeld < 0) BeginReleaseAndClearBumper();
                else _heldHandleIndex = currentHeld;
            }

            bool lookActive = !_cursorUnlockedByUi && !_cursorUnlockedByUser && !_externalCameraOverride;
            if (lookActive) UpdateLook();
            else _lastYawDeltaDeg = 0f;

            // Helmet flashlight toggle (F) — always responsive even during truck arrival!
            if (inputReader.FlashlightPressedThisFrame && !_cursorUnlockedByUi && !_cursorUnlockedByUser)
            {
                ToggleFlashlight();
            }

            UpdateCameraFeel();
            UpdateFlashlightJuice();
            UpdateSteamCloudHaze();
            UpdateBreathingAudio();

            if (_externalMovementLocked)
            {
                CurrentPrompt = string.Empty;
                HoldProgressNormalized = 0f;
                return;
            }

            UpdateInventoryInput();
            UpdateMovementAndGripCoupling();
            UpdateInteractionAndItems();
        }

        private void UpdateFlashlightJuice()
        {
            if (_helmetFlashlight == null) return;
            SovietFlashlightItem owned = inventory != null ? inventory.FindOwnedFlashlight() : null;
            if (owned == null || !owned.HasPower)
            {
                _flashlightOn = false;
                _helmetFlashlight.enabled = false;
                if (_dustMotesPs != null && _dustMotesPs.isPlaying) _dustMotesPs.Stop();
                return;
            }

            if (!_flashlightOn)
            {
                _helmetFlashlight.enabled = false;
                if (_dustMotesPs != null && _dustMotesPs.isPlaying) _dustMotesPs.Stop();
                return;
            }

            owned.Consume(Time.deltaTime);
            float baseInt = feelConfig != null ? feelConfig.flashlightIntensity : _flashlightBaseIntensity;
            float effectiveBase = baseInt * owned.BrightnessMult;
            _helmetFlashlight.enabled = true;
            if (_dustMotesPs != null && !_dustMotesPs.isPlaying) _dustMotesPs.Play();

            // Second-Order Dynamics helmet look-lag (f=3.2, z=0.82) so turning feels strapped to heavy EOD gear!
            if (playerCamera != null && _flashlightPivot != null)
            {
                if (!_flashlightDynInit)
                {
                    _flashlightFwdDyn = new SecondOrderDynamicsVec3(3.2f, 0.82f, 0f, playerCamera.transform.forward);
                    _flashlightDynInit = true;
                }

                Vector3 smoothedFwd = _flashlightFwdDyn.Update(Time.deltaTime, playerCamera.transform.forward);
                if (smoothedFwd.sqrMagnitude > 0.001f)
                {
                    _flashlightLagRot = Quaternion.LookRotation(smoothedFwd.normalized, Vector3.up);
                    _flashlightPivot.rotation = _flashlightLagRot;
                }
            }

            if (_hunterFlicker01 > 0.02f)
            {
                _flickerTimer -= Time.deltaTime;
                if (_flickerTimer <= 0f)
                {
                    float r = Random.value;
                    if (r < _hunterFlicker01 * 0.35f)
                    {
                        _flickerMult = 0.08f;
                        _flickerTimer = Random.Range(0.05f, 0.14f);
                    }
                    else if (r < _hunterFlicker01 * 0.65f)
                    {
                        _flickerMult = Random.Range(0.35f, 0.72f);
                        _flickerTimer = Random.Range(0.04f, 0.10f);
                    }
                    else
                    {
                        _flickerMult = 1.0f;
                        _flickerTimer = Random.Range(0.14f, 0.45f);
                    }
                }
            }
            else
            {
                _flickerMult = 1.0f;
            }

            _helmetFlashlight.intensity = Mathf.Lerp(_helmetFlashlight.intensity, effectiveBase * _flickerMult, Time.deltaTime * 28f);
        }

        private void UpdateSteamCloudHaze()
        {
            bool insideSteam = false;
            SteamCloud[] clouds = FindObjectsByType<SteamCloud>();
            for (int i = 0; i < clouds.Length; i++)
            {
                if (clouds[i] != null && Vector3.Distance(transform.position + Vector3.up * 1.2f, clouds[i].transform.position) <= GameConstants.CANTEEN_STEAM_BLIND_RADIUS_M * 0.9f)
                {
                    insideSteam = true;
                    break;
                }
            }

            _steamHaze01 = Mathf.MoveTowards(_steamHaze01, insideSteam ? 0.68f : 0f, Time.deltaTime * (insideSteam ? 1.8f : 0.75f));
        }

        private void LateUpdate()
        {
            if (playerArms == null) return;

            BombDollyConfigSO cfg = bombDolly != null ? bombDolly.Config : null;
            if (IsHoldingHandle && bombDolly != null)
            {
                Vector3 centerW = bombDolly.transform.TransformPoint(_heldBarLocalCenter);
                Vector3 axisW = bombDolly.transform.TransformDirection(_heldBarLocalAxis).normalized;
                if (Vector3.Dot(axisW, transform.right) < 0f) axisW = -axisW;
                Vector3 leftHandW = centerW - axisW * _heldHandHalfSpread;
                Vector3 rightHandW = centerW + axisW * _heldHandHalfSpread;
                float curSpd = bombDolly.CurrentSpeedMps;
                float accelNorm = Mathf.Clamp((curSpd - _lastDollySpeedMps) / Mathf.Max(0.01f, Time.deltaTime), -2f, 2f);
                _lastDollySpeedMps = curSpd;
                bool oneHandLamp = _flashlightOn && HasOwnedFlashlight;
                playerArms.SetDollyGripTargets(true, leftHandW, rightHandW);
                playerArms.SetDollyArmJuice(accelNorm, _pivotInputNow, _handbrakeActiveNow, oneHandLamp, curSpd);
                playerArms.SetStrain(bombDolly.CurrentStrain01, cfg != null ? cfg.strainArmDropM : 0.045f);
            }
            else
            {
                _lastDollySpeedMps = 0f;
                playerArms.SetDollyGripTargets(false, Vector3.zero, Vector3.zero);
                playerArms.SetDollyArmJuice(0f, 0f, false, false, 0f);
                playerArms.SetStrain(0f, 0f);
            }

            // Apply already-solved Second-Order Dynamics flashlight orientation.
            if (_flashlightPivot != null && playerCamera != null)
            {
                _flashlightPivot.rotation = _flashlightLagRot;
            }

            // Drive live relaxed/alive EOD-7 mirror pose (crouch kneel, waddle, head look, idle fidgets, Kalinka jig!).
            if (mirrorBodyApplier != null && !_isSeatedRide)
            {
                float speedNorm = _planarVelocity.magnitude / Mathf.Max(0.1f, sprintSpeedMps);
                bool lookMirror = _cursorUnlockedByUi && _externalMovementLocked;
                mirrorBodyApplier.UpdateAlivePose(
                    Time.deltaTime,
                    Time.time,
                    _isCrouching,
                    speedNorm,
                    _pitchDeg * 0.65f,
                    _freeLookYawOffsetDeg,
                    _isDancingJig,
                    _jigBeatPhase01,
                    lookMirror);
            }
        }

        private void UpdateInventoryInput()
        {
            if (inventory == null || _cursorUnlockedByUi || _cursorUnlockedByUser) return;

            int hotKey = inputReader.HotbarSlotPressedThisFrame;
            if (hotKey >= 0) inventory.TrySelectSlot(hotKey);

            float scroll = inputReader.ScrollDeltaY;
            if (Mathf.Abs(scroll) > 0.1f) inventory.CycleSlot(scroll > 0f ? 1 : -1);

            // G tap = drop, hold G = charged throw!
            UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
            bool gHeld = kb != null && kb.gKey.isPressed;
            bool gDown = inputReader.DropItemPressedThisFrame || (kb != null && kb.gKey.wasPressedThisFrame);
            bool gUp = kb != null && kb.gKey.wasReleasedThisFrame;

            if (gDown && inventory.ActiveItem != null && _gripState == PlayerGripState.Free)
            {
                _isChargingThrow = true;
                _throwChargeSec = 0f;
            }

            if (_isChargingThrow)
            {
                if (gHeld && inventory.ActiveItem != null)
                {
                    float maxT = feelConfig != null ? feelConfig.throwChargeTimeSec : 1.05f;
                    _throwChargeSec = Mathf.Min(maxT, _throwChargeSec + Time.deltaTime);
                }

                if (gUp || !gHeld)
                {
                    float charge = ThrowCharge01;
                    float dropSpd = feelConfig != null ? feelConfig.dropForwardSpeedMps : 2.1f;
                    float minT = feelConfig != null ? feelConfig.throwMinSpeedMps : 4.2f;
                    float maxT = feelConfig != null ? feelConfig.throwMaxSpeedMps : 14.5f;
                    float speed = _throwChargeSec < 0.16f ? dropSpd : Mathf.Lerp(minT, maxT, charge);
                    if (inventory.ActiveItem != null && playerCamera != null)
                    {
                        inventory.DropActiveItem(
                            playerCamera.transform.position + playerCamera.transform.forward * 0.72f + Vector3.down * 0.12f,
                            playerCamera.transform.forward * speed + Vector3.up * (_throwChargeSec < 0.16f ? 0.6f : Mathf.Lerp(1.6f, 3.2f, charge)));
                    }

                    _isChargingThrow = false;
                    _throwChargeSec = 0f;
                }
            }
        }

        private void UpdateLook()
        {
            Vector2 look = inputReader.Look;
            SettingsData sd = SettingsManager.Instance.Current;
            BombDollyConfigSO cfg = bombDolly != null ? bombDolly.Config : null;

            // Hold Left/Right Alt while gripping to FREE-LOOK over your shoulder down the dark tunnel!
            UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
            bool altHeld = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
            _isFreeLooking = IsHoldingHandle && altHeld;

            float turnScale = (IsHoldingHandle && !_isFreeLooking) ? (cfg != null ? cfg.gripLookSensitivityMult : 0.42f) : 1.0f;
            float yawDelta = look.x * mouseSensitivity * sd.mouseSensitivityX * turnScale;
            float pitchSign = sd.invertY ? 1f : -1f;
            float pitchDelta = look.y * mouseSensitivity * sd.mouseSensitivityY * turnScale * pitchSign;
            _lastYawDeltaDeg = yawDelta;

            if (_isSeatedRide)
            {
                // Clamped free-look while seated on troop bench (yaw ±95°, pitch -35°..+45°)
                _seatYawOffsetDeg = Mathf.Clamp(_seatYawOffsetDeg + yawDelta, -95f, 95f);
                transform.rotation = Quaternion.Euler(0f, _seatBaseYawDeg + _seatYawOffsetDeg, 0f);
                _pitchDeg = Mathf.Clamp(_pitchDeg + pitchDelta, -35f, 45f);
                _freeLookYawOffsetDeg = 0f;
                playerArms?.AddLookTurnLag(yawDelta, pitchDelta);
                return;
            }

            if (_isFreeLooking)
            {
                float maxFree = feelConfig != null ? feelConfig.freeLookMaxAngleDeg : 140f;
                _freeLookYawOffsetDeg = Mathf.Clamp(_freeLookYawOffsetDeg + yawDelta, -maxFree, maxFree);
            }
            else
            {
                _freeLookYawOffsetDeg = Mathf.Lerp(_freeLookYawOffsetDeg, 0f, Time.deltaTime * 11f);
                transform.Rotate(Vector3.up, yawDelta, Space.Self);
            }

            _pitchDeg = Mathf.Clamp(_pitchDeg + pitchDelta, -82f, 82f);
            playerArms?.AddLookTurnLag(yawDelta, pitchDelta);
        }

        private void UpdateCameraFeel()
        {
            if (playerCamera == null) return;

            BombDollyConfigSO cfg = bombDolly != null ? bombDolly.Config : null;
            SettingsData sd = SettingsManager.Instance.Current;
            float bobShakeScale = sd.headBobShakeIntensity * (_vodkaBuffTimer > 0f ? 0.65f : 1.0f);

            float targetDrop = 0f;
            float bobOffsetY = 0f;
            float bobOffsetX = 0f;
            float targetRollDeg = 0f;

            if (IsHoldingHandle && bombDolly != null && cfg != null)
            {
                float strain = bombDolly.CurrentStrain01;
                float speedFrac = Mathf.Clamp01(bombDolly.CurrentSpeedMps / Mathf.Max(0.1f, cfg.fourGripMaxSpeedMps));
                targetDrop = strain * cfg.soloCameraDropM;
                _strainBobPhase += Time.deltaTime * (cfg.soloCameraBobFreqHz * Mathf.PI * 2f) * (0.4f + speedFrac);
                bobOffsetY = Mathf.Sin(_strainBobPhase) * cfg.soloCameraBobAmpM * strain * (0.35f + inputReader.Move.magnitude);
                targetRollDeg = Mathf.Clamp(
                    bombDolly.CurrentRollSignedDeg * 0.48f - (_lastYawDeltaDeg * cfg.cameraTurnLagDeg * 0.25f),
                    -cfg.cameraRollSwayDeg,
                    cfg.cameraRollSwayDeg);
            }
            else if (_controller.isGrounded && _planarVelocity.magnitude > 0.35f)
            {
                float speedNorm = Mathf.Clamp01(_planarVelocity.magnitude / sprintSpeedMps);
                float bobFreq = _isSprinting ? 10.2f : 6.6f;
                _walkBobPhase += Time.deltaTime * bobFreq;
                // Calm, grounded, nausea-free FP wobble (~70% softer than legacy; external avatar keeps goofy waddle!)
                bobOffsetY = Mathf.Sin(_walkBobPhase * 2f) * (_isSprinting ? 0.014f : 0.006f) * speedNorm;
                bobOffsetX = Mathf.Cos(_walkBobPhase) * (_isSprinting ? 0.006f : 0.003f) * speedNorm;
                float waddleAmp = _isSprinting ? 0.95f : 0.55f;
                targetRollDeg = Mathf.Sin(_walkCycleWaddleSign(_walkBobPhase)) * waddleAmp * speedNorm
                    - inputReader.Move.x * strafeRollDeg * (_isSprinting ? 0.9f : 0.65f);
            }

            _smoothedCamDropM = Mathf.Lerp(_smoothedCamDropM, targetDrop * bobShakeScale, Time.deltaTime * 8.0f);
            _smoothedCamRollDeg = Mathf.Lerp(_smoothedCamRollDeg, targetRollDeg * bobShakeScale, Time.deltaTime * 10.0f);

            // Dynamic sprint FOV boost + local hit-stop FOV punch layered over SettingsManager base FOV!
            float targetFovBoost = _isSprinting && _planarVelocity.magnitude > 2.2f ? sprintFovBoostDeg : 0f;
            _currentSprintFovOffset = Mathf.Lerp(_currentSprintFovOffset, targetFovBoost, Time.deltaTime * 7.5f);
            float fovPunch = _fovPunchDyn.Update(Time.unscaledDeltaTime, 0f);
            if (!_externalCameraOverride)
            {
                playerCamera.fieldOfView = Mathf.Clamp(sd.fieldOfViewDeg + _currentSprintFovOffset + fovPunch, 64f, 118f);
            }

            // Momentary pitch/roll impact punch decay + Squirrel Eiserloh rotational TraumaCamera!
            TraumaCamera.ShakeSettingMultiplier = bobShakeScale;
            Vector3 traumaPos = Vector3.zero;
            Vector3 traumaEuler = Vector3.zero;
            if (_traumaCamera != null)
            {
                _traumaCamera.EvaluateOffsets(Time.unscaledDeltaTime, out traumaPos, out traumaEuler);
            }

            _punchPitchDeg = Mathf.Lerp(_punchPitchDeg, 0f, Time.deltaTime * 11f);
            _punchRollDeg = Mathf.Lerp(_punchRollDeg, 0f, Time.deltaTime * 10f);

            Vector3 shakeOffset = Vector3.zero;
            if (_shakeTimer > 0f)
            {
                _shakeTimer = Mathf.Max(0f, _shakeTimer - Time.deltaTime);
                float falloff = _shakeDuration > 0.001f ? (_shakeTimer / _shakeDuration) : 0f;
                shakeOffset = Random.insideUnitSphere * (_shakeIntensity * falloff * bobShakeScale);
                shakeOffset.z = 0f;
            }
            else
            {
                _shakeIntensity = 0f;
            }

            // Damped camera landing dip spring.
            float dipAccel = -_landingDipM * 135f - _landingDipVel * 17f;
            _landingDipVel += dipAccel * Time.deltaTime;
            _landingDipM += _landingDipVel * Time.deltaTime;

            float standY = _standEyeY;
            float targetEyeY = _isCrouching ? 0.78f : standY;
            _cameraBaseLocalPos.y = Mathf.Lerp(_cameraBaseLocalPos.y, targetEyeY, Time.deltaTime * 11f);

            playerCamera.transform.localPosition = _cameraBaseLocalPos
                + new Vector3(bobOffsetX * bobShakeScale, -_smoothedCamDropM + bobOffsetY * bobShakeScale - Mathf.Max(0f, _landingDipM * bobShakeScale), 0f)
                + shakeOffset + traumaPos;
            playerCamera.transform.localRotation = Quaternion.Euler(
                _pitchDeg - _punchPitchDeg * bobShakeScale + traumaEuler.x,
                _freeLookYawOffsetDeg + traumaEuler.y,
                _smoothedCamRollDeg + _punchRollDeg * bobShakeScale + traumaEuler.z);
        }

        private void UpdateMovementAndGripCoupling()
        {
            BombDollyConfigSO cfg = bombDolly != null ? bombDolly.Config : null;
            Vector2 moveInput = inputReader.Move;

            DetectFloorSurface();

            bool groundedNow = _controller.isGrounded;
            if (groundedNow && !_wasGrounded && _verticalVelocity < -4.2f)
            {
                float impact01 = Mathf.Clamp01(-_verticalVelocity / 16f);
                _landingDipM = landingDipMaxM * impact01;
                _landingDipVel = 0f;
                playerArms?.SetCrouchAndLandImpulse(_isCrouching, impact01);
                PlaySurfaceStep(_currentSurface, Mathf.Lerp(0.45f, 0.95f, impact01), Mathf.Lerp(0.75f, 0.92f, impact01));
                AcousticBus.Emit(AcousticEventId.ACT_FOOTSTEP_SPRINT, transform.position, 11f * impact01 + 4f, 0, LocalPlayerId);
            }
            else
            {
                playerArms?.SetCrouchAndLandImpulse(_isCrouching, 0f);
            }

            _wasGrounded = groundedNow;

            if (groundedNow)
            {
                _coyoteTimer = coyoteTimeSec;
                if (_verticalVelocity < 0f) _verticalVelocity = -2.2f;
            }
            else
            {
                _coyoteTimer = Mathf.Max(0f, _coyoteTimer - Time.deltaTime);
            }

            if (inputReader.JumpPressedThisFrame) _jumpBufferTimer = jumpBufferSec;
            else _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - Time.deltaTime);

            // Clean jump suppression while gripping dolly handles!
            if (!IsHoldingHandle && _gripState == PlayerGripState.Free && _jumpBufferTimer > 0f && _coyoteTimer > 0f && _stamina01 >= 0.14f)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeightM * -2f * gravity);
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
                _stamina01 = Mathf.Max(0f, _stamina01 - 0.16f);
                PlaySurfaceStep(_currentSurface, 0.42f, 1.12f);
                AcousticBus.Emit(AcousticEventId.ACT_FOOTSTEP_WALK, transform.position, 7.5f, 0, LocalPlayerId);
            }

            // Smooth Crouch (C or LeftCtrl) with ceiling SphereCast stand-up guard!
            UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
            bool crouchInput = !_isHoldingCheck() && (inputReader.CrouchHeld || (kb != null && kb.cKey.isPressed));
            if (crouchInput)
            {
                _isCrouching = true;
            }
            else if (_isCrouching)
            {
                // Ensure ceiling clearance before standing back up.
                float castLen = (feelConfig != null ? feelConfig.standHeightM - feelConfig.crouchHeightM : 0.70f) + 0.08f;
                bool ceilingBlocked = Physics.SphereCast(
                    transform.position + Vector3.up * (_currentHeight - _controller.radius),
                    _controller.radius * 0.9f,
                    Vector3.up,
                    out _,
                    castLen,
                    ~0,
                    QueryTriggerInteraction.Ignore);
                if (!ceilingBlocked) _isCrouching = false;
            }

            float standH = feelConfig != null ? feelConfig.standHeightM : 1.44f;
            float crouchH = feelConfig != null ? feelConfig.crouchHeightM : 0.98f;
            float targetH = _isCrouching ? crouchH : standH;
            _currentHeight = Mathf.Lerp(_currentHeight, targetH, Time.deltaTime * (feelConfig != null ? feelConfig.crouchLerpSpeed : 11f));
            _controller.height = _currentHeight;
            _controller.center = new Vector3(0f, _currentHeight * 0.5f, 0f);

            // Damp additive impulse knockback (CO2 blasts, monster shoves, shockwaves — zero wall clipping!).
            float impDrag = feelConfig != null ? feelConfig.impulseDragPerSec : 9.0f;
            _impulseVelocity = Vector3.MoveTowards(_impulseVelocity, Vector3.zero, impDrag * Time.deltaTime);

            // Heavier gravity on descent for crisp EOD-suit jump feel!
            float gBase = feelConfig != null ? feelConfig.gravity : gravity;
            float fMult = feelConfig != null ? feelConfig.fallGravityMult : fallGravityMult;
            float gravMult = _verticalVelocity < 0f ? fMult : 1.0f;
            _verticalVelocity += gBase * gravMult * Time.deltaTime;

            _pivotInputNow = 0f;
            _handbrakeActiveNow = false;
            if (_vodkaBuffTimer > 0f) _vodkaBuffTimer = Mathf.Max(0f, _vodkaBuffTimer - Time.deltaTime);

            if (_gripState == PlayerGripState.GrippingHandle && bombDolly != null && cfg != null)
            {
                _isSprinting = false;
                // Full 360° omnidirectional drive (forward, back, diagonal, sideways crab!) relative to camera look.
                float crabComfort = feelConfig != null ? feelConfig.lateralCrabComfortMult : 0.85f;
                Vector3 moveDir = transform.forward * moveInput.y + transform.right * (moveInput.x * crabComfort);
                if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

                // Fine pivot via Q (CCW) / R (CW) while gripping (no conflict with [E] Release!)
                float rotInput = 0f;
                if (kb != null)
                {
                    if (kb.qKey.isPressed) rotInput -= 1f;
                    if (kb.rKey.isPressed) rotInput += 1f;
                }

                // Emergency Cart Handbrake (Shift or Space while gripping, 0.10s buffered!)
                bool rawBrake = inputReader.SprintHeld || (kb != null && kb.spaceKey.isPressed);
                if (rawBrake) _handbrakeBuffer.Press(InputBuffer.DefaultWindowSec);
                bool handbrakeHeld = rawBrake || _handbrakeBuffer.IsBuffered;
                _pivotInputNow = rotInput;
                _handbrakeActiveNow = handbrakeHeld;
                float steerYaw = transform.eulerAngles.y;

                bombDolly.SetBrakingIntent(moveInput.sqrMagnitude < 0.04f || handbrakeHeld);
                bombDolly.SetCrewDriveIntent(LocalPlayerId, moveDir, steerYaw, _isFreeLooking, handbrakeHeld, rotInput);
                simulatedHands?.SetSharedMoveIntent(moveDir, steerYaw, handbrakeHeld);

                Vector3 barAnchorW = bombDolly.transform.TransformPoint(_heldBarLocalCenter);
                float leadDist = cfg.gripStrainLeadM * Mathf.Lerp(1.0f, 0.72f, (bombDolly.ActiveGripCount - 1) / 3f);
                if (handTarget != null) handTarget.position = barAnchorW + moveDir * leadDist;

                Vector3 outwardW = bombDolly.transform.TransformDirection(_heldOutwardLocalNormal).normalized;
                Vector3 barAxisW = bombDolly.transform.TransformDirection(_heldBarLocalAxis).normalized;
                outwardW.y = 0f; barAxisW.y = 0f;
                if (outwardW.sqrMagnitude > 0.001f) outwardW.Normalize();
                if (barAxisW.sqrMagnitude > 0.001f) barAxisW.Normalize();

                _gripLateralOffsetM = Mathf.Clamp(_gripLateralOffsetM + Vector3.Dot(moveDir, barAxisW) * Time.deltaTime * 0.65f, -cfg.gripLateralLimitM, cfg.gripLateralLimitM);
                float pushDot = Vector3.Dot(moveDir, -outwardW);
                float targetStandoff = Mathf.Clamp(cfg.gripStandoffDistM - pushDot * 0.12f, cfg.gripMinStandoffM, cfg.gripMaxStandoffM);

                Vector3 desiredPos = barAnchorW + outwardW * targetStandoff + barAxisW * _gripLateralOffsetM;
                Vector3 horizontalDelta = new Vector3(desiredPos.x - transform.position.x, 0f, desiredPos.z - transform.position.z);
                float maxFollowSpeed = Mathf.Max(bombDolly.CurrentSpeedMps + 1.8f, bombDolly.GetMaxHaulSpeedMps(bombDolly.ActiveGripCount) + 1.2f);
                Vector3 followVel = Vector3.ClampMagnitude(horizontalDelta * 11f, maxFollowSpeed);
                _planarVelocity = followVel;
                followVel += _impulseVelocity;
                followVel.y = _verticalVelocity + _impulseVelocity.y;
                _controller.Move(followVel * Time.deltaTime);

                playerArms?.SetMovementBob(moveDir.magnitude * 0.35f);
                EmitFootstepIfMoving(moveDir.sqrMagnitude > 0.05f && bombDolly.CurrentSpeedMps > 0.10f, false, 0.78f);
                return;
            }

            if (bombDolly != null)
            {
                bombDolly.SetBrakingIntent(false);
                bombDolly.ClearCrewDriveIntent(LocalPlayerId);
            }
            simulatedHands?.SetSharedMoveIntent(Vector3.zero, transform.eulerAngles.y, false);

            if (_gripState == PlayerGripState.ClearingBumper && bombDolly != null && cfg != null)
            {
                _clearTimer += Time.deltaTime;
                if (!CheckPlayerOverlapsDolly(cfg.releaseClearanceMarginM) || _clearTimer >= 0.65f)
                {
                    bombDolly.SetPlayerCollisionIgnored(_controller, false);
                    _gripState = PlayerGripState.Free;
                    _clearTimer = 0f;
                }
                else
                {
                    Vector3 pushDir = bombDolly.transform.TransformDirection(_heldOutwardLocalNormal);
                    pushDir.y = 0f;
                    if (pushDir.sqrMagnitude < 0.01f) pushDir = transform.position - bombDolly.transform.position;
                    pushDir.y = 0f;
                    pushDir.Normalize();
                    Vector3 pushVel = pushDir * cfg.releasePushOutSpeedMps;
                    pushVel.y = _verticalVelocity;
                    _controller.Move(pushVel * Time.deltaTime);
                    return;
                }
            }

            // Free movement: snappy accel/braking, crouch, Telemetry Core weight (-22%), puddle traction!
            Vector3 freeDir = transform.forward * moveInput.y + transform.right * moveInput.x;
            if (freeDir.sqrMagnitude > 1f) freeDir.Normalize();

            bool wantsSprint = !_isCrouching && inputReader.SprintHeld && freeDir.sqrMagnitude > 0.05f && _stamina01 > 0.04f;
            _isSprinting = wantsSprint;
            float stamDrain = _vodkaBuffTimer > 0f ? 0.14f : 0.20f;
            float stamRecov = _vodkaBuffTimer > 0f ? 0.36f : 0.26f;
            if (_isSprinting) _stamina01 = Mathf.Max(0f, _stamina01 - Time.deltaTime * stamDrain);
            else _stamina01 = Mathf.Min(1f, _stamina01 + Time.deltaTime * stamRecov);

            float coreMult = (inventory != null && inventory.ActiveKind == WorldItemKind.TelemetryCore)
                ? (feelConfig != null ? feelConfig.telemetryCoreSpeedMult : 0.78f)
                : 1.0f;
            float baseSpd = _isCrouching
                ? (feelConfig != null ? feelConfig.crouchSpeedMps : 2.15f)
                : (_isSprinting ? (feelConfig != null ? feelConfig.sprintSpeedMps : sprintSpeedMps) : (feelConfig != null ? feelConfig.walkSpeedMps : walkSpeedMps));
            float targetSpeed = baseSpd * coreMult;
            Vector3 targetPlanar = freeDir * targetSpeed;
            float tractionMult = _currentSurface == "puddle" ? (feelConfig != null ? feelConfig.puddleTractionMult : 0.56f) : 1.0f;
            float accelBase = feelConfig != null ? feelConfig.groundAccelMps2 : groundAccelMps2;
            float decelBase = feelConfig != null ? feelConfig.groundDecelMps2 : groundDecelMps2;
            float rate = groundedNow
                ? (targetPlanar.sqrMagnitude > 0.01f ? accelBase : decelBase) * tractionMult
                : (feelConfig != null ? feelConfig.airAccelMps2 : airAccelMps2);
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, targetPlanar, rate * Time.deltaTime);

            float bobWeight = (inventory != null && inventory.ActiveKind == WorldItemKind.TelemetryCore) ? 1.28f : 1.0f;
            playerArms?.SetMovementBob(Mathf.Clamp01(_planarVelocity.magnitude / sprintSpeedMps * bobWeight));
            Vector3 finalVel = _planarVelocity + _impulseVelocity;
            finalVel.y = _verticalVelocity + _impulseVelocity.y;
            _controller.Move(finalVel * Time.deltaTime);

            float stepInterval = _isCrouching ? 0.68f : (_isSprinting ? 0.31f : 0.50f);
            EmitFootstepIfMoving(_planarVelocity.magnitude > 0.45f, _isSprinting, stepInterval);
        }

        private bool _isHoldingCheck() => IsHoldingHandle;

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            Rigidbody rb = hit.collider.attachedRigidbody;
            if (rb == null || rb.isKinematic || rb.mass > 12f) return;
            if (hit.collider.transform.root.name == "BombDolly") return;
            Vector3 pushDir = new Vector3(hit.moveDirection.x, 0.25f, hit.moveDirection.z);
            float kickForce = _isSprinting ? 4.2f : 2.1f;
            rb.AddForce(pushDir.normalized * kickForce, ForceMode.Impulse);
        }

        private void DetectFloorSurface()
        {
            int mask = ~((1 << KlaxonLayers.Player) | (1 << KlaxonLayers.LocalPlayerBody) | (1 << KlaxonLayers.PlayerFirstPersonArms));
            if (Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 0.85f, mask, QueryTriggerInteraction.Collide))
            {
                string n = hit.collider.name;
                if (n.Contains("Puddle")) _currentSurface = "puddle";
                else if (n.Contains("CargoBed") || n.Contains("Tailgate") || n.Contains("Ramp")) _currentSurface = "metal";
                else _currentSurface = "concrete";
            }
            else
            {
                _currentSurface = "concrete";
            }
        }

        private void EmitFootstepIfMoving(bool moving, bool sprinting, float intervalSec)
        {
            if (!_controller.isGrounded || !moving) return;
            _footstepTimer -= Time.deltaTime;
            if (_footstepTimer <= 0f)
            {
                _footstepTimer = intervalSec;
                PlaySurfaceStep(_currentSurface, sprinting ? 0.42f : 0.24f, Random.Range(0.92f, 1.08f));
                AcousticBus.Emit(
                    sprinting ? AcousticEventId.ACT_FOOTSTEP_SPRINT : AcousticEventId.ACT_FOOTSTEP_WALK,
                    transform.position,
                    sprinting ? 14.0f : 7.0f,
                    0,
                    LocalPlayerId);
            }
        }

        private void PlaySurfaceStep(string surface, float volume, float pitch)
        {
            if (_sfxSource == null) return;
            AudioClip clip = surface == "puddle" ? _stepPuddleClip
                : surface == "metal" ? _stepMetalClip
                : _stepConcreteClip;
            if (clip != null)
            {
                _sfxSource.pitch = pitch;
                _sfxSource.PlayOneShot(clip, Mathf.Clamp01(volume));
            }
        }

        private void UpdateBreathingAudio()
        {
            if (_breathSource == null) return;
            float panic01 = Mathf.Clamp01((0.55f - _stamina01) / 0.55f);
            float sprintBoost = _isSprinting ? 0.25f : 0f;
            float targetVol = _stamina01 < 0.60f || _isSprinting ? Mathf.Clamp01(panic01 * 0.55f + sprintBoost * 0.45f) : 0f;
            _breathSource.volume = Mathf.Lerp(_breathSource.volume, targetVol, Time.deltaTime * 3.5f);
            _breathSource.pitch = Mathf.Lerp(0.90f, 1.32f, panic01);
        }

        private void BeginGrabHandleBar(DollyHandleBar bar, Vector3 hitWorldPoint)
        {
            if (bombDolly == null || bar == null) return;
            if (inventory != null && inventory.HasTwoHandEquipped) return;

            Vector3 clampedWorld = bar.ClampWorldGrabPoint(hitWorldPoint);
            if (!bar.TryGrabAtPoint(_context, clampedWorld)) return;

            _heldHandleIndex = bombDolly.FindHandleHeldBy(LocalPlayerId);
            _heldBarLocalCenter = bar.GetDollyLocalGrabPoint(clampedWorld);
            _heldBarLocalAxis = bombDolly.transform.InverseTransformDirection(bar.WorldAxis).normalized;
            _heldOutwardLocalNormal = bar.OutwardLocalNormal;
            _heldHandHalfSpread = bar.HandHalfSpreadM;
            _gripLateralOffsetM = 0f;
            _gripState = PlayerGripState.GrippingHandle;
            bombDolly.SetPlayerCollisionIgnored(_controller, true);
            if (handTarget != null) handTarget.position = clampedWorld;
        }

        public void BeginReleaseAndClearBumper()
        {
            if (bombDolly != null && _heldHandleIndex >= 0) bombDolly.DetachHandle(_heldHandleIndex);
            _heldHandleIndex = -1;
            if (bombDolly != null && _controller != null)
            {
                BombDollyConfigSO cfg = bombDolly.Config;
                float margin = cfg != null ? cfg.releaseClearanceMarginM : 0.14f;
                if (CheckPlayerOverlapsDolly(margin))
                {
                    _gripState = PlayerGripState.ClearingBumper;
                    _clearTimer = 0f;
                    return;
                }

                bombDolly.SetPlayerCollisionIgnored(_controller, false);
            }

            _gripState = PlayerGripState.Free;
        }

        private bool CheckPlayerOverlapsDolly(float clearanceMarginM)
        {
            if (bombDolly == null || _controller == null) return false;
            float halfHeight = Mathf.Max(_controller.radius, _controller.height * 0.5f - _controller.radius);
            Vector3 worldCenter = transform.TransformPoint(_controller.center);
            return bombDolly.IsCapsuleOverlappingSolid(worldCenter + Vector3.up * halfHeight, worldCenter - Vector3.up * halfHeight, _controller.radius, clearanceMarginM);
        }

        private void UpdateInteractionAndItems()
        {
            DollyHandleBar prevBar = _hoveredHandleBar;
            _hoveredInteractable = FindHoveredInteractable(out _hoveredHandleBar, out _hoveredPickup, out _hoveredHitWorldPoint);
            if (prevBar != null && prevBar != _hoveredHandleBar) prevBar.SetHovered(false);
            if (_hoveredHandleBar != null) _hoveredHandleBar.SetHovered(_gripState == PlayerGripState.Free);

            HoldProgressNormalized = 0f;

            if (_activeHoldInteractable != null)
            {
                bool stillValid = _activeHoldInteractable.CanInteract(_context);
                bool stillNear = !(_activeHoldInteractable is Component holdComp) ||
                                 Vector3.Distance(playerCamera != null ? playerCamera.transform.position : transform.position, holdComp.transform.position) <= interactRangeM + 1.8f;

                if (!inputReader.InteractHeld || !stillValid || !stillNear)
                {
                    _activeHoldInteractable.OnInteractCancel(_context);
                    _activeHoldInteractable = null;
                }
                else
                {
                    _activeHoldInteractable.OnInteractTick(_context, Time.deltaTime);
                    if (_activeHoldInteractable is IProgressInteractable prog)
                    {
                        HoldProgressNormalized = prog.HoldProgressNormalized;
                    }

                    if (!_activeHoldInteractable.CanInteract(_context))
                    {
                        _activeHoldInteractable = null;
                    }
                }
            }

            bool hasPreReach = _gripState == PlayerGripState.Free && (_hoveredPickup != null || _hoveredHandleBar != null || (_hoveredInteractable != null && _hoveredInteractable.CanInteract(_context)));
            playerArms?.SetPreInteractReach(hasPreReach, _hoveredHitWorldPoint);

            if (inputReader.InteractPressedThisFrame)
            {
                _interactBuffer.Press(InputBuffer.DefaultWindowSec);
            }

            if (_interactBuffer.IsBuffered)
            {
                if (_gripState == PlayerGripState.GrippingHandle)
                {
                    BeginReleaseAndClearBumper();
                    _interactBuffer.Clear();
                }
                else if (_gripState == PlayerGripState.Free && _hoveredPickup != null && _hoveredPickup.CanInteract(_context))
                {
                    inventory?.TryPickup(_hoveredPickup);
                    _interactBuffer.Clear();
                }
                else if (_gripState == PlayerGripState.Free && _hoveredHandleBar != null && _hoveredHandleBar.CanInteract(_context))
                {
                    BeginGrabHandleBar(_hoveredHandleBar, _hoveredHitWorldPoint);
                    _interactBuffer.Clear();
                }
                else if (_gripState == PlayerGripState.Free && _hoveredInteractable != null && _hoveredInteractable.CanInteract(_context))
                {
                    _hoveredInteractable.OnInteractStart(_context);
                    if (_hoveredInteractable.HoldDurationSec > 0f) _activeHoldInteractable = _hoveredInteractable;
                    _interactBuffer.Clear();
                }
            }

            // Use held item via LMB or Q (suppressed when UI cursor unlocked, on UI close frame, or holding dolly handle).
            bool allowUse = !_cursorUnlockedByUi && !_cursorUnlockedByUser && _lastUiCloseFrame != Time.frameCount && _gripState == PlayerGripState.Free;
            if (allowUse && inputReader.UseItemPressedThisFrame && inventory != null && inventory.ActiveItem != null && playerCamera != null)
            {
                if (inventory.TryUseActiveItem(bombDolly, playerCamera.transform.position, playerCamera.transform.forward, out bool pourAnim))
                {
                    playerArms?.SetHeldItemVisual(inventory.ActiveKind, inventory.ActiveItem != null ? inventory.ActiveItem.Charges : 0, false);
                    if (pourAnim) playerArms?.TriggerPourAnimation();
                }
            }

            // Ultra-clean single-line world-target prompt ONLY when directly targeting or using!
            if (_activeHoldInteractable != null)
            {
                CurrentPrompt = _activeHoldInteractable.PromptKey;
            }
            else if (_gripState == PlayerGripState.GrippingHandle)
            {
                CurrentPrompt = _isFreeLooking
                    ? "FREE-LOOK  |  [RELEASE ALT] STEER"
                    : "[WASD] Omni-Push | [Q/R] Pivot | [Shift] Brake | [Alt] Look | [E] Release";
            }
            else if (_isChargingThrow)
            {
                CurrentPrompt = $"Throwing... {(int)(ThrowCharge01 * 100f)}%";
                HoldProgressNormalized = ThrowCharge01;
            }
            else if (_hoveredPickup != null && _hoveredPickup.CanInteract(_context))
            {
                CurrentPrompt = inventory != null && inventory.HasTwoHandEquipped
                    ? "[G] Drop Item First"
                    : _hoveredPickup.PromptKey;
            }
            else if (_hoveredHandleBar != null && _hoveredHandleBar.CanInteract(_context))
            {
                CurrentPrompt = inventory != null && inventory.HasTwoHandEquipped
                    ? "[G] Drop Item to Grab Handle"
                    : "[E] Grab Handle";
            }
            else if (_hoveredInteractable != null && _hoveredInteractable.CanInteract(_context))
            {
                CurrentPrompt = _hoveredInteractable.PromptKey;
            }
            else if (inventory != null && inventory.ActiveItem != null && inventory.ActiveItem.Kind == WorldItemKind.Canteen &&
                     bombDolly != null && Vector3.Distance(transform.position, bombDolly.transform.position) <= 4.4f && inventory.ActiveItem.Charges > 0)
            {
                CurrentPrompt = "[LMB] Pour";
            }
            else
            {
                CurrentPrompt = string.Empty;
            }
        }

        private IInteractable FindHoveredInteractable(out DollyHandleBar bar, out WorldItemPickup pickup, out Vector3 hitPoint)
        {
            bar = null;
            pickup = null;
            hitPoint = Vector3.zero;
            if (playerCamera == null) return null;

            Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
            int mask = ~((1 << KlaxonLayers.Player) | (1 << KlaxonLayers.LocalPlayerBody) | (1 << KlaxonLayers.PlayerFirstPersonArms));
            if (Physics.Raycast(ray, out RaycastHit hit, interactRangeM, mask, QueryTriggerInteraction.Collide))
            {
                hitPoint = hit.point;
                WorldItemPickup p = hit.collider.GetComponentInParent<WorldItemPickup>();
                if (p != null) { pickup = p; return p; }

                DollyHandleBar foundBar = hit.collider.GetComponentInParent<DollyHandleBar>();
                if (foundBar != null) { bar = foundBar; return foundBar; }

                IInteractable interactable = hit.collider.GetComponentInParent<IInteractable>();
                if (interactable != null) return interactable;
            }

            return null;
        }

        private void EnsureHelmetFlashlight()
        {
            if (playerCamera == null) return;
            GameObject pivot = new GameObject("HelmetFlashlightPivot");
            pivot.transform.SetParent(playerCamera.transform, false);
            // Offset cleanly forward past visor/arms/head collider to eliminate self-shadow clipping!
            pivot.transform.localPosition = new Vector3(0.20f, 0.06f, 0.28f);
            _flashlightPivot = pivot.transform;

            _helmetFlashlight = pivot.AddComponent<Light>();
            _helmetFlashlight.type = LightType.Spot;
            // Glare-free dirty warm tungsten cone (no blinding hotspot ovals!)
            _helmetFlashlight.color = new Color(1.0f, 0.93f, 0.80f, 1f);
            _helmetFlashlight.spotAngle = feelConfig != null ? feelConfig.flashlightOuterAngleDeg : 58f;
            _helmetFlashlight.innerSpotAngle = feelConfig != null ? feelConfig.flashlightInnerAngleDeg : 22f;
            _helmetFlashlight.range = 24f;
            _helmetFlashlight.intensity = feelConfig != null ? feelConfig.flashlightIntensity : _flashlightBaseIntensity;
            _helmetFlashlight.shadows = LightShadows.Soft;
            _helmetFlashlight.shadowNearPlane = feelConfig != null ? feelConfig.flashlightShadowNearPlane : 0.26f;
            _helmetFlashlight.shadowBias = 0.06f;
            _helmetFlashlight.shadowNormalBias = 0.50f;
            _helmetFlashlight.cullingMask = ~((1 << KlaxonLayers.Player) | (1 << KlaxonLayers.LocalPlayerBody) | (1 << KlaxonLayers.PlayerFirstPersonArms));
            _flashlightOn = false;
            _helmetFlashlight.enabled = false;
            _flashlightLagRot = playerCamera.transform.rotation;

            // Faint floating dust motes visible inside the flashlight cone!
            GameObject motesGo = new GameObject("FlashlightDustMotes");
            motesGo.transform.SetParent(pivot.transform, false);
            motesGo.transform.localPosition = new Vector3(0f, 0f, 2.2f);
            _dustMotesPs = motesGo.AddComponent<ParticleSystem>();
            var main = _dustMotesPs.main;
            main.playOnAwake = true;
            main.loop = true;
            main.maxParticles = 32;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.0f, 5.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.016f);
            main.startColor = new Color(0.88f, 0.92f, 0.88f, 0.12f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = _dustMotesPs.emission;
            em.rateOverTime = 10f;
            var shape = _dustMotesPs.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.8f, 1.9f, 4.2f);
            var rend = motesGo.GetComponent<ParticleSystemRenderer>();
            Shader pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            if (pSh != null)
            {
                Material dmMat = new Material(pSh);
                dmMat.SetFloat("_Surface", 1f);
                dmMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                dmMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                dmMat.SetInt("_ZWrite", 0);
                dmMat.renderQueue = 3000;
                Color dc = new Color(0.86f, 0.90f, 0.84f, 0.10f);
                dmMat.color = dc;
                if (dmMat.HasProperty("_BaseColor")) dmMat.SetColor("_BaseColor", dc);
                rend.material = dmMat;
            }
        }

        private void EnsureProceduralPlayerAudio()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.loop = false;
            _sfxSource.spatialBlend = 0f;
            KlaxonAudioGroups.Route(_sfxSource, KlaxonAudioChannel.SFX);

            _breathSource = gameObject.AddComponent<AudioSource>();
            _breathSource.playOnAwake = false;
            _breathSource.loop = true;
            _breathSource.spatialBlend = 0f;
            _breathSource.volume = 0f;
            KlaxonAudioGroups.Route(_breathSource, KlaxonAudioChannel.Ambient);

            const int sr = 22050;
            var rng = new System.Random(3009);

            // Heavy muffled EOD-7 thick-boot THUD-thud + soft nylon/canvas suit rustle!
            int cLen = (int)(sr * 0.145f);
            float[] cBuf = new float[cLen];
            float lp = 0f;
            float rustleLp = 0f;
            for (int i = 0; i < cLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.18f);
                rustleLp = Mathf.Lerp(rustleLp, n, 0.52f);
                float thud = (Mathf.Sin(t * Mathf.PI * 2f * 62f) * 0.72f + Mathf.Sin(t * Mathf.PI * 2f * 36f) * 0.35f) * Mathf.Exp(-t * 28f);
                float rustle = (rustleLp - lp * 0.5f) * Mathf.Exp(-t * 15f) * 0.22f;
                cBuf[i] = Mathf.Clamp(thud + lp * Mathf.Exp(-t * 30f) * 0.34f + rustle, -1f, 1f);
            }

            _stepConcreteClip = AudioClip.Create("Greybox_StepConcrete", cLen, 1, sr, false);
            _stepConcreteClip.SetData(cBuf, 0);

            // Wet puddle splash step
            int pLen = (int)(sr * 0.18f);
            float[] pBuf = new float[pLen];
            float lp2 = 0f;
            for (int i = 0; i < pLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp2 = Mathf.Lerp(lp2, n, 0.45f);
                pBuf[i] = Mathf.Clamp((n - lp2 * 0.4f) * Mathf.Exp(-t * 16f) * 0.72f, -1f, 1f);
            }

            _stepPuddleClip = AudioClip.Create("Greybox_StepPuddle", pLen, 1, sr, false);
            _stepPuddleClip.SetData(pBuf, 0);

            // Hollow steel truck-bed step
            int mLen = (int)(sr * 0.16f);
            float[] mBuf = new float[mLen];
            for (int i = 0; i < mLen; i++)
            {
                float t = i / (float)sr;
                mBuf[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 148f) * 0.55f + Mathf.Sin(t * Mathf.PI * 2f * 320f) * 0.28f) * Mathf.Exp(-t * 24f), -1f, 1f);
            }

            _stepMetalClip = AudioClip.Create("Greybox_StepMetal", mLen, 1, sr, false);
            _stepMetalClip.SetData(mBuf, 0);

            // Landing thud
            int lLen = (int)(sr * 0.16f);
            float[] lBuf = new float[lLen];
            for (int i = 0; i < lLen; i++)
            {
                float t = i / (float)sr;
                lBuf[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 68f) * 0.7f + Mathf.Sin(t * Mathf.PI * 2f * 38f) * 0.45f) * Mathf.Exp(-t * 28f), -1f, 1f);
            }

            _landingThudClip = AudioClip.Create("Greybox_EodLandingThud", lLen, 1, sr, false);
            _landingThudClip.SetData(lBuf, 0);

            // Helmet flashlight crisp switch click
            int kLen = (int)(sr * 0.045f);
            float[] kBuf = new float[kLen];
            for (int i = 0; i < kLen; i++)
            {
                float t = i / (float)sr;
                kBuf[i] = Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * 1240f) * Mathf.Exp(-t * 140f) * 0.8f, -1f, 1f);
            }

            _flashlightClickClip = AudioClip.Create("Greybox_FlashlightClick", kLen, 1, sr, false);
            _flashlightClickClip.SetData(kBuf, 0);

            // Heavy EOD breathing / suit rustle loop
            int bLen = (int)(sr * 1.4f);
            float[] bBuf = new float[bLen];
            float blp = 0f;
            for (int i = 0; i < bLen; i++)
            {
                float t = i / (float)sr;
                float wave = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI * 2f / 1.4f)), 1.6f);
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                blp = Mathf.Lerp(blp, n, 0.16f);
                bBuf[i] = Mathf.Clamp(blp * wave * 0.75f, -1f, 1f);
            }

            _breathLoopClip = AudioClip.Create("Greybox_EodBreathing", bLen, 1, sr, false);
            _breathLoopClip.SetData(bBuf, 0);
            _breathSource.clip = _breathLoopClip;
            _breathSource.Play();
        }

        private static float _walkCycleWaddleSign(float phase) => phase;

        private void UpdateCursorState()
        {
            SetCursorLock(!_cursorUnlockedByUi && !_cursorUnlockedByUser);
        }

        private static void SetCursorLock(bool locked)
        {
            UnityEngine.Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            UnityEngine.Cursor.visible = !locked;
        }
    }
}
