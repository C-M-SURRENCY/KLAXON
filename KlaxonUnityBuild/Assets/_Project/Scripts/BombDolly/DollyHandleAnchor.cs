using Klaxon.Core;
using UnityEngine;

namespace Klaxon.BombDolly
{
    public sealed class DollyHandleAnchor : MonoBehaviour
    {
        public static readonly Vector3[] CanonicalLocalPositions =
        {
            new Vector3(-0.62f, 0.92f, +1.08f), // FL (0)
            new Vector3(+0.62f, 0.92f, +1.08f), // FR (1)
            new Vector3(-0.62f, 0.92f, -1.08f), // RL (2)
            new Vector3(+0.62f, 0.92f, -1.08f)  // RR (3)
        };

        [SerializeField] private HandleId handleId;
        [SerializeField] private BombDollyController ownerDolly;

        public HandleId HandleId => handleId;
        public int HandleIndex => (int)handleId;
        public BombDollyController OwnerDolly => ownerDolly;

        public bool IsOccupied { get; private set; }
        public bool IsSimulated { get; private set; }
        public ulong OccupantId { get; private set; }
        public Vector3 TargetWorldPosition { get; private set; }
        public Transform FollowTransform { get; private set; }
        public Vector3 LocalGripOffset { get; private set; }

        public Vector3 CurrentAnchorWorldPosition => ownerDolly != null
            ? ownerDolly.transform.TransformPoint(LocalGripOffset)
            : transform.position;

        private void Awake()
        {
            if (ownerDolly == null)
            {
                ownerDolly = GetComponentInParent<BombDollyController>();
            }

            LocalGripOffset = transform.localPosition;
            TargetWorldPosition = transform.position;
        }

        public void Configure(BombDollyController dolly, HandleId id)
        {
            ownerDolly = dolly;
            handleId = id;
            transform.localPosition = CanonicalLocalPositions[(int)id];
            LocalGripOffset = transform.localPosition;
            TargetWorldPosition = transform.position;
        }

        internal void Attach(ulong occupantId, Transform followTransform, bool simulated, Vector3? customLocalOffset = null)
        {
            IsOccupied = true;
            IsSimulated = simulated;
            OccupantId = occupantId;
            FollowTransform = followTransform;
            LocalGripOffset = customLocalOffset ?? CanonicalLocalPositions[(int)handleId];
            TargetWorldPosition = followTransform != null
                ? followTransform.position
                : CurrentAnchorWorldPosition;
        }

        internal void Detach()
        {
            IsOccupied = false;
            IsSimulated = false;
            OccupantId = 0;
            FollowTransform = null;
            LocalGripOffset = CanonicalLocalPositions[(int)handleId];
            TargetWorldPosition = CurrentAnchorWorldPosition;
        }

        public void SetTargetWorldPosition(Vector3 worldPos)
        {
            TargetWorldPosition = worldPos;
        }

        public Vector3 GetCurrentTargetWorldPosition()
        {
            if (FollowTransform != null)
            {
                TargetWorldPosition = FollowTransform.position;
            }

            return TargetWorldPosition;
        }
    }
}
