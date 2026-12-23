using FishNet.Object;
using FishNet.Object.Synchronizing;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Networking
{
    /// <summary>
    /// Lightweight FishNet sync wrapper attached to all 10 registered WorldItemPickup prefabs.
    /// Keeps thrown/dropped/stowed/shattered/armed states replicated across clients without per-frame RPC spam.
    /// </summary>
    public sealed class NetworkItemPickupSync : NetworkBehaviour
    {
        public readonly SyncVar<int> ItemKind = new SyncVar<int>((int)WorldItemKind.Canteen);
        public readonly SyncVar<Vector3> SyncPos = new SyncVar<Vector3>();
        public readonly SyncVar<Quaternion> SyncRot = new SyncVar<Quaternion>(Quaternion.identity);
        public readonly SyncVar<bool> SyncPickedUp = new SyncVar<bool>(false);
        public readonly SyncVar<bool> SyncShattered = new SyncVar<bool>(false);
        public readonly SyncVar<bool> SyncArmed = new SyncVar<bool>(false);
        public readonly SyncVar<int> SyncCharges = new SyncVar<int>(1);

        private Rigidbody _rb;
        private float _syncTimer;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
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
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized || SyncPickedUp.Value) return;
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
            if (IsServerInitialized || !IsClientInitialized || SyncPickedUp.Value) return;
            float t = 1f - Mathf.Exp(-14f * Time.deltaTime);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, SyncPos.Value, t),
                Quaternion.Slerp(transform.rotation, SyncRot.Value, t));
        }

        [ObserversRpc]
        public void RpcNotifyShatter(Vector3 worldPos)
        {
            if (IsServerInitialized) SyncShattered.Value = true;
            gameObject.SetActive(false);
        }
    }
}
