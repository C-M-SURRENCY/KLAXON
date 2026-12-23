using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Coordinates two independent ManualDoorLeaf halves (Left + Right).
    /// One open leaf (0.95m clear) fits a player on foot; BOTH leaves (1.90m clear) must be opened to push BombDolly through.
    /// </summary>
    public sealed class ManualDoubleDoor : MonoBehaviour, IVoiceOccluder
    {
        [SerializeField] private ManualDoorLeaf leftLeaf;
        [SerializeField] private ManualDoorLeaf rightLeaf;

        public ManualDoorLeaf LeftLeaf => leftLeaf;
        public ManualDoorLeaf RightLeaf => rightLeaf;
        public bool IsAnyOpen => (leftLeaf != null && !leftLeaf.IsClosed) || (rightLeaf != null && !rightLeaf.IsClosed);
        public bool AreBothClosed => (leftLeaf == null || leftLeaf.IsClosed) && (rightLeaf == null || rightLeaf.IsClosed);
        public bool IsOccluding => (leftLeaf == null || Mathf.Abs(leftLeaf.AngleDeg) < 28f) && (rightLeaf == null || Mathf.Abs(rightLeaf.AngleDeg) < 28f);
        public float OcclusionCutoffHz => 900f;
        public float OcclusionVolumeMult => 0.62f;
        public bool AreBothOpenForDolly => (leftLeaf == null || leftLeaf.IsOpenEnoughForPlayer) && (rightLeaf == null || rightLeaf.IsOpenEnoughForPlayer);

        public void Configure(ManualDoorLeaf left, ManualDoorLeaf right)
        {
            leftLeaf = left;
            rightLeaf = right;
        }

        public void ForceBangOpen(float signDir = 1f)
        {
            leftLeaf?.HunterForceOpen(signDir);
            rightLeaf?.HunterForceOpen(signDir);
        }

        public void ResetClosed()
        {
            leftLeaf?.ResetClosed();
            rightLeaf?.ResetClosed();
        }
    }
}
