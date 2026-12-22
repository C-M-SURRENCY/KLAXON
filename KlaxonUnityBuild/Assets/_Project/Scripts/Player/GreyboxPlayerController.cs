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

        [Header("References")]
        [SerializeField] private KlaxonInputReader inputReader;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private Transform handTarget;
        [SerializeField] private BombDollyController bombDolly;
        [SerializeField] private SimulatedHandAnchor simulatedHands;
        [SerializeField] private CanteenItem canteen;
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private GreyboxPlayerArms playerArms;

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
        [SerializeField] private float strafeRollDeg = 1.6f;
        [SerializeField] private bool startFlashlightOn = true;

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
        private bool _flashlightOn;
        private Quaternion _flashlightLagRot = Quaternion.identity;

        private bool _cursorUnlockedByUi;
        private bool _cursorUnlockedByUser;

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
        private Vector3 _cameraBaseLocalPos = new Vector3(0f, 1.58f, 0f);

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
        public bool IsExternalMovementLocked => _externalMovementLocked;
        public string CurrentSurface => _currentSurface;
        public float Stamina01 => _stamina01;
        public float HoldProgressNormalized { get; private set; }
        public CanteenItem Canteen => canteen;
        public PlayerInventory Inventory => inventory;
        public BombDollyController BombDolly => bombDolly;
        public KlaxonInputReader InputReader => inputReader;
        public Camera PlayerCamera => playerCamera;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (inputReader == null) inputReader = GetComponent<KlaxonInputReader>() ?? gameObject.AddComponent<KlaxonInputReader>();
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
            if (playerCamera != null) _cameraBaseLocalPos = playerCamera.transform.localPosition;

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
            if (playerCamera != null) _cameraBaseLocalPos = playerCamera.transform.localPosition;
            inputReader = reader;
            if (arms != null) playerArms = arms;
            if (playerInv != null) inventory = playerInv;
        }

        public void ToggleFlashlight()
        {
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
            UpdateCursorState();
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
            if (_breathSource != null) _breathSource.volume = 0f;
            SetExternalCameraOverride(false);
            inventory?.ClearAllAndResetWorldItems();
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
            if (inputReader == null) return;

            if (inputReader.ToggleCursorPressedThisFrame)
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
                playerArms.SetDollyGripTargets(true, leftHandW, rightHandW);
                playerArms.SetStrain(bombDolly.CurrentStrain01, cfg != null ? cfg.strainArmDropM : 0.045f);
            }
            else
            {
                playerArms.SetDollyGripTargets(false, Vector3.zero, Vector3.zero);
                playerArms.SetStrain(0f, 0f);
            }

            // Subtle lag on helmet-mounted flashlight so it feels strapped to your head.
            if (_flashlightPivot != null && playerCamera != null)
            {
                _flashlightLagRot = Quaternion.Slerp(_flashlightLagRot, playerCamera.transform.rotation, Mathf.Clamp01(Time.deltaTime * 16f));
                _flashlightPivot.rotation = _flashlightLagRot;
            }
        }

        private void UpdateInventoryInput()
        {
            if (inventory == null || _cursorUnlockedByUi || _cursorUnlockedByUser) return;

            int hotKey = inputReader.HotbarSlotPressedThisFrame;
            if (hotKey >= 0)
            {
                inventory.TrySelectSlot(hotKey);
            }

            float scroll = inputReader.ScrollDeltaY;
            if (Mathf.Abs(scroll) > 0.1f)
            {
                inventory.CycleSlot(scroll > 0f ? 1 : -1);
            }

            if (inputReader.DropItemPressedThisFrame && inventory.ActiveItem != null && playerCamera != null)
            {
                inventory.DropActiveItem(
                    playerCamera.transform.position + playerCamera.transform.forward * 0.72f + Vector3.down * 0.15f,
                    playerCamera.transform.forward * 2.4f + Vector3.up * 0.8f);
            }
        }

        private void UpdateLook()
        {
            Vector2 look = inputReader.Look;
            SettingsData sd = SettingsManager.Instance.Current;
            BombDollyConfigSO cfg = bombDolly != null ? bombDolly.Config : null;
            float turnScale = IsHoldingHandle ? (cfg != null ? cfg.gripLookSensitivityMult : 0.42f) : 1.0f;
            float yawDelta = look.x * mouseSensitivity * sd.mouseSensitivityX * turnScale;
            float pitchSign = sd.invertY ? 1f : -1f;
            float pitchDelta = look.y * mouseSensitivity * sd.mouseSensitivityY * turnScale * pitchSign;
            _lastYawDeltaDeg = yawDelta;
            transform.Rotate(Vector3.up, yawDelta, Space.Self);
            _pitchDeg = Mathf.Clamp(_pitchDeg + pitchDelta, -82f, 82f);
            playerArms?.AddLookTurnLag(yawDelta, pitchDelta);
        }

        private void UpdateCameraFeel()
        {
            if (playerCamera == null) return;

            BombDollyConfigSO cfg = bombDolly != null ? bombDolly.Config : null;
            SettingsData sd = SettingsManager.Instance.Current;
            float bobShakeScale = sd.headBobShakeIntensity;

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
                float bobFreq = _isSprinting ? 11.8f : 7.4f;
                _walkBobPhase += Time.deltaTime * bobFreq;
                bobOffsetY = Mathf.Sin(_walkBobPhase * 2f) * (_isSprinting ? 0.042f : 0.018f) * speedNorm;
                bobOffsetX = Mathf.Cos(_walkBobPhase) * (_isSprinting ? 0.022f : 0.008f) * speedNorm;
                targetRollDeg = -inputReader.Move.x * strafeRollDeg * (_isSprinting ? 1.25f : 0.85f);
            }

            _smoothedCamDropM = Mathf.Lerp(_smoothedCamDropM, targetDrop * bobShakeScale, Time.deltaTime * 6.5f);
            _smoothedCamRollDeg = Mathf.Lerp(_smoothedCamRollDeg, targetRollDeg * bobShakeScale, Time.deltaTime * 8.5f);

            // Dynamic sprint FOV boost layered cleanly on top of SettingsManager base FOV!
            float targetFovBoost = _isSprinting && _planarVelocity.magnitude > 2.2f ? sprintFovBoostDeg : 0f;
            _currentSprintFovOffset = Mathf.Lerp(_currentSprintFovOffset, targetFovBoost, Time.deltaTime * 7.5f);
            if (!_externalCameraOverride)
            {
                playerCamera.fieldOfView = Mathf.Clamp(sd.fieldOfViewDeg + _currentSprintFovOffset, 70f, 118f);
            }

            // Momentary pitch/roll impact punch decay.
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

            playerCamera.transform.localPosition = _cameraBaseLocalPos
                + new Vector3(bobOffsetX * bobShakeScale, -_smoothedCamDropM + bobOffsetY * bobShakeScale - Mathf.Max(0f, _landingDipM * bobShakeScale), 0f)
                + shakeOffset;
            playerCamera.transform.localRotation = Quaternion.Euler(
                _pitchDeg - _punchPitchDeg * bobShakeScale,
                0f,
                _smoothedCamRollDeg + _punchRollDeg * bobShakeScale);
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
                PlaySurfaceStep(_currentSurface, Mathf.Lerp(0.45f, 0.95f, impact01), Mathf.Lerp(0.75f, 0.92f, impact01));
                AcousticBus.Emit(AcousticEventId.ACT_FOOTSTEP_SPRINT, transform.position, 11f * impact01 + 4f, 0, LocalPlayerId);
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

            // Heavier gravity on descent for crisp EOD-suit jump feel!
            float gravMult = _verticalVelocity < 0f ? fallGravityMult : 1.0f;
            _verticalVelocity += gravity * gravMult * Time.deltaTime;

            if (_gripState == PlayerGripState.GrippingHandle && bombDolly != null && cfg != null)
            {
                _isSprinting = false;
                float strafeScale = cfg.gripStrafeSpeedMult;
                Vector3 moveDir = transform.forward * moveInput.y + transform.right * (moveInput.x * strafeScale);
                if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

                bombDolly.SetBrakingIntent(moveInput.sqrMagnitude < 0.04f);
                simulatedHands?.SetSharedMoveIntent(moveDir);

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
                followVel.y = _verticalVelocity;
                _controller.Move(followVel * Time.deltaTime);

                playerArms?.SetMovementBob(moveDir.magnitude * 0.35f);
                EmitFootstepIfMoving(moveDir.sqrMagnitude > 0.05f && bombDolly.CurrentSpeedMps > 0.10f, false, 0.78f);
                return;
            }

            if (bombDolly != null) bombDolly.SetBrakingIntent(false);
            simulatedHands?.SetSharedMoveIntent(Vector3.zero);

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

            // Free movement: snappy ground acceleration & firm braking!
            Vector3 freeDir = transform.forward * moveInput.y + transform.right * moveInput.x;
            if (freeDir.sqrMagnitude > 1f) freeDir.Normalize();

            bool wantsSprint = inputReader.SprintHeld && freeDir.sqrMagnitude > 0.05f && _stamina01 > 0.04f;
            _isSprinting = wantsSprint;
            if (_isSprinting) _stamina01 = Mathf.Max(0f, _stamina01 - Time.deltaTime * 0.20f);
            else _stamina01 = Mathf.Min(1f, _stamina01 + Time.deltaTime * 0.26f);

            float targetSpeed = _isSprinting ? sprintSpeedMps : walkSpeedMps;
            Vector3 targetPlanar = freeDir * targetSpeed;
            float rate = groundedNow
                ? (targetPlanar.sqrMagnitude > 0.01f ? groundAccelMps2 : groundDecelMps2)
                : airAccelMps2;
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, targetPlanar, rate * Time.deltaTime);

            playerArms?.SetMovementBob(Mathf.Clamp01(_planarVelocity.magnitude / sprintSpeedMps));
            Vector3 finalVel = _planarVelocity;
            finalVel.y = _verticalVelocity;
            _controller.Move(finalVel * Time.deltaTime);

            EmitFootstepIfMoving(_planarVelocity.magnitude > 0.55f, _isSprinting, _isSprinting ? 0.31f : 0.50f);
        }

        private void DetectFloorSurface()
        {
            if (Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 0.85f, ~0, QueryTriggerInteraction.Collide))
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
            _heldOutwardLocalNormal = bar.IsFrontBar ? Vector3.forward : Vector3.back;
            _heldHandHalfSpread = bar.HandHalfSpreadM;
            _gripLateralOffsetM = 0f;
            _gripState = PlayerGripState.GrippingHandle;
            bombDolly.SetPlayerCollisionIgnored(_controller, true);
            if (handTarget != null) handTarget.position = clampedWorld;
        }

        private void BeginReleaseAndClearBumper()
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

            if (inputReader.InteractPressedThisFrame)
            {
                if (_gripState == PlayerGripState.GrippingHandle)
                {
                    BeginReleaseAndClearBumper();
                }
                else if (_gripState == PlayerGripState.Free && _hoveredPickup != null && _hoveredPickup.CanInteract(_context))
                {
                    inventory?.TryPickup(_hoveredPickup);
                }
                else if (_gripState == PlayerGripState.Free && _hoveredHandleBar != null && _hoveredHandleBar.CanInteract(_context))
                {
                    BeginGrabHandleBar(_hoveredHandleBar, _hoveredHitWorldPoint);
                }
                else if (_gripState == PlayerGripState.Free && _hoveredInteractable != null && _hoveredInteractable.CanInteract(_context))
                {
                    _hoveredInteractable.OnInteractStart(_context);
                    if (_hoveredInteractable.HoldDurationSec > 0f) _activeHoldInteractable = _hoveredInteractable;
                }
            }

            // Use held item via LMB or Q (suppressed when UI cursor unlocked or holding dolly handle).
            bool allowUse = !_cursorUnlockedByUi && !_cursorUnlockedByUser && _gripState == PlayerGripState.Free;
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
                CurrentPrompt = "[E] Release Handle";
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
            if (Physics.Raycast(ray, out RaycastHit hit, interactRangeM, ~0, QueryTriggerInteraction.Collide))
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
            pivot.transform.localPosition = new Vector3(0.14f, 0.06f, 0.14f);
            _flashlightPivot = pivot.transform;

            _helmetFlashlight = pivot.AddComponent<Light>();
            _helmetFlashlight.type = LightType.Spot;
            _helmetFlashlight.color = new Color(1.0f, 0.94f, 0.80f, 1f);
            _helmetFlashlight.spotAngle = 54f;
            _helmetFlashlight.innerSpotAngle = 28f;
            _helmetFlashlight.range = 22f;
            _helmetFlashlight.intensity = 9.0f;
            _helmetFlashlight.shadows = LightShadows.Soft;
            _flashlightOn = startFlashlightOn;
            _helmetFlashlight.enabled = _flashlightOn;
            _flashlightLagRot = playerCamera.transform.rotation;
        }

        private void EnsureProceduralPlayerAudio()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.loop = false;
            _sfxSource.spatialBlend = 0f;

            _breathSource = gameObject.AddComponent<AudioSource>();
            _breathSource.playOnAwake = false;
            _breathSource.loop = true;
            _breathSource.spatialBlend = 0f;
            _breathSource.volume = 0f;

            const int sr = 22050;
            var rng = new System.Random(3009);

            // Concrete boot step
            int cLen = (int)(sr * 0.11f);
            float[] cBuf = new float[cLen];
            float lp = 0f;
            for (int i = 0; i < cLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.25f);
                cBuf[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 84f) * 0.6f + lp * 0.4f) * Mathf.Exp(-t * 36f), -1f, 1f);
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
