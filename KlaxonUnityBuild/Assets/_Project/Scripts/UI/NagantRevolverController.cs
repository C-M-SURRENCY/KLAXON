using System.Collections.Generic;
using Klaxon.Acoustics;
using Klaxon.AI;
using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Items;
using Klaxon.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.UI
{
    /// <summary>
    /// Crispy sculpted disposable Nagant M1895 7-shot gas-seal revolver (NO RELOADS — toss as junk when empty!):
    /// - Multi-part sculpted blued-steel + walnut + brass model built via WorldItemFactory.BuildNagantM1895Model.
    /// - Direct right-hand EOD glove coupling (GreyboxPlayerArms order 50) + left-hand thumb-cock reach on RMB!
    /// - Authentic indexed 7-chamber cylinder rotation (51.43 deg/shot) with live copper vs fired scorched primers.
    /// - Visible gas-seal forward cylinder slide (+0.014m) sealing against the barrel forcing cone!
    /// - Double-Action tap (0.13s tactile pull) OR RMB thumb-cock Single-Action + crisp ADS sight alignment!
    /// - Second-Order Dynamics recoil flip/shove/roll, weapon sway/turn-lag, walk-bob, sprint tuck, wall-clip pullback.
    /// - Crossed HDR muzzle flash star, tracer line, impact sparks, cordite smoke, and dynamic Rigidbody impulse!
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class NagantRevolverController : MonoBehaviour
    {
        private const float ChamberStepDeg = 360f / 7f;
        private const float ViewmodelScale = 1.18f;

        private sealed class TracerEffect
        {
            public GameObject Go;
            public LineRenderer Line;
            public Material Mat;
            public float Timer;
            public float Duration;
        }

        [SerializeField] private GreyboxPlayerController player;
        [SerializeField] private GreyboxPlayerArms playerArms;
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private PhysicsFeelConfigSO feelConfig;

        private Transform _vmRoot;
        private Transform _modelRoot;
        private Transform _cylinderTransform;
        private Transform _hammerTransform;
        private Transform _triggerTransform;
        private Transform _barrelMuzzle;
        private Transform _gasGapPoint;
        private Renderer[] _brassRimRenderers = new Renderer[7];
        private Renderer[] _primerRenderers = new Renderer[7];
        private Material _livePrimerMat;
        private Material _spentPrimerMat;

        private GameObject _flashStarRoot;
        private Material _flashMat;
        private Light _muzzleFlashLight;
        private ParticleSystem _smokePs;
        private ParticleSystem _gapSmokePs;
        private ParticleSystem _impactSparksPs;
        private readonly List<TracerEffect> _tracers = new List<TracerEffect>(8);
        private Shader _unlitShader;

        // Second-Order Dynamics (zero per-frame GC!)
        private SecondOrderDynamicsFloat _recoilPitchDyn = new SecondOrderDynamicsFloat(5.0f, 0.52f, 1.35f, 0f);
        private SecondOrderDynamicsFloat _recoilKickZDyn = new SecondOrderDynamicsFloat(6.2f, 0.60f, 1.25f, 0f);
        private SecondOrderDynamicsFloat _recoilRollDyn = new SecondOrderDynamicsFloat(4.2f, 0.56f, 1.0f, 0f);
        private SecondOrderDynamicsFloat _recoilYawDyn = new SecondOrderDynamicsFloat(4.6f, 0.58f, 1.0f, 0f);
        private SecondOrderDynamicsFloat _cylinderSlideDyn = new SecondOrderDynamicsFloat(9.2f, 0.70f, 1.0f, 0f);
        private SecondOrderDynamicsFloat _cylinderIndexDyn = new SecondOrderDynamicsFloat(7.8f, 0.64f, 1.15f, 0f);
        private SecondOrderDynamicsFloat _hammerDyn = new SecondOrderDynamicsFloat(11.0f, 0.62f, 1.0f, 0f);
        private SecondOrderDynamicsFloat _triggerDyn = new SecondOrderDynamicsFloat(11.5f, 0.68f, 1.0f, 0f);
        private SecondOrderDynamicsFloat _adsDyn = new SecondOrderDynamicsFloat(4.6f, 0.80f, 0.45f, 0f);
        private SecondOrderDynamicsFloat _inspectTiltDyn = new SecondOrderDynamicsFloat(3.8f, 0.74f, 0.5f, 0f);
        private SecondOrderDynamicsFloat _wallTuckDyn = new SecondOrderDynamicsFloat(5.2f, 0.82f, 0.25f, 0f);
        private SecondOrderDynamicsFloat _equipDyn = new SecondOrderDynamicsFloat(4.2f, 0.76f, 0.35f, 0f);
        private SecondOrderDynamicsVec3 _swayPosDyn = new SecondOrderDynamicsVec3(3.4f, 0.74f, 0.45f, Vector3.zero);
        private SecondOrderDynamicsVec3 _swayRotDyn = new SecondOrderDynamicsVec3(3.6f, 0.72f, 0.45f, Vector3.zero);

        private Texture2D _smokeTex;
        private Texture2D _sparkTex;
        private bool _testAdsOverride;
        private bool _wasEquipped;
        private bool _cockedSingleAction;
        private bool _holdingAds;
        private float _doubleActionDelayTimer = -1f;
        private float _muzzleFlashTimer;
        private float _cooldownTimer;
        private float _inspectHoldTimer;
        private float _leftThumbCockAnimTimer;
        private float _bobPhase;
        private float _lastCamYaw;
        private float _lastCamPitch;
        private Vector3 _lastPlayerPos;
        private bool _haveLastPose;
        private int _lastSyncedRounds = -1;
        private int _displayedCylinderStep;
        private bool _wasInspecting;

        private AudioSource _sfxSrc;
        private AudioClip _boomClip;
        private AudioClip _dryClickClip;
        private AudioClip _cockClickClip;
        private AudioClip _daClickClip;
        private AudioClip _inspectSpinClip;
        private AudioClip _brassTinkClip;

        // Ring-buffered 7.62x38mmR brass shell casings (<= 28 pooled, zero GC spikes)
        private const int ShellPoolSize = 28;
        private readonly GameObject[] _shellPool = new GameObject[ShellPoolSize];
        private readonly Rigidbody[] _shellRbs = new Rigidbody[ShellPoolSize];
        private int _shellCursor;
        private Material _shellBrassMat;
        private SecondOrderDynamicsFloat _emptySwingDyn = new SecondOrderDynamicsFloat(6.5f, 0.55f, 0.9f, 0f);

        public bool IsCockedSingleAction => _cockedSingleAction;
        public bool IsInspecting => _inspectHoldTimer > 0f;
        public bool IsAiming => _holdingAds;
        public float CylinderAngleDeg => _cylinderTransform != null ? _cylinderTransform.localEulerAngles.z : 0f;
        public float CylinderSlideM => _cylinderTransform != null ? _cylinderTransform.localPosition.z - 0.028f : 0f;
        public Transform ViewmodelRoot => _vmRoot;

        private void Awake()
        {
            if (player == null) player = GetComponent<GreyboxPlayerController>() ?? FindAnyObjectByType<GreyboxPlayerController>();
            if (playerArms == null) playerArms = GetComponent<GreyboxPlayerArms>() ?? FindAnyObjectByType<GreyboxPlayerArms>();
            if (inventory == null) inventory = GetComponent<PlayerInventory>() ?? FindAnyObjectByType<PlayerInventory>();
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            EnsureAudio();
            EnsureViewmodel();
            EnsureImpactSparks();
        }

        private void OnDestroy()
        {
            if (_boomClip != null) Destroy(_boomClip);
            if (_dryClickClip != null) Destroy(_dryClickClip);
            if (_cockClickClip != null) Destroy(_cockClickClip);
            if (_daClickClip != null) Destroy(_daClickClip);
            if (_inspectSpinClip != null) Destroy(_inspectSpinClip);
            if (_brassTinkClip != null) Destroy(_brassTinkClip);
            if (_livePrimerMat != null) Destroy(_livePrimerMat);
            if (_spentPrimerMat != null) Destroy(_spentPrimerMat);
            if (_flashMat != null) Destroy(_flashMat);
            if (_shellBrassMat != null) Destroy(_shellBrassMat);
            for (int i = 0; i < ShellPoolSize; i++)
            {
                if (_shellPool[i] != null) Destroy(_shellPool[i]);
            }
            if (_smokeTex != null) Destroy(_smokeTex);
            if (_sparkTex != null) Destroy(_sparkTex);
            for (int i = 0; i < _tracers.Count; i++)
            {
                if (_tracers[i].Go != null) Destroy(_tracers[i].Go);
                if (_tracers[i].Mat != null) Destroy(_tracers[i].Mat);
            }
            _tracers.Clear();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdateTracers(dt);

            if (_cooldownTimer > 0f) _cooldownTimer -= dt;
            if (_leftThumbCockAnimTimer > 0f) _leftThumbCockAnimTimer = Mathf.Max(0f, _leftThumbCockAnimTimer - dt);

            if (_muzzleFlashTimer > 0f)
            {
                _muzzleFlashTimer -= dt;
                float u = Mathf.Clamp01(_muzzleFlashTimer / 0.052f);
                if (_muzzleFlashLight != null)
                {
                    _muzzleFlashLight.enabled = _muzzleFlashTimer > 0f;
                    _muzzleFlashLight.intensity = 34f * u;
                }
                if (_flashStarRoot != null)
                {
                    _flashStarRoot.SetActive(_muzzleFlashTimer > 0f);
                    float sc = Mathf.Lerp(0.45f, 1.15f, u);
                    _flashStarRoot.transform.localScale = Vector3.one * sc;
                }
            }

            bool canShow = inventory != null
                && inventory.ActiveKind == WorldItemKind.NagantRevolver
                && player != null
                && !player.IsHoldingHandle
                && !player.IsDead
                && !player.IsExternalMovementLocked
                && !player.IsSeatedRide;

            if (!canShow)
            {
                _wasEquipped = false;
                _holdingAds = false;
                _doubleActionDelayTimer = -1f;
                _inspectHoldTimer = 0f;
                if (_vmRoot != null && _vmRoot.gameObject.activeSelf) _vmRoot.gameObject.SetActive(false);
                return;
            }

            if (!_wasEquipped)
            {
                _wasEquipped = true;
                _equipDyn.Reset(0f);
                _haveLastPose = false;
                _cockedSingleAction = false;
                _doubleActionDelayTimer = -1f;
                WorldItemPickup fresh = inventory.ActiveItem;
                int freshRounds = fresh != null ? fresh.Charges : 0;
                _displayedCylinderStep = Mathf.Clamp(7 - freshRounds, 0, 6);
                _cylinderIndexDyn.Reset(_displayedCylinderStep * ChamberStepDeg);
                _lastSyncedRounds = -1;
            }

            WorldItemPickup item = inventory.ActiveItem;
            int rounds = item != null ? item.Charges : 0;
            if (rounds != _lastSyncedRounds)
            {
                _lastSyncedRounds = rounds;
                _displayedCylinderStep = Mathf.Clamp(7 - rounds, 0, 6);
                UpdatePrimerStates(rounds);
            }

            // Input handling only when cursor is locked (gameplay active)
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Mouse m = Mouse.current;
                Keyboard kb = Keyboard.current;

                // [R] tilt revolver to inspect brass rims & spent primers!
                bool inspectHeld = kb != null && kb.rKey.isPressed;
                if (inspectHeld)
                {
                    if (!_wasInspecting) PlaySfx(_inspectSpinClip, 0.55f, 1.0f);
                    _inspectHoldTimer = 0.20f;
                }
                else if (_inspectHoldTimer > 0f)
                {
                    _inspectHoldTimer -= dt;
                }
                _wasInspecting = inspectHeld;

                // Hold RMB: thumb-cocks Single-Action on press + aligns rear V-notch with front sight!
                if (!_testAdsOverride)
                {
                    _holdingAds = m != null && m.rightButton.isPressed && _inspectHoldTimer <= 0.05f;
                }
                if (m != null && m.rightButton.wasPressedThisFrame && !_cockedSingleAction && _cooldownTimer <= 0f)
                {
                    _cockedSingleAction = true;
                    _leftThumbCockAnimTimer = 0.22f;
                    PlaySfx(_cockClickClip, 0.80f, Random.Range(0.99f, 1.06f));
                    _cylinderSlideDyn.AddImpulse(0.45f);
                    _recoilPitchDyn.AddImpulse(-35f);
                }

                // Double-action tactile pull timer
                if (_doubleActionDelayTimer > 0f)
                {
                    _doubleActionDelayTimer -= dt;
                    if (_doubleActionDelayTimer <= 0f)
                    {
                        FireOrDryClick(item);
                    }
                }

                // LMB trigger pull
                if (m != null && m.leftButton.wasPressedThisFrame && _cooldownTimer <= 0f && _doubleActionDelayTimer < 0f)
                {
                    if (_cockedSingleAction)
                    {
                        // Single-Action: instant razor-sharp break!
                        FireOrDryClick(item);
                    }
                    else
                    {
                        // Double-Action: ~0.13s progressive squeeze as cylinder seals forward & hammer rises!
                        _doubleActionDelayTimer = 0.13f;
                        PlaySfx(_daClickClip, 0.52f, Random.Range(0.94f, 1.02f));
                    }
                }
            }
            else
            {
                if (!_testAdsOverride) _holdingAds = false;
                _doubleActionDelayTimer = -1f;
            }
        }

        private void LateUpdate()
        {
            if (!_wasEquipped || _vmRoot == null || player == null || player.PlayerCamera == null) return;
            if (!_vmRoot.gameObject.activeSelf) _vmRoot.gameObject.SetActive(true);

            AnimateAndCoupleHands(Time.deltaTime);
        }

        public bool TriggerShotForTest()
        {
            if (inventory == null || inventory.ActiveItem == null || inventory.ActiveKind != WorldItemKind.NagantRevolver) return false;
            return FireOrDryClick(inventory.ActiveItem);
        }

        public void SetAimingForTest(bool ads)
        {
            _testAdsOverride = ads;
            _holdingAds = ads;
        }
        public void SetInspectingForTest(float holdSec) => _inspectHoldTimer = holdSec;

        public void RefreshForEquippedShotTest()
        {
            _wasEquipped = true;
            if (_vmRoot != null) _vmRoot.gameObject.SetActive(true);
            AnimateAndCoupleHands(0.016f);
        }

        private bool FireOrDryClick(WorldItemPickup item)
        {
            _cockedSingleAction = false;
            _doubleActionDelayTimer = -1f;
            _cooldownTimer = 0.25f;

            if (item == null || item.Charges <= 0)
            {
                // Empty 7-round cylinder — NO RELOADS! Pure hollow dry metallic CLICK!
                PlaySfx(_dryClickClip, 0.90f, Random.Range(0.96f, 1.05f));
                _cylinderSlideDyn.AddImpulse(0.24f);
                _hammerDyn.Reset(-30f);
                _recoilPitchDyn.AddImpulse(35f);
                Debug.Log("[KLAXON Nagant] *CLICK* — Cylinder empty (no reloads! Toss as junk doorstop).");
                return false;
            }

            item.ConsumeCharge();
            int remaining = item.Charges;
            _lastSyncedRounds = remaining;
            _displayedCylinderStep = Mathf.Clamp(7 - remaining, 0, 6);
            UpdatePrimerStates(remaining);

            // Snappy mechanical recoil physics!
            float adsMult = _holdingAds ? 0.80f : 1.0f;
            _recoilPitchDyn.AddImpulse(Random.Range(420f, 490f) * adsMult);
            _recoilKickZDyn.AddImpulse(-1.65f * adsMult);
            _recoilRollDyn.AddImpulse(Random.Range(-190f, 190f) * adsMult);
            _recoilYawDyn.AddImpulse(Random.Range(-105f, 105f) * adsMult);
            _cylinderSlideDyn.AddImpulse(0.85f);
            _hammerDyn.Reset(-50f); // Snaps instantly forward toward firing pin!
            _triggerDyn.Reset(28f);

            // Muzzle flash star + light + cordite smoke + barrel gap wisp!
            _muzzleFlashTimer = 0.052f;
            if (_flashStarRoot != null)
            {
                _flashStarRoot.SetActive(true);
                _flashStarRoot.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                _flashStarRoot.transform.localScale = Vector3.one * 1.15f;
            }
            if (_muzzleFlashLight != null)
            {
                _muzzleFlashLight.enabled = true;
                _muzzleFlashLight.intensity = 34f;
            }
            if (_smokePs != null) _smokePs.Emit(11);
            if (_gapSmokePs != null) _gapSmokePs.Emit(4);

            PlaySfx(_boomClip, 1.0f, Random.Range(0.95f, 1.04f));
            TraumaCamera.AddTrauma(0.42f * adsMult);
            player?.TriggerVisualHitStop(0.055f, -3.0f);

            // On final shot #7: dramatically dump all 7 spent 7.62x38mmR brass shells as cylinder swings open!
            if (remaining <= 0)
            {
                EjectSpentBrassBatch(7);
            }

            Camera cam = player != null ? player.PlayerCamera : Camera.main;
            Vector3 origin = cam != null ? cam.transform.position : transform.position + Vector3.up * 1.5f;
            Vector3 fwd = cam != null ? cam.transform.forward : transform.forward;
            float acRadius = feelConfig != null ? feelConfig.nagantAcousticRadiusM : 42.0f;
            AcousticBus.Emit(AcousticEventId.ACT_DOLLY_DROP, origin, acRadius, 1, 1);

            BombDollyController dolly = player != null ? player.BombDolly : FindAnyObjectByType<BombDollyController>();
            if (dolly != null && Vector3.Distance(origin, dolly.transform.position) <= 2.4f)
            {
                dolly.ApplyHeatDelta(feelConfig != null ? feelConfig.nagantNearBombHeatTick : 3.0f);
            }

            // Hitscan raycast + tracer + sparks + physical impulse!
            int mask = ~((1 << KlaxonLayers.Player) | (1 << KlaxonLayers.LocalPlayerBody) | (1 << KlaxonLayers.PlayerFirstPersonArms));
            Vector3 muzzleWorld = _barrelMuzzle != null ? _barrelMuzzle.position : origin + fwd * 0.45f;
            Vector3 tracerEnd = origin + fwd * 48f;

            if (Physics.Raycast(new Ray(origin, fwd), out RaycastHit hit, 48f, mask, QueryTriggerInteraction.Collide))
            {
                tracerEnd = hit.point;
                EmitImpactSparks(hit.point, hit.normal);

                // Crispy physical impulse on any dynamic non-kinematic prop!
                Rigidbody hitRb = hit.rigidbody ?? hit.collider.attachedRigidbody;
                if (hitRb != null && !hitRb.isKinematic)
                {
                    hitRb.WakeUp();
                    hitRb.AddForceAtPosition(fwd * 14f + Vector3.up * 1.8f, hit.point, ForceMode.Impulse);
                }

                GeigerHunterAI hunter = hit.collider.GetComponentInParent<GeigerHunterAI>();
                if (hunter != null)
                {
                    bool headshot = hit.point.y >= hunter.transform.position.y + 1.55f || hit.collider.name.ToLowerInvariant().Contains("head");
                    if (headshot)
                    {
                        hunter.ApplyStun(feelConfig != null ? feelConfig.nagantHeadshotStunSec : 5.5f);
                        hunter.ForceRetreatToVent();
                        Debug.Log("[KLAXON Nagant] HEADSHOT on Geiger Hunter! Stunned 5.5s -> Vent Retreat!");
                    }
                    else
                    {
                        hunter.ApplyStun(feelConfig != null ? feelConfig.nagantBodyStunSec : 3.5f);
                        Debug.Log("[KLAXON Nagant] Body shot on Geiger Hunter — stunned 3.5s!");
                    }
                }
                else
                {
#if ENABLE_FULL_ROSTER
                    WatchmanAI watchman = hit.collider.GetComponentInParent<WatchmanAI>();
                    if (watchman != null)
                    {
                        watchman.ApplyNagantHit(fwd, hit.point);
                    }
                    else
#endif
                    {
                        ManualDoorLeaf door = hit.collider.GetComponentInParent<ManualDoorLeaf>();
                        if (door != null)
                        {
                            door.HunterForceOpen(1f);
                        }
                        else
                        {
                            LootContainer container = hit.collider.GetComponentInParent<LootContainer>();
                            if (container != null && !container.IsOpen)
                            {
                                container.ApplyNetworkOpen();
                            }
                            else
                            {
                                DoorWedgeProp prop = hit.collider.GetComponentInParent<DoorWedgeProp>();
                                if (prop != null) prop.TryMonsterKick(fwd);
                            }
                        }
                    }
                }
            }

            SpawnTracer(muzzleWorld, tracerEnd);
            Debug.Log($"[KLAXON Nagant] BOOM! Remaining rounds: {remaining}/7");
            return true;
        }

        private void AnimateAndCoupleHands(float dt)
        {
            Camera cam = player.PlayerCamera;
            float clampedDt = Mathf.Min(dt, 0.05f);

            // Track camera look delta & player velocity for weapon inertia / sway / walk bob
            Vector3 pPos = player.transform.position;
            float camYaw = cam.transform.eulerAngles.y;
            float camPitch = Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x);
            if (!_haveLastPose)
            {
                _lastCamYaw = camYaw;
                _lastCamPitch = camPitch;
                _lastPlayerPos = pPos;
                _haveLastPose = true;
            }

            float dYaw = Mathf.DeltaAngle(_lastCamYaw, camYaw);
            float dPitch = camPitch - _lastCamPitch;
            float planarSpeed = new Vector3(pPos.x - _lastPlayerPos.x, 0f, pPos.z - _lastPlayerPos.z).magnitude / Mathf.Max(0.001f, clampedDt);
            _lastCamYaw = camYaw;
            _lastCamPitch = camPitch;
            _lastPlayerPos = pPos;

            float speed01 = Mathf.Clamp01(planarSpeed / 5.2f);
            bool sprinting = speed01 > 0.78f && !_holdingAds && _inspectHoldTimer <= 0.05f;
            float ads01 = _adsDyn.Update(clampedDt, _holdingAds ? 1f : 0f);
            float inspect01 = _inspectTiltDyn.Update(clampedDt, _inspectHoldTimer > 0f ? 1f : 0f);
            float equip01 = _equipDyn.Update(clampedDt, 1f);

            // Figure-8 walk bob (reduced during ADS so sights stay crisp!)
            _bobPhase += clampedDt * (2.0f + speed01 * 8.8f);
            float bobScale = Mathf.Lerp(1.0f, 0.22f, ads01);
            float bobX = Mathf.Cos(_bobPhase) * 0.011f * speed01 * bobScale;
            float bobY = Mathf.Abs(Mathf.Sin(_bobPhase)) * 0.015f * speed01 * bobScale;
            float breathY = Mathf.Sin(Time.time * 1.6f) * 0.0028f * (1f - ads01 * 0.65f);

            // Look turn-lag sway via Second-Order Dynamics
            Vector3 swayTarget = new Vector3(
                Mathf.Clamp(-dYaw * 0.0032f, -0.028f, 0.028f),
                Mathf.Clamp(dPitch * 0.0026f, -0.022f, 0.022f),
                0f) * Mathf.Lerp(1f, 0.35f, ads01);
            Vector3 swayOffset = _swayPosDyn.Update(clampedDt, swayTarget);
            Vector3 swayRot = _swayRotDyn.Update(clampedDt, new Vector3(
                Mathf.Clamp(dPitch * 0.85f, -7f, 7f),
                Mathf.Clamp(-dYaw * 0.95f, -9f, 9f),
                Mathf.Clamp(dYaw * 1.1f, -10f, 10f)) * Mathf.Lerp(1f, 0.35f, ads01));

            // Wall-clip pullback SphereCast so the octagonal barrel never pokes through concrete!
            int wallMask = ~((1 << KlaxonLayers.Player) | (1 << KlaxonLayers.LocalPlayerBody) | (1 << KlaxonLayers.PlayerFirstPersonArms));
            float rawWallTuck = 0f;
            if (Physics.SphereCast(cam.transform.position, 0.045f, cam.transform.forward, out RaycastHit wHit, 0.56f, wallMask, QueryTriggerInteraction.Ignore))
            {
                rawWallTuck = Mathf.Clamp01((0.56f - wHit.distance) / 0.34f);
            }
            float wallTuck = _wallTuckDyn.Update(clampedDt, rawWallTuck);

            // Dynamic recoil & mechanical action
            float recoilPitch = _recoilPitchDyn.Update(clampedDt, 0f);
            float recoilKickZ = _recoilKickZDyn.Update(clampedDt, 0f);
            float recoilRoll = _recoilRollDyn.Update(clampedDt, 0f);
            float recoilYaw = _recoilYawDyn.Update(clampedDt, 0f);

            bool tension = _cockedSingleAction || _doubleActionDelayTimer > 0f;
            float daProgress = _doubleActionDelayTimer > 0f ? Mathf.Clamp01(1f - (_doubleActionDelayTimer / 0.13f)) : 0f;

            // Signature Nagant gas-seal forward cylinder slide (+0.014m), OR dramatic swung-open empty cylinder on 0 rounds!
            bool emptyOpen = _lastSyncedRounds == 0;
            float openAmt = _emptySwingDyn.Update(clampedDt, emptyOpen ? 1f : 0f);
            float targetSlide = !emptyOpen && tension ? (0.014f * (_cockedSingleAction ? 1f : daProgress)) : 0f;
            float slideZ = _cylinderSlideDyn.Update(clampedDt, targetSlide);
            float targetCylAngle = _displayedCylinderStep * ChamberStepDeg + (daProgress * ChamberStepDeg * 0.65f);
            float cylAngle = _cylinderIndexDyn.Update(clampedDt, targetCylAngle);
            if (_cylinderTransform != null)
            {
                _cylinderTransform.localPosition = new Vector3(-0.032f * openAmt, 0.022f - 0.012f * openAmt, 0.028f + slideZ);
                _cylinderTransform.localRotation = Quaternion.Euler(0f, 12f * openAmt, cylAngle - 52f * openAmt);
            }

            float targetHammer = _cockedSingleAction ? -54f : (daProgress * -48f);
            float hammerDeg = _hammerDyn.Update(clampedDt, targetHammer);
            if (_hammerTransform != null) _hammerTransform.localRotation = Quaternion.Euler(hammerDeg, 0f, 0f);

            float targetTrigger = _cockedSingleAction ? 12f : (daProgress * 28f);
            float triggerDeg = _triggerDyn.Update(clampedDt, targetTrigger);
            if (_triggerTransform != null) _triggerTransform.localRotation = Quaternion.Euler(triggerDeg, 0f, 0f);

            // Base hip vs crisp ADS (rear V-notch + ivory pip sit at y=+0.0675 in scaled local space -> dead center!)
            Vector3 hipLocal = new Vector3(0.180f, -0.148f, 0.345f);
            Vector3 adsLocal = new Vector3(0f, -0.0675f, 0.275f);
            Vector3 basePos = Vector3.Lerp(hipLocal, adsLocal, ads01);

            Vector3 inspectOffset = new Vector3(-0.145f, 0.055f, -0.055f) * inspect01;
            Vector3 equipOffset = new Vector3(0.04f, -0.22f * (1f - equip01), -0.05f * (1f - equip01));
            Vector3 sprintOffset = sprinting ? new Vector3(0.03f, -0.045f, -0.025f) : Vector3.zero;
            Vector3 wallOffset = new Vector3(-0.025f, -0.045f, -0.125f) * wallTuck;

            Vector3 finalLocalPos = basePos
                + inspectOffset + equipOffset + sprintOffset + wallOffset + swayOffset
                + new Vector3(bobX, -bobY + breathY + (player.IsCrouching ? -0.012f : 0f), recoilKickZ);

            Quaternion finalLocalRot = Quaternion.Euler(
                -recoilPitch + inspect01 * 14f + wallTuck * 36f + (sprinting ? 14f : 0f) + swayRot.x + (1f - equip01) * 32f,
                recoilYaw + inspect01 * -18f + swayRot.y + (sprinting ? -18f : 0f),
                recoilRoll + inspect01 * 16f + (player.IsCrouching ? -6f : 0f) + swayRot.z * 0.65f);

            _vmRoot.position = cam.transform.TransformPoint(finalLocalPos);
            _vmRoot.rotation = cam.transform.rotation * finalLocalRot;

            // Lock the player's actual EOD right glove squarely HIGH on the walnut palm swell (zero floating gap!)
            if (playerArms != null)
            {
                Vector3 rightGripW = _modelRoot.TransformPoint(new Vector3(0.003f, -0.040f, -0.038f));
                Quaternion rightGripRot = _modelRoot.rotation * Quaternion.Euler(19f, 0f, 0f);

                bool cockingWithLeft = _leftThumbCockAnimTimer > 0f;
                Vector3 leftTargetW = _modelRoot.TransformPoint(new Vector3(-0.020f, 0.056f, -0.032f));
                if (cockingWithLeft)
                {
                    float u = Mathf.Sin((_leftThumbCockAnimTimer / 0.22f) * Mathf.PI);
                    Vector3 startL = cam.transform.TransformPoint(new Vector3(-0.24f, -0.26f, 0.40f));
                    leftTargetW = Vector3.Lerp(startL, leftTargetW, Mathf.Clamp01(u * 1.15f));
                }

                playerArms.SetWeaponHandOverride(
                    rightActive: true, rightWorldPos: rightGripW, rightWorldRot: rightGripRot,
                    leftActive: cockingWithLeft, leftWorldPos: leftTargetW,
                    gloveScale: 0.56f, sleeveScale: 0.66f);
            }
        }

        private void UpdatePrimerStates(int rounds)
        {
            // Chambers [0 .. 7 - rounds - 1] have been fired; remaining hold live bright copper primers!
            int firedCount = Mathf.Clamp(7 - rounds, 0, 7);
            for (int i = 0; i < 7; i++)
            {
                if (_brassRimRenderers[i] != null) _brassRimRenderers[i].enabled = true;
                if (_primerRenderers[i] != null)
                {
                    _primerRenderers[i].sharedMaterial = i < firedCount ? _spentPrimerMat : _livePrimerMat;
                }
            }
        }

        private void EnsureViewmodel()
        {
            if (_vmRoot != null) return;
            GameObject root = new GameObject("FP_NagantM1895");
            root.transform.SetParent(transform, false);
            _vmRoot = root.transform;

            Shader litSh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _livePrimerMat = new Material(litSh) { name = "Nagant_LivePrimerMat" };
            _livePrimerMat.SetColor("_BaseColor", new Color(1.0f, 0.62f, 0.26f, 1f));
            _livePrimerMat.SetFloat("_Metallic", 0.65f);
            _livePrimerMat.SetFloat("_Smoothness", 0.66f);

            _spentPrimerMat = new Material(litSh) { name = "Nagant_SpentPrimerMat" };
            _spentPrimerMat.SetColor("_BaseColor", new Color(0.11f, 0.10f, 0.09f, 1f));
            _spentPrimerMat.SetFloat("_Metallic", 0.25f);
            _spentPrimerMat.SetFloat("_Smoothness", 0.12f);

            _smokeTex = BuildSoftCircleTexture(32, 1.8f);
            _sparkTex = BuildSoftCircleTexture(24, 3.2f);

            GameObject model = WorldItemFactory.BuildNagantM1895Model(
                _vmRoot, litSh,
                out _cylinderTransform,
                out _hammerTransform,
                out _triggerTransform,
                out _brassRimRenderers,
                out _primerRenderers,
                out _barrelMuzzle,
                out _gasGapPoint,
                ViewmodelScale,
                disableShadows: true);
            _modelRoot = model.transform;

            // Crossed HDR muzzle flash star quads (triggers Bloom cleanly!)
            _flashStarRoot = new GameObject("MuzzleFlashStar");
            _flashStarRoot.transform.SetParent(_barrelMuzzle, false);
            _flashMat = new Material(_unlitShader) { name = "Nagant_FlashMat" };
            _flashMat.SetColor("_BaseColor", new Color(1.0f, 0.78f, 0.34f, 1f) * 3.2f);
            CreateFlashFin("FinA", _flashStarRoot.transform, new Vector3(0.015f, 0.125f, 0.01f), Quaternion.identity);
            CreateFlashFin("FinB", _flashStarRoot.transform, new Vector3(0.015f, 0.125f, 0.01f), Quaternion.Euler(0f, 0f, 90f));
            CreateFlashFin("FinC", _flashStarRoot.transform, new Vector3(0.012f, 0.088f, 0.01f), Quaternion.Euler(0f, 0f, 45f));
            CreateFlashFin("FinD", _flashStarRoot.transform, new Vector3(0.012f, 0.088f, 0.01f), Quaternion.Euler(0f, 0f, -45f));
            _flashStarRoot.SetActive(false);

            _muzzleFlashLight = _barrelMuzzle.gameObject.AddComponent<Light>();
            _muzzleFlashLight.type = LightType.Point;
            _muzzleFlashLight.color = new Color(1f, 0.76f, 0.38f, 1f);
            _muzzleFlashLight.intensity = 34f;
            _muzzleFlashLight.range = 13f;
            _muzzleFlashLight.shadows = LightShadows.None;
            _muzzleFlashLight.enabled = false;

            // Cordite smoke plume at muzzle + subtle tiny wisp at forcing cone gas gap
            _smokePs = BuildSmokeSystem(_barrelMuzzle.gameObject, 22, 0.045f, 0.14f, 0.45f, 1.6f, _smokeTex);
            if (_gasGapPoint != null) _gapSmokePs = BuildSmokeSystem(_gasGapPoint.gameObject, 8, 0.022f, 0.055f, 0.22f, 0.65f, _smokeTex);

            KlaxonLayers.SetLayerRecursive(root, KlaxonLayers.PlayerFirstPersonArms);
            root.SetActive(false);
        }

        private void CreateFlashFin(string name, Transform parent, Vector3 scale, Quaternion rot)
        {
            GameObject q = GameObject.CreatePrimitive(PrimitiveType.Cube);
            q.name = name;
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.localScale = scale;
            q.transform.localRotation = rot;
            q.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            Renderer r = q.GetComponent<Renderer>();
            r.sharedMaterial = _flashMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static ParticleSystem BuildSmokeSystem(GameObject host, int maxCount, float minSize, float maxSize, float minSpd, float maxSpd, Texture2D circleTex)
        {
            ParticleSystem ps = host.AddComponent<ParticleSystem>();
            var sm = ps.main;
            sm.playOnAwake = false; sm.loop = false; sm.maxParticles = maxCount;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.40f, 1.05f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(minSpd, maxSpd);
            sm.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            sm.startColor = new Color(0.76f, 0.77f, 0.74f, 0.38f);
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.angle = 18f; shape.radius = 0.008f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.84f, 0.82f, 0.78f), 0f), new GradientColorKey(new Color(0.55f, 0.56f, 0.56f), 1f) },
                new[] { new GradientAlphaKey(0.48f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var psr = host.GetComponent<ParticleSystemRenderer>();
            Material savedSmoke = KlaxonVfxMaterials.CorditeSmoke;
            if (savedSmoke != null) psr.sharedMaterial = savedSmoke;
            return ps;
        }

        private void EnsureImpactSparks()
        {
            GameObject go = new GameObject("NagantImpactSparks");
            go.transform.SetParent(transform, false);
            _impactSparksPs = go.AddComponent<ParticleSystem>();
            var m = _impactSparksPs.main;
            m.playOnAwake = false; m.loop = false; m.maxParticles = 40;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(4.2f, 9.5f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.016f, 0.036f);
            m.gravityModifier = 1.6f;
            m.startColor = new Color(1.0f, 0.82f, 0.36f, 1f);
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = _impactSparksPs.emission; em.enabled = false;
            var shape = _impactSparksPs.shape; shape.angle = 38f; shape.radius = 0.018f;
            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.045f;
            psr.lengthScale = 1.8f;
            Material savedSpark = KlaxonVfxMaterials.ImpactSparks;
            if (savedSpark != null) psr.sharedMaterial = savedSpark;
        }

        private static Texture2D BuildSoftCircleTexture(int size, float falloffPow)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float a = Mathf.Pow(1f - r, falloffPow);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private void EmitImpactSparks(Vector3 worldPoint, Vector3 worldNormal)
        {
            if (_impactSparksPs == null) return;
            _impactSparksPs.transform.SetPositionAndRotation(worldPoint + worldNormal * 0.02f, Quaternion.LookRotation(worldNormal));
            _impactSparksPs.Emit(14);
        }

        private void SpawnTracer(Vector3 startWorld, Vector3 endWorld)
        {
            GameObject go = new GameObject("NagantTracer");
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, startWorld);
            lr.SetPosition(1, endWorld);
            lr.startWidth = 0.012f;
            lr.endWidth = 0.004f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            Material baseTracer = KlaxonVfxMaterials.TracerLine;
            Material mat = baseTracer != null ? new Material(baseTracer) : new Material(_unlitShader);
            mat.SetColor("_BaseColor", new Color(1f, 0.86f, 0.48f, 0.95f) * 2.2f);
            lr.material = mat;
            _tracers.Add(new TracerEffect { Go = go, Line = lr, Mat = mat, Timer = 0.055f, Duration = 0.055f });
        }

        private void UpdateTracers(float dt)
        {
            for (int i = _tracers.Count - 1; i >= 0; i--)
            {
                TracerEffect t = _tracers[i];
                t.Timer -= dt;
                if (t.Timer <= 0f || t.Go == null)
                {
                    if (t.Go != null) Destroy(t.Go);
                    if (t.Mat != null) Destroy(t.Mat);
                    _tracers.RemoveAt(i);
                }
                else
                {
                    float a = Mathf.Clamp01(t.Timer / t.Duration);
                    t.Line.startWidth = 0.012f * a;
                    t.Line.endWidth = 0.004f * a;
                }
            }
        }

        private void PlaySfx(AudioClip clip, float vol, float pitch)
        {
            if (_sfxSrc == null || clip == null) return;
            _sfxSrc.pitch = pitch;
            _sfxSrc.PlayOneShot(clip, vol);
        }

        private void EnsureAudio()
        {
            GameObject go = new GameObject("NagantAudio");
            go.transform.SetParent(transform, false);
            _sfxSrc = go.AddComponent<AudioSource>();
            _sfxSrc.playOnAwake = false; _sfxSrc.spatialBlend = 0.2f;
            KlaxonAudioGroups.Route(_sfxSrc, KlaxonAudioChannel.SFX);

            const int sr = 22050;
            var rng = new System.Random(1895);

            // Punchy Nagant M1895 boom: supersonic crack + sub-chest sweep + steel snap + indoor slapback!
            int len = (int)(sr * 0.85f);
            float[] b = new float[len];
            float lp = 0f;
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.22f);
                float subFreq = Mathf.Lerp(118f, 44f, Mathf.Clamp01(t / 0.14f));
                phase += subFreq * Mathf.PI * 2f / sr;
                float crack = n * Mathf.Exp(-t * 42f) * 1.15f;
                float chest = Mathf.Sin(phase) * Mathf.Exp(-t * 10.5f) * 0.92f;
                float steel = Mathf.Sin(t * Mathf.PI * 2f * 1580f) * Mathf.Exp(-t * 26f) * 0.22f;
                float slap = lp * Mathf.Exp(-Mathf.Max(0f, t - 0.11f) * 4.8f) * (t > 0.11f ? 0.42f : 0f);
                b[i] = Mathf.Clamp(crack + chest + steel + slap, -1f, 1f);
            }
            _boomClip = AudioClip.Create("Greybox_NagantBoom", len, 1, sr, false);
            _boomClip.SetData(b, 0);

            // Two-stage full-cock sear click (sharp metallic latch!)
            int cLen = (int)(sr * 0.12f);
            float[] c = new float[cLen];
            for (int i = 0; i < cLen; i++)
            {
                float t = i / (float)sr;
                float tick1 = Mathf.Sin(t * Mathf.PI * 2f * 1850f) * Mathf.Exp(-t * 150f) * 0.6f;
                float t2 = Mathf.Max(0f, t - 0.042f);
                float tick2 = t >= 0.042f ? (Mathf.Sin(t2 * Mathf.PI * 2f * 1120f) * 0.72f + Mathf.Sin(t2 * Mathf.PI * 2f * 2640f) * 0.32f) * Mathf.Exp(-t2 * 110f) : 0f;
                c[i] = Mathf.Clamp(tick1 + tick2, -1f, 1f);
            }
            _cockClickClip = AudioClip.Create("Greybox_NagantCock", cLen, 1, sr, false);
            _cockClickClip.SetData(c, 0);

            // Double-action ratchet whir/seal slide
            int daLen = (int)(sr * 0.11f);
            float[] da = new float[daLen];
            for (int i = 0; i < daLen; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.09f) * Mathf.PI) * 0.55f;
                float teeth = Mathf.Sin(t * Mathf.PI * 2f * 72f) > 0.4f ? 1f : 0f;
                da[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 1420f) * 0.5f + teeth * 0.3f) * env, -1f, 1f);
            }
            _daClickClip = AudioClip.Create("Greybox_NagantDA", daLen, 1, sr, false);
            _daClickClip.SetData(da, 0);

            // Hollow metallic empty striker CLICK
            int dLen = (int)(sr * 0.085f);
            float[] d = new float[dLen];
            for (int i = 0; i < dLen; i++)
            {
                float t = i / (float)sr;
                d[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 1920f) * 0.75f + Mathf.Sin(t * Mathf.PI * 2f * 3140f) * 0.25f) * Mathf.Exp(-t * 140f), -1f, 1f);
            }
            _dryClickClip = AudioClip.Create("Greybox_NagantDryClick", dLen, 1, sr, false);
            _dryClickClip.SetData(d, 0);

            // Subtle brass inspect rattle
            int rLen = (int)(sr * 0.18f);
            float[] rr = new float[rLen];
            for (int i = 0; i < rLen; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                rr[i] = Mathf.Clamp((Mathf.Sin(t * Mathf.PI * 2f * 2420f) * 0.25f + n * 0.18f) * Mathf.Exp(-t * 24f), -1f, 1f);
            }
            _inspectSpinClip = AudioClip.Create("Greybox_NagantInspect", rLen, 1, sr, false);
            _inspectSpinClip.SetData(rr, 0);

            // Tumbling 7.62x38mmR brass shell tink cascade on concrete!
            int bLen = (int)(sr * 0.34f);
            float[] bt = new float[bLen];
            for (int i = 0; i < bLen; i++)
            {
                float t = i / (float)sr;
                float p1 = (Mathf.Sin(t * Mathf.PI * 2f * 4120f) * 0.45f + Mathf.Sin(t * Mathf.PI * 2f * 6180f) * 0.28f) * Mathf.Exp(-t * 48f);
                float t2 = Mathf.Max(0f, t - 0.09f);
                float p2 = t >= 0.09f ? (Mathf.Sin(t2 * Mathf.PI * 2f * 4580f) * 0.38f + Mathf.Sin(t2 * Mathf.PI * 2f * 6820f) * 0.22f) * Mathf.Exp(-t2 * 54f) : 0f;
                float t3 = Mathf.Max(0f, t - 0.19f);
                float p3 = t >= 0.19f ? Mathf.Sin(t3 * Mathf.PI * 2f * 4320f) * 0.26f * Mathf.Exp(-t3 * 64f) : 0f;
                bt[i] = Mathf.Clamp(p1 + p2 + p3, -1f, 1f);
            }
            _brassTinkClip = AudioClip.Create("Greybox_NagantBrassTink", bLen, 1, sr, false);
            _brassTinkClip.SetData(bt, 0);
        }

        private void EjectSpentBrassBatch(int count)
        {
            if (_cylinderTransform == null || player == null) return;
            if (_shellBrassMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _shellBrassMat = new Material(sh);
                _shellBrassMat.SetColor("_BaseColor", new Color(0.95f, 0.76f, 0.22f, 1f));
                _shellBrassMat.SetFloat("_Metallic", 0.85f);
                _shellBrassMat.SetFloat("_Smoothness", 0.68f);
            }

            Vector3 ejectPos = _cylinderTransform.position - _cylinderTransform.right * 0.06f;
            Vector3 leftDir = -player.transform.right;
            for (int k = 0; k < count; k++)
            {
                int slot = _shellCursor % ShellPoolSize;
                _shellCursor++;
                if (_shellPool[slot] == null)
                {
                    GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    shell.name = $"NagantShell_{slot}";
                    shell.transform.localScale = new Vector3(0.011f, 0.018f, 0.011f);
                    shell.GetComponent<Renderer>().sharedMaterial = _shellBrassMat;
                    Rigidbody rb = shell.AddComponent<Rigidbody>();
                    rb.mass = 0.015f;
                    rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
                    _shellPool[slot] = shell;
                    _shellRbs[slot] = rb;
                }

                GameObject s = _shellPool[slot];
                Rigidbody srb = _shellRbs[slot];
                s.SetActive(true);
                s.transform.SetPositionAndRotation(
                    ejectPos + Random.insideUnitSphere * 0.03f,
                    Random.rotation);
                srb.linearVelocity = Vector3.zero;
                srb.angularVelocity = Vector3.zero;
                srb.AddForce(leftDir * Random.Range(0.9f, 2.0f) + Vector3.up * Random.Range(0.4f, 1.3f) + Random.insideUnitSphere * 0.45f, ForceMode.VelocityChange);
                srb.AddTorque(Random.insideUnitSphere * 18f, ForceMode.VelocityChange);
            }

            PlaySfx(_brassTinkClip, 0.78f, Random.Range(0.94f, 1.08f));
        }
    }
}
