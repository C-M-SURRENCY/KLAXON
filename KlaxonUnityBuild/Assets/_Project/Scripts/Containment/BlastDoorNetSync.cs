using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// Server-authoritative FishNet sync wrapper for reusable BlastDoorBulkhead &amp; Act 3 bulkheads.
    /// Uses FishNet SyncVar&lt;T&gt; class field exclusively and allows both Host and Client
    /// to request opening/closing re-openable blast doors from either side.
    /// </summary>
    public sealed class BlastDoorNetSync : NetworkBehaviour
    {
        [SerializeField] private BlastDoorBulkhead door;

        public readonly SyncVar<BlastDoorState> SyncedState = new SyncVar<BlastDoorState>(BlastDoorState.Closed);

        private void Awake()
        {
            if (door == null) door = GetComponent<BlastDoorBulkhead>();
            SyncedState.OnChange += HandleSyncedStateChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (door != null)
            {
                SyncedState.Value = door.State;
                door.OnDoorStateChanged += HandleLocalDoorStateChanged;
            }
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (door != null)
            {
                door.OnDoorStateChanged -= HandleLocalDoorStateChanged;
            }
        }

        private void HandleLocalDoorStateChanged(BlastDoorState next)
        {
            if (IsServerInitialized)
            {
                SyncedState.Value = next;
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestToggleDoor(NetworkConnection sender = null)
        {
            if (door == null || door.IsSealed)
            {
                return;
            }

            door.ExecuteLocalToggle();
            SyncedState.Value = door.State;
        }

        private void HandleSyncedStateChanged(BlastDoorState prev, BlastDoorState next, bool asServer)
        {
            if (asServer || door == null)
            {
                return;
            }

            switch (next)
            {
                case BlastDoorState.Opening:
                case BlastDoorState.Open:
                    door.ForceOpen();
                    break;
                case BlastDoorState.AmberWarning:
                    door.StartAmberWarningThenClose(15f);
                    break;
                case BlastDoorState.Closing:
                case BlastDoorState.Closed:
                    door.ForceClose();
                    break;
                case BlastDoorState.Sealed:
                    door.ForceCloseAndSeal();
                    break;
            }
        }
    }
}
