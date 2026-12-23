using Klaxon.Core;
using UnityEngine;

namespace Klaxon.BombDolly
{
    /// <summary>
    /// Full-length grabbable steel handle bar on the bomb dolly (no floating dot targets).
    /// Looking at any point along the bar lets the player grab the nearest free handle slot
    /// and links their blocky left/right hands directly to that exact position on the bar.
    /// </summary>
    public sealed class DollyHandleBar : MonoBehaviour, IInteractable
    {
        [SerializeField] private BombDollyController ownerDolly;
        [SerializeField] private Renderer barRenderer;
        [SerializeField] private string barLabel = "HANDLE BAR";
        [SerializeField] private float halfUsableLengthM = 0.56f;
        [SerializeField] private Vector3 localAxis = Vector3.right;
        [SerializeField] private float handHalfSpreadM = 0.24f;
        [SerializeField] private bool isFrontBar;
        [SerializeField] private Vector3 outwardLocalNormal = Vector3.back;

        private MaterialPropertyBlock _mpb;
        private bool _isHovered;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color BaseSteelColor = new Color(0.26f, 0.28f, 0.30f, 1f);
        private static readonly Color HoverHighlightColor = new Color(0.62f, 0.52f, 0.26f, 1f);

        public BombDollyController OwnerDolly => ownerDolly;
        public bool IsFrontBar => isFrontBar;
        public Vector3 OutwardLocalNormal => outwardLocalNormal.sqrMagnitude > 0.001f ? outwardLocalNormal.normalized : (isFrontBar ? Vector3.forward : Vector3.back);
        public float HandHalfSpreadM => handHalfSpreadM;
        public Vector3 LocalAxis => localAxis.normalized;
        public Vector3 WorldAxis => transform.TransformDirection(localAxis.normalized).normalized;
        public string BarLabel => barLabel;

        public string PromptKey => ownerDolly != null && ownerDolly.ActiveGripCount > 0 && ownerDolly.FindHandleHeldBy(1) >= 0
            ? $"[E] RELEASE {barLabel}"
            : $"[E] GRAB {barLabel}";

        public float HoldDurationSec => 0f;

        private void Awake()
        {
            if (ownerDolly == null)
            {
                ownerDolly = GetComponentInParent<BombDollyController>();
            }

            if (barRenderer == null)
            {
                barRenderer = GetComponent<Renderer>();
            }

            _mpb = new MaterialPropertyBlock();
            ApplyVisualState(false);
        }

        public void Configure(
            BombDollyController dolly,
            string label,
            bool frontBar,
            float usableHalfLengthM = 0.56f,
            float handSpreadHalfM = 0.24f,
            Renderer rend = null,
            Vector3? customOutwardLocalNormal = null,
            Vector3? customLocalAxis = null)
        {
            ownerDolly = dolly;
            barLabel = label;
            isFrontBar = frontBar;
            halfUsableLengthM = usableHalfLengthM;
            handHalfSpreadM = handSpreadHalfM;
            outwardLocalNormal = customOutwardLocalNormal ?? (frontBar ? Vector3.forward : Vector3.back);
            if (customLocalAxis.HasValue) localAxis = customLocalAxis.Value;
            if (rend != null)
            {
                barRenderer = rend;
            }
        }

        public void SetHovered(bool hovered)
        {
            if (_isHovered == hovered)
            {
                return;
            }

            _isHovered = hovered;
            ApplyVisualState(hovered);
        }

        /// <summary>
        /// Projects an arbitrary hit point onto the usable span of this handle bar so
        /// both hands always fit cleanly around the steel pipe.
        /// </summary>
        public Vector3 ClampWorldGrabPoint(Vector3 hitWorldPoint)
        {
            Vector3 axis = localAxis.normalized;
            Vector3 localHit = transform.InverseTransformPoint(hitWorldPoint);
            float metersPerLocalUnit = Mathf.Max(0.001f, transform.TransformVector(axis).magnitude);
            float maxMetersFromCenter = Mathf.Max(0f, halfUsableLengthM - handHalfSpreadM * 0.75f);
            float maxLocal = maxMetersFromCenter / metersPerLocalUnit;
            float projected = Mathf.Clamp(Vector3.Dot(localHit, axis), -maxLocal, maxLocal);
            Vector3 clampedLocal = axis * projected;
            return transform.TransformPoint(clampedLocal);
        }

        public Vector3 GetDollyLocalGrabPoint(Vector3 clampedWorldPoint)
        {
            if (ownerDolly == null)
            {
                return transform.localPosition;
            }

            return ownerDolly.transform.InverseTransformPoint(clampedWorldPoint);
        }

        public bool CanInteract(PlayerContext ctx)
        {
            if (ownerDolly == null || ctx == null || ctx.HasTwoHandItem)
            {
                return false;
            }

            if (ownerDolly.State == DollyState.Dropped ||
                ownerDolly.State == DollyState.Cradled ||
                ownerDolly.State == DollyState.Disarmed ||
                ownerDolly.State == DollyState.Detonated)
            {
                return false;
            }

            if (ownerDolly.FindHandleHeldBy(ctx.PlayerId) >= 0)
            {
                return true;
            }

            return ownerDolly.FindNearestFreeHandle(transform.position, isFrontBar) >= 0;
        }

        public void OnInteractStart(PlayerContext ctx)
        {
            // Handled via TryGrabAtPoint by GreyboxPlayerController so exact aim point is captured.
            if (ownerDolly == null || ctx == null)
            {
                return;
            }

            int heldIdx = ownerDolly.FindHandleHeldBy(ctx.PlayerId);
            if (heldIdx >= 0)
            {
                ownerDolly.DetachHandle(heldIdx);
                return;
            }

            TryGrabAtPoint(ctx, transform.position);
        }

        public bool TryGrabAtPoint(PlayerContext ctx, Vector3 hitWorldPoint)
        {
            if (ownerDolly == null || ctx == null || ctx.HasTwoHandItem)
            {
                return false;
            }

            Vector3 clampedWorld = ClampWorldGrabPoint(hitWorldPoint);
            int slotIdx = ownerDolly.FindNearestFreeHandle(clampedWorld, isFrontBar);
            if (slotIdx < 0)
            {
                return false;
            }

            Vector3 dollyLocalPos = GetDollyLocalGrabPoint(clampedWorld);
            return ownerDolly.TryAttachHandle(slotIdx, ctx.PlayerId, ctx.HandTarget, false, dollyLocalPos);
        }

        public void OnInteractTick(PlayerContext ctx, float dt)
        {
        }

        public void OnInteractComplete(PlayerContext ctx)
        {
        }

        public void OnInteractCancel(PlayerContext ctx)
        {
        }

        private void ApplyVisualState(bool hovered)
        {
            if (barRenderer == null)
            {
                return;
            }

            if (_mpb == null)
            {
                _mpb = new MaterialPropertyBlock();
            }

            Color c = hovered ? HoverHighlightColor : BaseSteelColor;
            Color em = hovered ? new Color(0.35f, 0.26f, 0.08f, 1f) : Color.black;
            barRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, c);
            _mpb.SetColor(EmissionColorId, em);
            barRenderer.SetPropertyBlock(_mpb);
        }
    }
}
