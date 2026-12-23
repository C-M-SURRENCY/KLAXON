using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// FishNet SyncVar&lt;bool&gt; bridge replicating Red Spinning KLAXON Emergency takeover cleanly to all co-op clients.
    /// Uses FishNet v4 SyncVar&lt;T&gt; class field (never legacy attribute syntax).
    /// </summary>
    public sealed class KlaxonEmergencyNetSync : NetworkBehaviour
    {
        private readonly SyncVar<bool> _syncedEmergency = new SyncVar<bool>();
        [SerializeField] private EmergencyKlaxonSystem emergencySystem;

        private void Awake()
        {
            if (emergencySystem == null) emergencySystem = GetComponent<EmergencyKlaxonSystem>() ?? FindAnyObjectByType<EmergencyKlaxonSystem>();
        }

        public void SetEmergencySystem(EmergencyKlaxonSystem sys)
        {
            emergencySystem = sys;
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            _syncedEmergency.OnChange += HandleSyncedChange;
            if (IsServerInitialized && emergencySystem != null)
            {
                emergencySystem.OnEmergencyStateChanged += HandleServerEmergencyChanged;
                _syncedEmergency.Value = emergencySystem.Active;
            }
            else if (emergencySystem != null)
            {
                emergencySystem.ApplySyncedEmergency(_syncedEmergency.Value);
            }
        }

        public override void OnStopNetwork()
        {
            _syncedEmergency.OnChange -= HandleSyncedChange;
            if (emergencySystem != null)
            {
                emergencySystem.OnEmergencyStateChanged -= HandleServerEmergencyChanged;
            }

            base.OnStopNetwork();
        }

        private void HandleServerEmergencyChanged(bool active)
        {
            if (IsServerInitialized)
            {
                _syncedEmergency.Value = active;
            }
        }

        private void HandleSyncedChange(bool prev, bool next, bool asServer)
        {
            if (!asServer && emergencySystem != null)
            {
                emergencySystem.ApplySyncedEmergency(next);
            }
        }
    }
}
