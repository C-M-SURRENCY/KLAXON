using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Klaxon.Containment
{
    /// <summary>
    /// FishNet SyncVar&lt;byte&gt; / ObserversRpc replication wrapper for BunkerLightFixture
    /// so every co-op teammate sees the exact same blackout trail behind the Geiger Hunter.
    /// </summary>
    public sealed class BunkerLightNetSync : NetworkBehaviour
    {
        [SerializeField] private BunkerLightFixture fixture;

        public readonly SyncVar<byte> SyncedState = new SyncVar<byte>((byte)FixtureState.On);

        private void Awake()
        {
            if (fixture == null) fixture = GetComponent<BunkerLightFixture>();
            SyncedState.OnChange += HandleSyncedChange;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (fixture != null)
            {
                SyncedState.Value = (byte)fixture.State;
                fixture.OnFixtureStateChanged += HandleLocalChanged;
            }
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (fixture != null)
            {
                fixture.OnFixtureStateChanged -= HandleLocalChanged;
            }
        }

        private void HandleLocalChanged(FixtureState next)
        {
            if (IsServerInitialized)
            {
                SyncedState.Value = (byte)next;
                RpcNotifyState((byte)next);
            }
        }

        [ObserversRpc]
        private void RpcNotifyState(byte state)
        {
            if (!IsServerInitialized && fixture != null)
            {
                fixture.ApplySyncedState((FixtureState)state);
            }
        }

        private void HandleSyncedChange(byte prev, byte next, bool asServer)
        {
            if (!asServer && fixture != null)
            {
                fixture.ApplySyncedState((FixtureState)next);
            }
        }
    }
}
