using Klaxon.Core;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Interaction trigger at the rear cab pass-through window inside the Ural/ZiL truckbed.
    /// Pressing [E] opens DriverDispatchController while the driver remains facing forward.
    /// </summary>
    public sealed class TruckDriverInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private DriverDispatchController dispatchController;
        private Klaxon.Containment.CabDividerGate _cabDivider;

        public float HoldDurationSec => 0f;
        public string PromptKey => "[E] Talk to Driver";

        public void Configure(DriverDispatchController controller)
        {
            dispatchController = controller;
        }

        public bool CanInteract(PlayerContext ctx)
        {
            if (dispatchController == null) dispatchController = FindAnyObjectByType<DriverDispatchController>();
            if (_cabDivider == null) _cabDivider = GetComponentInParent<Klaxon.Containment.CabDividerGate>() ?? FindAnyObjectByType<Klaxon.Containment.CabDividerGate>();
            return dispatchController != null
                && !dispatchController.IsOpen
                && !dispatchController.IsDispatching
                && (_cabDivider == null || !_cabDivider.IsClosed);
        }

        public void OnInteractStart(PlayerContext ctx)
        {
            if (dispatchController == null) dispatchController = FindAnyObjectByType<DriverDispatchController>();
            dispatchController?.Open();
        }

        public void OnInteractTick(PlayerContext ctx, float dt) { }
        public void OnInteractComplete(PlayerContext ctx) { }
        public void OnInteractCancel(PlayerContext ctx) { }
    }
}
