using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Player
{
    /// <summary>
    /// Blocky first-person EOD suit arms, gloves, and Lethal Company-style held item display.
    /// Every item picked up appears physically in the right hand (or cradled in both hands for
    /// 2-hand items like Telemetry Core / CO2 Extinguisher) with walk/sprint sway, turn lag,
    /// equip-raise animation, and pour/use tilt. Locks directly onto the dolly bar when gripping.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class GreyboxPlayerArms : MonoBehaviour
    {
        [Header("Arm Rig (Optional — auto-built if missing)")]
        [SerializeField] private Transform leftArmVisual;
        [SerializeField] private Transform rightArmVisual;
        [SerializeField] private Transform leftHandVisual;
        [SerializeField] private Transform rightHandVisual;
        [SerializeField] private Camera playerCamera;

        [Header("Idle First-Person Pose (camera local space)")]
        [SerializeField] private Vector3 leftIdleHandLocal = new Vector3(-0.33f, -0.28f, 0.46f);
        [SerializeField] private Vector3 rightIdleHandLocal = new Vector3(0.32f, -0.25f, 0.45f);
        [SerializeField] private Vector3 rightCarryItemLocal = new Vector3(0.28f, -0.18f, 0.52f);
        [SerializeField] private Vector3 twoHandLeftLocal = new Vector3(-0.21f, -0.20f, 0.50f);
        [SerializeField] private Vector3 twoHandRightLocal = new Vector3(0.21f, -0.20f, 0.50f);
        [SerializeField] private Vector3 leftShoulderLocal = new Vector3(-0.30f, -0.34f, 0.12f);
        [SerializeField] private Vector3 rightShoulderLocal = new Vector3(0.30f, -0.34f, 0.12f);
        [SerializeField] private float armThickness = 0.155f;
        [SerializeField] private float handSize = 0.165f;
        private Transform _leftCuffVisual;
        private Transform _rightCuffVisual;

        private bool _isGrippingDolly;
        private Vector3 _gripLeftWorld;
        private Vector3 _gripRightWorld;
        private float _bobPhase;
        private float _moveSpeed01;
        private float _pourAnimTimer;
        private float _strain01;
        private float _strainArmDropM = 0.045f;

        // Second-Order Dynamics for weighty viewmodel feel (zero GC!)
        private SecondOrderDynamicsVec3 _leftHandDyn;
        private SecondOrderDynamicsVec3 _rightHandDyn;
        private SecondOrderDynamicsVec3 _itemPosDyn;
        private bool _dynReady;
        private bool _preInteractHover;
        private Vector3 _preInteractWorldPt;
        private float _crouchDipM;
        private float _landCrunchM;
        private bool _visualFreeze;

        // Ritual gesture timers ([V] crew micro-rituals)
        private float _slapAnimTimer;
        private float _tapGlassAnimTimer;
        private float _knockAnimTimer;
        private float _saluteAnimTimer;

        // Expressive Dolly Arm IK Juice + One-Handed Flashlight Push Mode
        private float _dollyAccelNorm;
        private float _dollyPivotInput;
        private bool _dollyBrakeHeld;
        private bool _dollyOneHandFlashlight;
        private float _dollySpeedMps;
        private SecondOrderDynamicsFloat _shoulderHeaveDyn = new SecondOrderDynamicsFloat(3.6f, 0.72f, 0.8f, 0f);
        private SecondOrderDynamicsFloat _wristTwistDyn = new SecondOrderDynamicsFloat(4.8f, 0.68f, 1.0f, 0f);
        private GameObject _cartFlashlightProp;

        // Expressive external weapon grip override (used by NagantRevolverController at order 20)
        private bool _extRightActive;
        private Vector3 _extRightWorldPos;
        private Quaternion _extRightWorldRot = Quaternion.identity;
        private bool _extHasRightRot;
        private bool _extLeftActive;
        private Vector3 _extLeftWorldPos;
        private float _extGloveScale = 1f;
        private float _extSleeveScale = 1f;
        private Vector3 _extRightShoulderLocal = new Vector3(0.28f, -0.34f, 0.08f);

        // First-person held item prop state
        private WorldItemKind _heldKind = WorldItemKind.None;
        private bool _heldIsTwoHand;
        private int _heldCharges = 1;
        private float _equipRaise01 = 1f;
        private Vector2 _turnLag;
        private Vector2 _smoothedTurnLag;
        private Transform _heldPropRoot;
        private Renderer _heldPropRenderer;
        private Renderer _heldPropAccentRenderer;
        private Transform _heldPropAccent;

        private void Awake()
        {
            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>();
            }

            EnsureArmVisuals();
        }

        public void SetCamera(Camera cam)
        {
            playerCamera = cam;
            EnsureArmVisuals();
        }

        public void SetSleeveTint(Color suitColor)
        {
            var mpb = new MaterialPropertyBlock();
            int baseId = Shader.PropertyToID("_BaseColor");
            int colId = Shader.PropertyToID("_Color");
            if (leftArmVisual != null)
            {
                Renderer r = leftArmVisual.GetComponent<Renderer>();
                if (r != null)
                {
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor(baseId, suitColor);
                    mpb.SetColor(colId, suitColor);
                    r.SetPropertyBlock(mpb);
                }
            }

            if (rightArmVisual != null)
            {
                Renderer r = rightArmVisual.GetComponent<Renderer>();
                if (r != null)
                {
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor(baseId, suitColor);
                    mpb.SetColor(colId, suitColor);
                    r.SetPropertyBlock(mpb);
                }
            }
        }

        public void EnforceArmsLayer()
        {
            if (leftArmVisual != null) leftArmVisual.gameObject.layer = KlaxonLayers.PlayerFirstPersonArms;
            if (rightArmVisual != null) rightArmVisual.gameObject.layer = KlaxonLayers.PlayerFirstPersonArms;
            if (leftHandVisual != null) leftHandVisual.gameObject.layer = KlaxonLayers.PlayerFirstPersonArms;
            if (rightHandVisual != null) rightHandVisual.gameObject.layer = KlaxonLayers.PlayerFirstPersonArms;
            if (_leftCuffVisual != null) _leftCuffVisual.gameObject.layer = KlaxonLayers.PlayerFirstPersonArms;
            if (_rightCuffVisual != null) _rightCuffVisual.gameObject.layer = KlaxonLayers.PlayerFirstPersonArms;
        }

        public void SetMovementBob(float normalizedSpeed)
        {
            _moveSpeed01 = Mathf.Clamp01(normalizedSpeed);
        }

        public void AddLookTurnLag(float yawDeltaDeg, float pitchDeltaDeg)
        {
            _turnLag.x = Mathf.Clamp(_turnLag.x - yawDeltaDeg * 0.0045f, -0.045f, 0.045f);
            _turnLag.y = Mathf.Clamp(_turnLag.y + pitchDeltaDeg * 0.0035f, -0.035f, 0.035f);
        }

        public void TriggerPourAnimation()
        {
            _pourAnimTimer = 0.55f;
        }

        public void TriggerSlapAnim() => _slapAnimTimer = 0.34f;
        public void TriggerTapGlassAnim() => _tapGlassAnimTimer = 0.30f;
        public void TriggerKnockAnim() => _knockAnimTimer = 0.44f;
        public void TriggerSaluteAnim() => _saluteAnimTimer = 0.85f;

        public void SetPreInteractReach(bool hovering, Vector3 worldTarget)
        {
            _preInteractHover = hovering;
            _preInteractWorldPt = worldTarget;
        }

        public void SetCrouchAndLandImpulse(bool crouching, float landImpact01)
        {
            _crouchDipM = crouching ? 0.032f : 0f;
            if (landImpact01 > 0.05f && _dynReady)
            {
                _rightHandDyn.AddImpulse(Vector3.down * (landImpact01 * 1.35f));
                _leftHandDyn.AddImpulse(Vector3.down * (landImpact01 * 1.15f));
                _landCrunchM = Mathf.Max(_landCrunchM, landImpact01 * 0.045f);
            }
        }

        public void SetVisualHitStopFrozen(bool frozen)
        {
            _visualFreeze = frozen;
        }

        public void SetHeldItemVisual(WorldItemKind kind, int charges, bool replayEquipAnim = true)
        {
            bool changed = kind != _heldKind || replayEquipAnim;
            _heldKind = kind;
            _heldCharges = charges;
            _heldIsTwoHand = kind == WorldItemKind.TelemetryCore || kind == WorldItemKind.Co2Extinguisher;
            if (changed)
            {
                _equipRaise01 = 0f;
            }

            EnsureHeldPropVisual();
            ApplyHeldPropAppearance();
        }

        public void SetDollyGripTargets(bool gripping, Vector3 leftHandWorld, Vector3 rightHandWorld)
        {
            _isGrippingDolly = gripping;
            _gripLeftWorld = leftHandWorld;
            _gripRightWorld = rightHandWorld;
        }

        public void SetDollyArmJuice(float accelNorm, float pivotInput, bool handbrakeHeld, bool oneHandFlashlight, float dollySpeedMps)
        {
            _dollyAccelNorm = accelNorm;
            _dollyPivotInput = pivotInput;
            _dollyBrakeHeld = handbrakeHeld;
            _dollyOneHandFlashlight = oneHandFlashlight;
            _dollySpeedMps = dollySpeedMps;
        }

        public void SetWeaponHandOverride(
            bool rightActive, Vector3 rightWorldPos, Quaternion rightWorldRot,
            bool leftActive, Vector3 leftWorldPos,
            float gloveScale = 0.60f, float sleeveScale = 0.72f)
        {
            _extRightActive = rightActive;
            _extRightWorldPos = rightWorldPos;
            _extRightWorldRot = rightWorldRot;
            _extHasRightRot = rightActive;
            _extLeftActive = leftActive;
            _extLeftWorldPos = leftWorldPos;
            _extGloveScale = gloveScale;
            _extSleeveScale = sleeveScale;
        }

        public void SetStrain(float strain01, float maxArmDropM)
        {
            _strain01 = Mathf.Clamp01(strain01);
            _strainArmDropM = Mathf.Max(0f, maxArmDropM);
        }

        private void LateUpdate()
        {
            if (playerCamera == null)
            {
                return;
            }

            EnsureArmVisuals();
            EnsureHeldPropVisual();

            float dt = _visualFreeze ? 0f : Time.deltaTime;
            if (!_dynReady)
            {
                _leftHandDyn = new SecondOrderDynamicsVec3(4.2f, 0.78f, 0.55f, leftIdleHandLocal);
                _rightHandDyn = new SecondOrderDynamicsVec3(4.0f, 0.74f, 0.65f, rightIdleHandLocal);
                _itemPosDyn = new SecondOrderDynamicsVec3(3.4f, 0.68f, 0.80f, Vector3.zero);
                _dynReady = true;
            }

            _equipRaise01 = Mathf.MoveTowards(_equipRaise01, 1f, dt * 4.6f);
            _turnLag = Vector2.Lerp(_turnLag, Vector2.zero, Mathf.Clamp01(dt * 9f));
            _smoothedTurnLag = Vector2.Lerp(_smoothedTurnLag, _turnLag, Mathf.Clamp01(dt * 12f));
            _landCrunchM = Mathf.MoveTowards(_landCrunchM, 0f, dt * 0.28f);

            if (_pourAnimTimer > 0f) _pourAnimTimer = Mathf.Max(0f, _pourAnimTimer - dt);
            if (_slapAnimTimer > 0f) _slapAnimTimer = Mathf.Max(0f, _slapAnimTimer - dt);
            if (_tapGlassAnimTimer > 0f) _tapGlassAnimTimer = Mathf.Max(0f, _tapGlassAnimTimer - dt);
            if (_knockAnimTimer > 0f) _knockAnimTimer = Mathf.Max(0f, _knockAnimTimer - dt);
            if (_saluteAnimTimer > 0f) _saluteAnimTimer = Mathf.Max(0f, _saluteAnimTimer - dt);

            _bobPhase += dt * (3.8f + _moveSpeed01 * 7.2f);
            float bobX = Mathf.Cos(_bobPhase) * 0.016f * _moveSpeed01;
            float bobY = Mathf.Abs(Mathf.Sin(_bobPhase)) * 0.024f * _moveSpeed01;
            float raiseDrop = (1f - Mathf.SmoothStep(0f, 1f, _equipRaise01)) * 0.24f;
            Vector3 sway = new Vector3(_smoothedTurnLag.x, _smoothedTurnLag.y - _crouchDipM - _landCrunchM, 0f);

            Vector3 leftShoulderW = playerCamera.transform.TransformPoint(leftShoulderLocal + Vector3.down * (_isGrippingDolly ? _strain01 * _strainArmDropM : 0f));
            Vector3 rightShoulderPosL = _extRightActive ? _extRightShoulderLocal : rightShoulderLocal;
            Vector3 rightShoulderW = playerCamera.transform.TransformPoint(rightShoulderPosL + Vector3.down * (_isGrippingDolly ? _strain01 * _strainArmDropM : 0f));

            Vector3 leftTargetW;
            Vector3 rightTargetW;

            if (_isGrippingDolly)
            {
                // Expressive locked hand-to-handle IK with SecondOrder shoulder heave, wrist brace, and palm tremor!
                float heaveZ = _shoulderHeaveDyn.Update(dt, Mathf.Clamp(_dollyAccelNorm * 0.045f, -0.04f, 0.07f) + (_dollyBrakeHeld ? -0.035f : 0f));
                float twist = _wristTwistDyn.Update(dt, _dollyPivotInput * 0.045f);
                leftShoulderW += playerCamera.transform.forward * heaveZ;
                rightShoulderW += playerCamera.transform.forward * heaveZ + playerCamera.transform.right * twist;

                float speedVib = Mathf.Clamp01(_dollySpeedMps / 2.6f) * 0.0045f;
                float tremorAmt = _strain01 * _strain01 * 0.006f + speedVib;
                Vector3 tremor = new Vector3(
                    Mathf.Sin(Time.time * 31f) * tremorAmt,
                    Mathf.Cos(Time.time * 37f) * tremorAmt,
                    0f);

                // Primary (right) hand ALWAYS stays clamped tightly to the dolly bar!
                rightTargetW = _gripRightWorld - tremor;

                if (_dollyOneHandFlashlight)
                {
                    // ONE-HANDED PUSH MODE: off-hand aims buyable SovietFlashlight forward along camera look!
                    leftTargetW = playerCamera.transform.TransformPoint(new Vector3(-0.28f, -0.18f, 0.50f) + sway * 0.6f);
                    EnsureCartFlashlightProp();
                    if (_cartFlashlightProp != null)
                    {
                        _cartFlashlightProp.SetActive(true);
                        _cartFlashlightProp.transform.SetPositionAndRotation(
                            leftTargetW + playerCamera.transform.forward * 0.08f,
                            playerCamera.transform.rotation * Quaternion.Euler(90f, 0f, 0f));
                    }
                }
                else
                {
                    leftTargetW = _gripLeftWorld + tremor;
                    if (_cartFlashlightProp != null) _cartFlashlightProp.SetActive(false);
                }

                // Brief glass-tap flick while gripping if player hits [V] on stuck handlebar needle.
                if (_tapGlassAnimTimer > 0f)
                {
                    float tap = Mathf.Sin((_tapGlassAnimTimer / 0.30f) * Mathf.PI * 2f);
                    rightTargetW += playerCamera.transform.right * -0.14f * Mathf.Abs(tap) + playerCamera.transform.up * 0.06f * Mathf.Max(0f, tap);
                }

                if (_heldPropRoot != null) _heldPropRoot.gameObject.SetActive(false);
            }
            else
            {
                if (_cartFlashlightProp != null) _cartFlashlightProp.SetActive(false);
                Vector3 pourOffset = Vector3.zero;
                float pourTilt = 0f;
                if (_pourAnimTimer > 0f)
                {
                    float t = Mathf.Sin((_pourAnimTimer / 0.55f) * Mathf.PI);
                    pourOffset = new Vector3(-0.14f * t, 0.14f * t, 0.26f * t);
                    pourTilt = 52f * t;
                }

                Vector3 ritualOffset = Vector3.zero;
                if (_slapAnimTimer > 0f)
                {
                    float s = Mathf.Sin((_slapAnimTimer / 0.34f) * Mathf.PI);
                    ritualOffset += new Vector3(-0.16f * s, 0.08f * s, 0.36f * s);
                }
                else if (_tapGlassAnimTimer > 0f)
                {
                    float tp = Mathf.Abs(Mathf.Sin((_tapGlassAnimTimer / 0.30f) * Mathf.PI * 2f));
                    ritualOffset += new Vector3(-0.10f * tp, 0.09f * tp, 0.24f * tp);
                }
                else if (_knockAnimTimer > 0f)
                {
                    float k = Mathf.Abs(Mathf.Sin((_knockAnimTimer / 0.44f) * Mathf.PI * 2f));
                    ritualOffset += new Vector3(-0.08f * k, 0.10f * k, 0.30f * k);
                }
                else if (_saluteAnimTimer > 0f)
                {
                    float sl = Mathf.Sin(Mathf.Clamp01(_saluteAnimTimer / 0.85f) * Mathf.PI);
                    ritualOffset += new Vector3(-0.18f * sl, 0.34f * sl, -0.06f * sl);
                }

                // Subtle pre-interaction hand lift/reach toward hovered [E] interactable within 3.4m
                Vector3 preReachLocal = Vector3.zero;
                if (_preInteractHover && _pourAnimTimer <= 0f && _slapAnimTimer <= 0f && _knockAnimTimer <= 0f && _saluteAnimTimer <= 0f)
                {
                    Vector3 toLocal = playerCamera.transform.InverseTransformPoint(_preInteractWorldPt);
                    float dist = toLocal.magnitude;
                    if (dist <= 3.45f)
                    {
                        float w = Mathf.Lerp(0.08f, 0.02f, Mathf.Clamp01(dist / 3.45f));
                        preReachLocal = new Vector3(Mathf.Clamp(toLocal.x * 0.04f, -0.05f, 0.05f), w * 0.9f, w * 1.4f);
                    }
                }

                bool isNagant = _heldKind == WorldItemKind.NagantRevolver;
                bool hasItem = _heldKind != WorldItemKind.None && !isNagant;
                Vector3 desiredLeftLocal;
                Vector3 desiredRightLocal;
                if (hasItem && _heldIsTwoHand)
                {
                    desiredLeftLocal = twoHandLeftLocal + new Vector3(bobX * 0.6f, -bobY * 0.8f - raiseDrop, 0f) + sway + preReachLocal * 0.5f;
                    desiredRightLocal = twoHandRightLocal + new Vector3(bobX * 0.6f, -bobY * 0.8f - raiseDrop, 0f) + sway + preReachLocal * 0.5f + ritualOffset * 0.4f;
                }
                else if (isNagant)
                {
                    // Keep idle left hand naturally tucked down out of screen center while wielding the revolver!
                    desiredLeftLocal = new Vector3(-0.36f, -0.74f, 0.20f);
                    desiredRightLocal = rightCarryItemLocal + sway;
                }
                else
                {
                    desiredLeftLocal = leftIdleHandLocal + new Vector3(bobX, -bobY, 0f) + sway * 0.5f;
                    Vector3 baseR = hasItem ? rightCarryItemLocal : rightIdleHandLocal;
                    desiredRightLocal = baseR + new Vector3(-bobX * 0.85f, -bobY - raiseDrop, 0f) + sway + pourOffset + ritualOffset + preReachLocal;
                }

                Vector3 solvedLeft = _leftHandDyn.Update(dt, desiredLeftLocal);
                Vector3 solvedRight = _rightHandDyn.Update(dt, desiredRightLocal);
                leftTargetW = _extLeftActive ? _extLeftWorldPos : playerCamera.transform.TransformPoint(solvedLeft);
                rightTargetW = _extRightActive ? _extRightWorldPos : playerCamera.transform.TransformPoint(solvedRight);

                if (_heldPropRoot != null)
                {
                    _heldPropRoot.gameObject.SetActive(hasItem);
                    if (hasItem)
                    {
                        Vector3 rawPropW = _heldIsTwoHand
                            ? (leftTargetW + rightTargetW) * 0.5f + playerCamera.transform.forward * 0.08f
                            : rightTargetW + playerCamera.transform.up * 0.07f + playerCamera.transform.forward * 0.06f;
                        Vector3 rawPropLocal = playerCamera.transform.InverseTransformPoint(rawPropW);
                        Vector3 solvedPropLocal = _itemPosDyn.Update(dt, rawPropLocal);
                        _heldPropRoot.position = playerCamera.transform.TransformPoint(solvedPropLocal);
                        _heldPropRoot.rotation = playerCamera.transform.rotation * Quaternion.Euler(pourTilt, 0f, _smoothedTurnLag.x * 180f);
                    }
                }
            }

            float useLeftGlove = _extLeftActive ? _extGloveScale : 1f;
            float useRightGlove = _extRightActive ? _extGloveScale : 1f;
            float useLeftSleeve = _extLeftActive ? _extSleeveScale : 1f;
            float useRightSleeve = _extRightActive ? _extSleeveScale : 1f;

            UpdateLimb(leftArmVisual, leftHandVisual, _leftCuffVisual, leftShoulderW, leftTargetW, useLeftSleeve, useLeftGlove, null);
            UpdateLimb(rightArmVisual, rightHandVisual, _rightCuffVisual, rightShoulderW, rightTargetW, useRightSleeve, useRightGlove, _extHasRightRot ? _extRightWorldRot : (Quaternion?)null);

            _extRightActive = false;
            _extHasRightRot = false;
            _extLeftActive = false;
            _extGloveScale = 1f;
            _extSleeveScale = 1f;
        }

        private void UpdateLimb(Transform sleeve, Transform glove, Transform cuff, Vector3 shoulderWorld, Vector3 handWorld, float sleeveScaleMult = 1f, float gloveScaleMult = 1f, Quaternion? gloveRotOverride = null)
        {
            Vector3 delta = handWorld - shoulderWorld;
            float length = Mathf.Max(0.16f, delta.magnitude);
            Vector3 dir = delta.sqrMagnitude > 0.0001f ? delta.normalized : playerCamera.transform.forward;
            Quaternion rot = Quaternion.LookRotation(dir, playerCamera.transform.up);

            if (sleeve != null)
            {
                float sThick = armThickness * sleeveScaleMult;
                sleeve.position = shoulderWorld + dir * (length * 0.48f);
                sleeve.rotation = rot;
                sleeve.localScale = new Vector3(sThick, sThick, length * 0.90f);
            }

            if (cuff != null)
            {
                float cThick = armThickness * sleeveScaleMult * 1.09f;
                cuff.position = handWorld - dir * 0.075f;
                cuff.rotation = rot;
                cuff.localScale = new Vector3(cThick, cThick, 0.055f);
            }

            if (glove != null)
            {
                float gSize = handSize * gloveScaleMult;
                glove.position = handWorld;
                glove.rotation = gloveRotOverride ?? rot;
                glove.localScale = gloveRotOverride.HasValue
                    ? new Vector3(gSize * 0.72f, gSize * 0.82f, gSize * 0.88f)
                    : new Vector3(gSize * 0.94f, gSize * 0.96f, gSize * 1.12f);
            }
        }

        private void EnsureCartFlashlightProp()
        {
            if (_cartFlashlightProp != null) return;
            GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = "FP_OffhandFlashlight";
            Destroy(cyl.GetComponent<Collider>());
            cyl.transform.SetParent(transform, false);
            cyl.transform.localScale = new Vector3(0.065f, 0.13f, 0.065f);
            cyl.GetComponent<Renderer>().sharedMaterial = CreateBlockyMaterial("OffhandTorch", new Color(0.24f, 0.26f, 0.20f, 1f));
            cyl.layer = KlaxonLayers.PlayerFirstPersonArms;
            _cartFlashlightProp = cyl;
        }

        private void EnsureHeldPropVisual()
        {
            if (_heldPropRoot != null) return;
            GameObject root = new GameObject("FP_HeldItemProp");
            root.transform.SetParent(transform, false);
            _heldPropRoot = root.transform;

            Transform body = CreateBlockPart("Body", root.transform, CreateBlockyMaterial("HeldItemBody", Color.gray));
            _heldPropRenderer = body.GetComponent<Renderer>();

            Transform accent = CreateBlockPart("Accent", root.transform, CreateBlockyMaterial("HeldItemAccent", Color.yellow));
            _heldPropAccent = accent;
            _heldPropAccentRenderer = accent.GetComponent<Renderer>();
            root.SetActive(false);
        }

        private void ApplyHeldPropAppearance()
        {
            if (_heldPropRenderer == null || _heldPropAccent == null || _heldPropAccentRenderer == null) return;
            if (_heldKind == WorldItemKind.None || _heldKind == WorldItemKind.NagantRevolver)
            {
                _heldPropRoot?.gameObject.SetActive(false);
                return;
            }

            Color mainCol;
            Color accCol;
            Vector3 mainScale;
            Vector3 accScale;
            Vector3 accLocalPos;

            switch (_heldKind)
            {
                case WorldItemKind.Canteen:
                    mainCol = _heldCharges > 0 ? new Color(0.18f, 0.56f, 0.72f, 1f) : new Color(0.28f, 0.32f, 0.34f, 1f);
                    accCol = new Color(0.75f, 0.78f, 0.74f, 1f);
                    mainScale = new Vector3(0.14f, 0.19f, 0.09f);
                    accScale = new Vector3(0.055f, 0.055f, 0.055f);
                    accLocalPos = new Vector3(0f, 0.12f, 0f);
                    break;
                case WorldItemKind.SignalFlare:
                    mainCol = new Color(0.84f, 0.18f, 0.14f, 1f);
                    accCol = new Color(0.95f, 0.78f, 0.22f, 1f);
                    mainScale = new Vector3(0.055f, 0.28f, 0.055f);
                    accScale = new Vector3(0.062f, 0.05f, 0.062f);
                    accLocalPos = new Vector3(0f, 0.12f, 0f);
                    break;
                case WorldItemKind.WindUpTimer:
                    mainCol = new Color(0.72f, 0.68f, 0.52f, 1f);
                    accCol = new Color(0.16f, 0.16f, 0.18f, 1f);
                    mainScale = new Vector3(0.12f, 0.14f, 0.07f);
                    accScale = new Vector3(0.08f, 0.08f, 0.02f);
                    accLocalPos = new Vector3(0f, 0f, -0.04f);
                    break;
                case WorldItemKind.WheelGrease:
                    mainCol = new Color(0.28f, 0.32f, 0.22f, 1f);
                    accCol = new Color(0.92f, 0.68f, 0.16f, 1f);
                    mainScale = new Vector3(0.14f, 0.18f, 0.14f);
                    accScale = new Vector3(0.15f, 0.04f, 0.15f);
                    accLocalPos = new Vector3(0f, 0.03f, 0f);
                    break;
                case WorldItemKind.CoolantPatch:
                    mainCol = new Color(0.22f, 0.76f, 0.68f, 1f);
                    accCol = new Color(0.86f, 0.94f, 0.92f, 1f);
                    mainScale = new Vector3(0.16f, 0.14f, 0.04f);
                    accScale = new Vector3(0.08f, 0.08f, 0.05f);
                    accLocalPos = Vector3.zero;
                    break;
                case WorldItemKind.Co2Extinguisher:
                    mainCol = new Color(0.78f, 0.14f, 0.12f, 1f);
                    accCol = new Color(0.14f, 0.14f, 0.16f, 1f);
                    mainScale = new Vector3(0.18f, 0.42f, 0.18f);
                    accScale = new Vector3(0.07f, 0.07f, 0.20f);
                    accLocalPos = new Vector3(0f, 0.21f, 0.12f);
                    break;
                case WorldItemKind.FilmReel:
                    mainCol = new Color(0.22f, 0.24f, 0.26f, 1f);
                    accCol = new Color(0.78f, 0.74f, 0.56f, 1f);
                    mainScale = new Vector3(0.20f, 0.20f, 0.045f);
                    accScale = new Vector3(0.08f, 0.08f, 0.06f);
                    accLocalPos = Vector3.zero;
                    break;
                case WorldItemKind.ClassifiedDossier:
                    mainCol = new Color(0.74f, 0.66f, 0.48f, 1f);
                    accCol = new Color(0.78f, 0.16f, 0.14f, 1f);
                    mainScale = new Vector3(0.19f, 0.25f, 0.028f);
                    accScale = new Vector3(0.12f, 0.03f, 0.032f);
                    accLocalPos = new Vector3(0f, 0.06f, 0f);
                    break;
                case WorldItemKind.IsotopeVial:
                    mainCol = new Color(0.24f, 0.92f, 0.40f, 1f);
                    accCol = new Color(0.22f, 0.24f, 0.26f, 1f);
                    mainScale = new Vector3(0.075f, 0.22f, 0.075f);
                    accScale = new Vector3(0.085f, 0.045f, 0.085f);
                    accLocalPos = new Vector3(0f, 0.11f, 0f);
                    break;
                case WorldItemKind.TelemetryCore:
                    mainCol = new Color(0.92f, 0.68f, 0.18f, 1f);
                    accCol = new Color(0.20f, 0.24f, 0.26f, 1f);
                    mainScale = new Vector3(0.32f, 0.26f, 0.28f);
                    accScale = new Vector3(0.35f, 0.07f, 0.30f);
                    accLocalPos = Vector3.zero;
                    break;
                default:
                    mainCol = Color.gray; accCol = Color.black;
                    mainScale = Vector3.one * 0.12f; accScale = Vector3.one * 0.05f; accLocalPos = Vector3.zero;
                    break;
            }

            _heldPropRenderer.transform.localScale = mainScale;
            _heldPropRenderer.material.SetColor("_BaseColor", mainCol);
            if (_heldKind == WorldItemKind.IsotopeVial || _heldKind == WorldItemKind.TelemetryCore)
            {
                _heldPropRenderer.material.EnableKeyword("_EMISSION");
                _heldPropRenderer.material.SetColor("_EmissionColor", mainCol * 1.4f);
            }
            else
            {
                _heldPropRenderer.material.SetColor("_EmissionColor", Color.black);
            }

            _heldPropAccent.localPosition = accLocalPos;
            _heldPropAccent.localScale = accScale;
            _heldPropAccentRenderer.material.SetColor("_BaseColor", accCol);
        }

        private void EnsureArmVisuals()
        {
            if (leftArmVisual != null && rightArmVisual != null && leftHandVisual != null && rightHandVisual != null)
            {
                if (_leftCuffVisual == null || _rightCuffVisual == null)
                {
                    Material cuffMat = CreateBlockyMaterial("EOD_WristCuff", new Color(0.06f, 0.065f, 0.068f, 1f));
                    Transform armRoot = leftArmVisual.parent != null ? leftArmVisual.parent : transform;
                    if (_leftCuffVisual == null) _leftCuffVisual = CreateBlockPart("LeftArm_VelcroCuff", armRoot, cuffMat);
                    if (_rightCuffVisual == null) _rightCuffVisual = CreateBlockPart("RightArm_VelcroCuff", armRoot, cuffMat);
                }

                EnforceArmsLayer();
                return;
            }

            GameObject root = new GameObject("PlayerArms_Blocky");
            root.transform.SetParent(transform, false);

            Material sleeveMat = CreateBlockyMaterial("EOD_Sleeve", new Color(0.25f, 0.30f, 0.21f, 1f));
            Material gloveMat = CreateBlockyMaterial("EOD_Glove", new Color(0.10f, 0.11f, 0.12f, 1f));
            Material cuffMatNew = CreateBlockyMaterial("EOD_WristCuff", new Color(0.06f, 0.065f, 0.068f, 1f));

            leftArmVisual = CreateBlockPart("LeftArm_Sleeve", root.transform, sleeveMat);
            leftHandVisual = CreateBlockPart("LeftHand_Glove", root.transform, gloveMat);
            _leftCuffVisual = CreateBlockPart("LeftArm_VelcroCuff", root.transform, cuffMatNew);
            rightArmVisual = CreateBlockPart("RightArm_Sleeve", root.transform, sleeveMat);
            rightHandVisual = CreateBlockPart("RightHand_Glove", root.transform, gloveMat);
            _rightCuffVisual = CreateBlockPart("RightArm_VelcroCuff", root.transform, cuffMatNew);
            KlaxonLayers.SetLayerRecursive(root, KlaxonLayers.PlayerFirstPersonArms);
        }

        private static Transform CreateBlockPart(string partName, Transform parent, Material mat)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = partName;
            Collider col = cube.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }

            cube.transform.SetParent(parent, false);
            cube.layer = KlaxonLayers.PlayerFirstPersonArms;
            Renderer rend = cube.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = mat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return cube.transform;
        }

        private static Material CreateBlockyMaterial(string name, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(shader) { name = name };
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.18f);
            return mat;
        }
    }
}
