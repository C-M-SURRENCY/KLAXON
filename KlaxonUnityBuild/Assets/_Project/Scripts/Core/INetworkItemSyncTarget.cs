using UnityEngine;

namespace Klaxon.Core
{
    /// <summary>
    /// Decoupled callback contract allowing Klaxon.Networking.NetworkItemPickupSync to replicate
    /// server-authoritative pickup, drop, active toggle (flashlight/flare/thermite/radio), charges,
    /// and consumption onto Klaxon.Items.WorldItemPickup without introducing circular asmdef references.
    /// </summary>
    public interface INetworkItemSyncTarget
    {
        void ApplyNetworkPickupState(bool pickedUp, int ownerClientId);
        void ApplyNetworkDropState(Vector3 worldPos, Quaternion worldRot, Vector3 velocityImpulse);
        void ApplyNetworkActiveState(bool armed, bool lightOn, int charges, Vector3 worldPos, Vector3 velocityImpulse);
        void ApplyNetworkCharges(int charges);
        void ApplyNetworkConsumed();
        void ApplyNetworkShattered(Vector3 worldPos);
    }
}
