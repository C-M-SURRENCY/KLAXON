using FishNet.Object;
using FishNet.Object.Synchronizing;
using Klaxon.Core;
using Klaxon.Data;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Server-authoritative FishNet SyncVar mirror for the 3-Run Quota Contract Cycle.
    /// Attached alongside KlaxonLobbyNetSync and KlaxonSectorNetSync so every connected client
    /// sees identical Cycle, Run, Quota, RunsRemaining, ActiveModifier, and CrewWallet values.
    /// </summary>
    public sealed class ContractCycleManager : NetworkBehaviour
    {
        public static ContractCycleManager Instance { get; private set; }

        [SerializeField] private ContractQuotaConfigSO quotaConfig;

        public readonly SyncVar<int> CurrentCycle = new SyncVar<int>(1);
        public readonly SyncVar<int> RunInCycle = new SyncVar<int>(1);
        public readonly SyncVar<int> QuotaTarget = new SyncVar<int>(650);
        public readonly SyncVar<int> QuotaEarned = new SyncVar<int>(0);
        public readonly SyncVar<int> CrewWallet = new SyncVar<int>(CrewWalletPersistence.DefaultStartingRubles);
        public readonly SyncVar<int> RunsRemaining = new SyncVar<int>(3);
        public readonly SyncVar<byte> ActiveModifier = new SyncVar<byte>(0);

        public ContractQuotaConfigSO Config => quotaConfig;

        private void Awake()
        {
            Instance = this;
            CurrentCycle.OnChange += HandleAnyChanged;
            RunInCycle.OnChange += HandleAnyChanged;
            QuotaTarget.OnChange += HandleAnyChanged;
            QuotaEarned.OnChange += HandleAnyChanged;
            CrewWallet.OnChange += HandleWalletChanged;
            ActiveModifier.OnChange += HandleModChanged;
            ContractCycleState.OnContractChanged += PushLocalToServerIfAuthority;
            CrewWalletPersistence.OnBalanceChanged += PushWalletIfAuthority;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            CurrentCycle.OnChange -= HandleAnyChanged;
            RunInCycle.OnChange -= HandleAnyChanged;
            QuotaTarget.OnChange -= HandleAnyChanged;
            QuotaEarned.OnChange -= HandleAnyChanged;
            CrewWallet.OnChange -= HandleWalletChanged;
            ActiveModifier.OnChange -= HandleModChanged;
            ContractCycleState.OnContractChanged -= PushLocalToServerIfAuthority;
            CrewWalletPersistence.OnBalanceChanged -= PushWalletIfAuthority;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            PushLocalToServerIfAuthority();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!IsServerInitialized)
            {
                ContractCycleState.ApplyNetworkSnapshot(
                    CurrentCycle.Value,
                    RunInCycle.Value,
                    QuotaTarget.Value,
                    QuotaEarned.Value,
                    CrewWallet.Value,
                    (ContractModifier)ActiveModifier.Value);
            }
        }

        private void PushLocalToServerIfAuthority()
        {
            if (NetworkObject == null || !IsSpawned || !IsServerInitialized) return;
            CurrentCycle.Value = ContractCycleState.CurrentCycle;
            RunInCycle.Value = ContractCycleState.RunInCycle;
            QuotaTarget.Value = ContractCycleState.QuotaTarget;
            QuotaEarned.Value = ContractCycleState.QuotaEarned;
            CrewWallet.Value = CrewWalletPersistence.Balance;
            RunsRemaining.Value = ContractCycleState.RunsRemaining;
            ActiveModifier.Value = (byte)ContractCycleState.ActiveModifier;
        }

        private void PushWalletIfAuthority(int nextWallet)
        {
            if (NetworkObject == null || !IsSpawned || !IsServerInitialized) return;
            if (CrewWallet.Value != nextWallet) CrewWallet.Value = nextWallet;
        }

        private void HandleAnyChanged(int prev, int next, bool asServer)
        {
            if (asServer) return;
            ContractCycleState.ApplyNetworkSnapshot(
                CurrentCycle.Value,
                RunInCycle.Value,
                QuotaTarget.Value,
                QuotaEarned.Value,
                CrewWallet.Value,
                (ContractModifier)ActiveModifier.Value);
        }

        private void HandleWalletChanged(int prev, int next, bool asServer)
        {
            if (asServer) return;
            CrewWalletPersistence.SetBalance(next);
        }

        private void HandleModChanged(byte prev, byte next, bool asServer)
        {
            if (asServer) return;
            ContractCycleState.ApplyNetworkSnapshot(
                CurrentCycle.Value,
                RunInCycle.Value,
                QuotaTarget.Value,
                QuotaEarned.Value,
                CrewWallet.Value,
                (ContractModifier)next);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerStartNewContractRpc()
        {
            ContractCycleState.StartNewContract();
            PushLocalToServerIfAuthority();
        }
    }
}
