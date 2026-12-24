using FishNet.Object;
using FishNet.Object.Synchronizing;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Networking
{
    /// <summary>
    /// Server-authoritative FishNet sync wrapper attached to all 18 registered WorldItemPickup prefabs.
    /// Replicates spawn, pickup ownership, drop/throw pose, active toggle (flashlight beam, flare/thermite burn,
    /// timer countdown, gramophone decoy), remaining charges/ammo, shatter, and single-use consumption cleanly
    /// across host and clients via FishNet SyncVar&lt;T&gt; fields (zero per-frame RPC spam).
    /// </summary>
    public sealed class NetworkItemPickupSync : NetworkBehaviour
    {
        public readonly SyncVar<int> ItemKind = new SyncVar<int>((int)WorldItemKind.Canteen);
        public readonly SyncVar<Vector3> SyncPos = new SyncVar<Vector3>();
        public readonly SyncVar<Quaternion> SyncRot = new SyncVar<Quaternion>(Quaternion.identity);
        public readonly SyncVar<bool> SyncPickedUp = new SyncVar<bool>(false);
        public readonly SyncVar<int> SyncOwnerClientId = new SyncVar<int>(-1);
        public readonly SyncVar<bool> SyncShattered = new SyncVar<bool>(false);
        public readonly SyncVar<bool> SyncArmed = new SyncVar<bool>(false);
        public readonly SyncVar<bool> SyncLightOn = new SyncVar<bool>(false);
        public readonly SyncVar<bool> SyncConsumed = new SyncVar<bool>(false);
        public readonly SyncVar<int> SyncCharges = new SyncVar<int>(1);

        private Rigidbody _rb;
        private INetworkItemSyncTarget _target;
        private float _syncTimer;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _target = GetComponent<INetworkItemSyncTarget>();

            SyncPickedUp.OnChange += HandlePickedUpChanged;
            SyncCharges.OnChange += HandleChargesChanged;
            SyncLightOn.OnChange += HandleLightOnChanged;
            SyncConsumed.OnChange += HandleConsumedChanged;
            SyncShattered.OnChange += HandleShatteredChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SyncPos.Value = transform.position;
            SyncRot.Value = transform.rotation;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!IsServerInitialized && _rb != null)
            {
                _rb.isKinematic = true;
                _rb.interpolation = RigidbodyInterpolation.None;
            }

            if (!IsServerInitialized && _target != null)
            {
                _target.ApplyNetworkCharges(SyncCharges.Value);
                if (SyncConsumed.Value) _target.ApplyNetworkConsumed();
                else if (SyncShattered.Value) _target.ApplyNetworkShattered(SyncPos.Value);
                else if (SyncPickedUp.Value) _target.ApplyNetworkPickupState(true, SyncOwnerClientId.Value);
                else if (SyncArmed.Value || SyncLightOn.Value)
                {
                    _target.ApplyNetworkActiveState(SyncArmed.Value, SyncLightOn.Value, SyncCharges.Value, SyncPos.Value, Vector3.zero);
                }
            }
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized || SyncPickedUp.Value || SyncConsumed.Value) return;
            _syncTimer += Time.fixedDeltaTime;
            if (_syncTimer >= 0.08f) // ~12.5 Hz low-bandwidth prop sync
            {
                _syncTimer = 0f;
                if ((transform.position - SyncPos.Value).sqrMagnitude > 0.0004f ||
                    Quaternion.Angle(transform.rotation, SyncRot.Value) > 1.0f)
                {
                    SyncPos.Value = transform.position;
                    SyncRot.Value = transform.rotation;
                }
            }
        }

        private void Update()
        {
            if (IsServerInitialized || !IsClientInitialized || SyncPickedUp.Value || SyncConsumed.Value) return;
            float t = 1f - Mathf.Exp(-14f * Time.deltaTime);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, SyncPos.Value, t),
                Quaternion.Slerp(transform.rotation, SyncRot.Value, t));
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestPickupRpc(int clientId)
        {
            if (SyncPickedUp.Value || SyncConsumed.Value || SyncShattered.Value) return;
            SyncOwnerClientId.Value = clientId;
            SyncPickedUp.Value = true;
            _target?.ApplyNetworkPickupState(true, clientId);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestDropRpc(Vector3 worldPos, Quaternion worldRot, Vector3 velocityImpulse)
        {
            if (SyncConsumed.Value) return;
            SyncPickedUp.Value = false;
            SyncOwnerClientId.Value = -1;
            SyncPos.Value = worldPos;
            SyncRot.Value = worldRot;
            RpcBroadcastDrop(worldPos, worldRot, velocityImpulse);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerSetActiveStateRpc(bool armed, bool lightOn, int charges, Vector3 worldPos, Vector3 velocityImpulse)
        {
            if (SyncConsumed.Value) return;
            SyncArmed.Value = armed;
            SyncLightOn.Value = lightOn;
            SyncCharges.Value = charges;
            if (armed)
            {
                SyncPickedUp.Value = false;
                SyncOwnerClientId.Value = -1;
                SyncPos.Value = worldPos;
            }
            RpcBroadcastActiveState(armed, lightOn, charges, worldPos, velocityImpulse);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerUpdateChargesRpc(int charges)
        {
            SyncCharges.Value = Mathf.Max(0, charges);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerConsumeItemRpc()
        {
            SyncConsumed.Value = true;
            SyncPickedUp.Value = false;
            SyncArmed.Value = false;
            SyncLightOn.Value = false;
            SyncCharges.Value = 0;
            RpcBroadcastConsume();
        }

        [ObserversRpc(BufferLast = true)]
        private void RpcBroadcastDrop(Vector3 worldPos, Quaternion worldRot, Vector3 velocityImpulse)
        {
            if (IsServerInitialized)
            {
                _target?.ApplyNetworkDropState(worldPos, worldRot, velocityImpulse);
                return;
            }
            _target?.ApplyNetworkDropState(worldPos, worldRot, Vector3.zero);
        }

        [ObserversRpc(BufferLast = true)]
        private void RpcBroadcastActiveState(bool armed, bool lightOn, int charges, Vector3 worldPos, Vector3 velocityImpulse)
        {
            _target?.ApplyNetworkActiveState(armed, lightOn, charges, worldPos, IsServerInitialized ? velocityImpulse : Vector3.zero);
        }

        [ObserversRpc(BufferLast = true)]
        private void RpcBroadcastConsume()
        {
            _target?.ApplyNetworkConsumed();
        }

        [ObserversRpc]
        public void RpcNotifyShatter(Vector3 worldPos)
        {
            if (IsServerInitialized) SyncShattered.Value = true;
            _target?.ApplyNetworkShattered(worldPos);
            gameObject.SetActive(false);
        }

        private void HandlePickedUpChanged(bool prev, bool next, bool asServer)
        {
            if (asServer) return;
            _target?.ApplyNetworkPickupState(next, SyncOwnerClientId.Value);
        }

        private void HandleChargesChanged(int prev, int next, bool asServer)
        {
            if (asServer) return;
            _target?.ApplyNetworkCharges(next);
        }

        private void HandleLightOnChanged(bool prev, bool next, bool asServer)
        {
            if (asServer) return;
            _target?.ApplyNetworkActiveState(SyncArmed.Value, next, SyncCharges.Value, SyncPos.Value, Vector3.zero);
        }

        private void HandleConsumedChanged(bool prev, bool next, bool asServer)
        {
            if (asServer || !next) return;
            _target?.ApplyNetworkConsumed();
        }

        private void HandleShatteredChanged(bool prev, bool next, bool asServer)
        {
            if (asServer || !next) return;
            _target?.ApplyNetworkShattered(SyncPos.Value);
        }
    }
}
