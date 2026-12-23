using Klaxon.Core;
using Klaxon.Items;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Restores carried-over gear saved by StagingLobby's Deploy lever into Phase1_GreyboxTest:
    /// - Re-populates PlayerInventory 4-slot bar with held purchased items.
    /// - Re-spawns stowed items inside the matching Ural/ZiL Truck Side Supply Crate!
    /// </summary>
    public sealed class CargoCarryOverRestorer : MonoBehaviour
    {
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private TruckCargoCrate truckCrate;

        private void Start()
        {
            if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInventory>();
            if (truckCrate == null) truckCrate = FindAnyObjectByType<TruckCargoCrate>();

            CargoCarryOverData data = CargoCarryOverPersistence.ConsumePending();
            if (data == null) return;

            if (playerInventory != null && data.heldItemKinds != null)
            {
                for (int i = 0; i < data.heldItemKinds.Count; i++)
                {
                    WorldItemKind k = (WorldItemKind)data.heldItemKinds[i];
                    if (k == WorldItemKind.None) continue;
                    WorldItemPickup p = WorldItemFactory.Spawn(k, playerInventory.transform.position, null, startDynamic: false);
                    playerInventory.TryInsertCarried(p);
                }
            }

            if (truckCrate != null && data.crateStowedKinds != null && data.crateStowedKinds.Count > 0)
            {
                truckCrate.PopulateFromCarryOver(data.crateStowedKinds);
            }

            Debug.Log($"[KLAXON Cargo] Restored carry-over: {data.heldItemKinds?.Count ?? 0} held, {data.crateStowedKinds?.Count ?? 0} stowed in truck crate.");
        }
    }
}
