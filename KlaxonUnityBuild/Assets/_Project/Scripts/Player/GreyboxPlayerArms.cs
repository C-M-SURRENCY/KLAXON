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
    public sealed class GreyboxPlayerArms : MonoBehaviour
    {
        [Header("Arm Rig (Optional — auto-built if missing)")]
        [SerializeField] private Transform leftArmVisual;
        [SerializeField] private Transform rightArmVisual;
        [SerializeField] private Transform leftHandVisual;
        [SerializeField] private Transform rightHandVisual;
        [SerializeField] private Camera playerCamera;

        [Header("Idle First-Person Pose (camera local space)")]
        [SerializeField] private Vector3 leftIdleHandLocal = new Vector3(-0.36f, -0.32f, 0.54f);
        [SerializeField] private Vector3 rightIdleHandLocal = new Vector3(0.35f, -0.28f, 0.52f);
        [SerializeField] private Vector3 rightCarryItemLocal = new Vector3(0.30f, -0.20f, 0.58f);
        [SerializeField] private Vector3 twoHandLeftLocal = new Vector3(-0.22f, -0.22f, 0.56f);
        [SerializeField] private Vector3 twoHandRightLocal = new Vector3(0.22f, -0.22f, 0.56f);
        [SerializeField] private Vector3 leftShoulderLocal = new Vector3(-0.34f, -0.38f, 0.14f);
        [SerializeField] private Vector3 rightShoulderLocal = new Vector3(0.34f, -0.38f, 0.14f);
        [SerializeField] private float armThickness = 0.105f;
        [SerializeField] private float handSize = 0.13f;

        private bool _isGrippingDolly;
        private Vector3 _gripLeftWorld;
        private Vector3 _gripRightWorld;
        private float _bobPhase;
        private float _moveSpeed01;
        private float _pourAnimTimer;
        private float _strain01;
        private float _strainArmDropM = 0.045f;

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

            float dt = Time.deltaTime;
            _equipRaise01 = Mathf.MoveTowards(_equipRaise01, 1f, dt * 4.6f);
            _turnLag = Vector2.Lerp(_turnLag, Vector2.zero, Mathf.Clamp01(dt * 9f));
            _smoothedTurnLag = Vector2.Lerp(_smoothedTurnLag, _turnLag, Mathf.Clamp01(dt * 12f));

            if (_pourAnimTimer > 0f)
            {
                _pourAnimTimer = Mathf.Max(0f, _pourAnimTimer - dt);
            }

            _bobPhase += dt * (3.8f + _moveSpeed01 * 7.2f);
            float bobX = Mathf.Cos(_bobPhase) * 0.016f * _moveSpeed01;
            float bobY = Mathf.Abs(Mathf.Sin(_bobPhase)) * 0.024f * _moveSpeed01;
            float raiseDrop = (1f - Mathf.SmoothStep(0f, 1f, _equipRaise01)) * 0.24f;
            Vector3 sway = new Vector3(_smoothedTurnLag.x, _smoothedTurnLag.y, 0f);

            Vector3 leftShoulderW = playerCamera.transform.TransformPoint(leftShoulderLocal + Vector3.down * (_isGrippingDolly ? _strain01 * _strainArmDropM : 0f));
            Vector3 rightShoulderW = playerCamera.transform.TransformPoint(rightShoulderLocal + Vector3.down * (_isGrippingDolly ? _strain01 * _strainArmDropM : 0f));

            Vector3 leftTargetW;
            Vector3 rightTargetW;

            if (_isGrippingDolly)
            {
                float tremorAmt = _strain01 * _strain01 * 0.008f;
                Vector3 tremor = new Vector3(
                    Mathf.Sin(Time.time * 29f) * tremorAmt,
                    Mathf.Cos(Time.time * 34f) * tremorAmt,
                    0f);
                leftTargetW = _gripLeftWorld + tremor;
                rightTargetW = _gripRightWorld - tremor;
                if (_heldPropRoot != null) _heldPropRoot.gameObject.SetActive(false);
            }
            else
            {
                Vector3 pourOffset = Vector3.zero;
                float pourTilt = 0f;
                if (_pourAnimTimer > 0f)
                {
                    float t = Mathf.Sin((_pourAnimTimer / 0.55f) * Mathf.PI);
                    pourOffset = new Vector3(-0.14f * t, 0.14f * t, 0.26f * t);
                    pourTilt = 52f * t;
                }

                bool hasItem = _heldKind != WorldItemKind.None;
                if (hasItem && _heldIsTwoHand)
                {
                    leftTargetW = playerCamera.transform.TransformPoint(twoHandLeftLocal + new Vector3(bobX * 0.6f, -bobY * 0.8f - raiseDrop, 0f) + sway);
                    rightTargetW = playerCamera.transform.TransformPoint(twoHandRightLocal + new Vector3(bobX * 0.6f, -bobY * 0.8f - raiseDrop, 0f) + sway);
                }
                else
                {
                    leftTargetW = playerCamera.transform.TransformPoint(leftIdleHandLocal + new Vector3(bobX, -bobY, 0f) + sway * 0.5f);
                    Vector3 baseR = hasItem ? rightCarryItemLocal : rightIdleHandLocal;
                    rightTargetW = playerCamera.transform.TransformPoint(baseR + new Vector3(-bobX * 0.85f, -bobY - raiseDrop, 0f) + sway + pourOffset);
                }

                if (_heldPropRoot != null)
                {
                    _heldPropRoot.gameObject.SetActive(hasItem);
                    if (hasItem)
                    {
                        Vector3 propWorld = _heldIsTwoHand
                            ? (leftTargetW + rightTargetW) * 0.5f + playerCamera.transform.forward * 0.08f
                            : rightTargetW + playerCamera.transform.up * 0.07f + playerCamera.transform.forward * 0.06f;
                        _heldPropRoot.position = propWorld;
                        _heldPropRoot.rotation = playerCamera.transform.rotation * Quaternion.Euler(pourTilt, 0f, _smoothedTurnLag.x * 180f);
                    }
                }
            }

            UpdateLimb(leftArmVisual, leftHandVisual, leftShoulderW, leftTargetW);
            UpdateLimb(rightArmVisual, rightHandVisual, rightShoulderW, rightTargetW);
        }

        private void UpdateLimb(Transform sleeve, Transform glove, Vector3 shoulderWorld, Vector3 handWorld)
        {
            Vector3 delta = handWorld - shoulderWorld;
            float length = Mathf.Max(0.18f, delta.magnitude);
            Vector3 dir = delta.sqrMagnitude > 0.0001f ? delta.normalized : playerCamera.transform.forward;
            Quaternion rot = Quaternion.LookRotation(dir, playerCamera.transform.up);

            if (sleeve != null)
            {
                sleeve.position = shoulderWorld + dir * (length * 0.48f);
                sleeve.rotation = rot;
                sleeve.localScale = new Vector3(armThickness, armThickness, length * 0.92f);
            }

            if (glove != null)
            {
                glove.position = handWorld;
                glove.rotation = rot;
                glove.localScale = new Vector3(handSize, handSize * 0.92f, handSize * 1.05f);
            }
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
            if (_heldKind == WorldItemKind.None)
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
                return;
            }

            GameObject root = new GameObject("PlayerArms_Blocky");
            root.transform.SetParent(transform, false);

            Material sleeveMat = CreateBlockyMaterial("EOD_Sleeve", new Color(0.24f, 0.29f, 0.20f, 1f));
            Material gloveMat = CreateBlockyMaterial("EOD_Glove", new Color(0.12f, 0.13f, 0.14f, 1f));

            leftArmVisual = CreateBlockPart("LeftArm_Sleeve", root.transform, sleeveMat);
            leftHandVisual = CreateBlockPart("LeftHand_Glove", root.transform, gloveMat);
            rightArmVisual = CreateBlockPart("RightArm_Sleeve", root.transform, sleeveMat);
            rightHandVisual = CreateBlockPart("RightHand_Glove", root.transform, gloveMat);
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
