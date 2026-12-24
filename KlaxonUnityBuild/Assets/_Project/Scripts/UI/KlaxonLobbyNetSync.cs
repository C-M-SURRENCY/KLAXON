using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Items;
using Klaxon.Networking;
using UnityEngine;

namespace Klaxon.UI
{
    /// <summary>
    /// Server-authoritative FishNet sync for StagingLobby.unity:
    /// - Shared crew Rubles wallet (SyncVar&lt;int&gt;) mirrored to CrewWalletPersistence &amp; diegetic board.
    /// - Quartermaster purchases (ServerRpc -> validates &amp; deducts -> ObserversRpc clerk reaction + delivery tray spawn).
    /// - TruckCargoCrate manifest (SyncList&lt;int&gt;) replicated to STW readout &amp; carried across Deploy to Phase1_GreyboxTest.
    /// - Deploy lever readiness (X/N READY) + synchronized fade + LoadGlobalScenes("Phase1_GreyboxTest").
    /// </summary>
    public sealed class KlaxonLobbyNetSync : NetworkBehaviour
    {
        public readonly SyncVar<int> SyncCrewRubles = new SyncVar<int>(CrewWalletPersistence.DefaultStartingRubles);
        public readonly SyncVar<int> SyncReadyCount = new SyncVar<int>(1);
        public readonly SyncVar<int> SyncTotalPlayers = new SyncVar<int>(1);
        public readonly SyncVar<byte> SyncDestination = new SyncVar<byte>(0);
        public readonly SyncList<int> SyncCrateKinds = new SyncList<int>();

        [SerializeField] private QuartermasterShopController shopController;
        [SerializeField] private QuartermasterNPC quartermasterNpc;
        [SerializeField] private TruckCargoCrate cargoCrate;
        [SerializeField] private LobbyDeployStation deployStation;
        [SerializeField] private DriverDispatchController dispatchController;
        [SerializeField] private CabDividerGate cabDivider;
        [SerializeField] private FortunaSlotMachine fortunaMachine;

        private bool _deployQueued;
        private float _deployFadeTimer;
        private int _lastCrateCount = -1;
        private bool _fortunaSpinActive;
        private int _pendingFortunaPayout;

        private void Awake()
        {
            ResolveRefs();
            SyncCrewRubles.OnChange += HandleRublesChanged;
            SyncReadyCount.OnChange += (_, __, ___) => RefreshSessionCounts();
            SyncTotalPlayers.OnChange += (_, __, ___) => RefreshSessionCounts();
            SyncDestination.OnChange += HandleDestinationChanged;
        }

        private void HandleDestinationChanged(byte prev, byte next, bool asServer)
        {
            ContractCycleState.SetSelectedDestination((BunkerDestination)next);
        }

        private void ResolveRefs()
        {
            if (shopController == null) shopController = FindAnyObjectByType<QuartermasterShopController>();
            if (quartermasterNpc == null) quartermasterNpc = FindAnyObjectByType<QuartermasterNPC>();
            if (cargoCrate == null) cargoCrate = FindAnyObjectByType<TruckCargoCrate>();
            if (deployStation == null) deployStation = FindAnyObjectByType<LobbyDeployStation>();
            if (dispatchController == null) dispatchController = FindAnyObjectByType<DriverDispatchController>();
            if (cabDivider == null) cabDivider = FindAnyObjectByType<CabDividerGate>();
            if (fortunaMachine == null) fortunaMachine = FindAnyObjectByType<FortunaSlotMachine>();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _deployQueued = false;
            _deployFadeTimer = 0f;
            _fortunaSpinActive = false;
            _pendingFortunaPayout = 0;
            LobbySessionState.ActiveSeed = 0; // Always roll a fresh procedural seed per run on dispatch!
            SyncCrewRubles.Value = CrewWalletPersistence.Balance;
            SyncTotalPlayers.Value = Mathf.Max(1, ServerManager != null ? ServerManager.Clients.Count : 1);
            SyncReadyCount.Value = 1;
            SyncDestination.Value = (byte)ContractCycleState.SelectedDestination;
            HookLocalLobbyHandlers();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ResolveRefs();
            CrewWalletPersistence.SetBalance(SyncCrewRubles.Value);
            RefreshSessionCounts();
            HookLocalLobbyHandlers();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            UnhookLocalLobbyHandlers();
        }

        private void HookLocalLobbyHandlers()
        {
            if (shopController != null)
            {
                shopController.ExternalPurchaseHandler = HandlePurchaseRequest;
                shopController.ExternalDevGrantHandler = HandleDevGrantRequest;
            }

            if (deployStation != null)
            {
                deployStation.ExternalDeployHandler = HandleDeployRequest;
            }

            if (dispatchController != null)
            {
                dispatchController.ExternalDestinationChangedHandler = HandleDestinationSelected;
                dispatchController.ExternalConfirmDispatchHandler = HandleConfirmDispatch;
            }

            if (fortunaMachine != null)
            {
                fortunaMachine.ExternalSpinHandler = HandleFortunaSpinRequest;
                fortunaMachine.OnServerGrantPayout = HandleFortunaPayoutComplete;
            }
        }

        private void UnhookLocalLobbyHandlers()
        {
            if (shopController != null)
            {
                shopController.ExternalPurchaseHandler = null;
                shopController.ExternalDevGrantHandler = null;
            }

            if (deployStation != null)
            {
                deployStation.ExternalDeployHandler = null;
            }

            if (dispatchController != null)
            {
                dispatchController.ExternalDestinationChangedHandler = null;
                dispatchController.ExternalConfirmDispatchHandler = null;
            }

            if (fortunaMachine != null)
            {
                fortunaMachine.ExternalSpinHandler = null;
                fortunaMachine.OnServerGrantPayout = null;
            }
        }

        private void HandleFortunaSpinRequest(int betRub)
        {
            if (IsClientInitialized)
            {
                ServerRequestFortunaSpinRpc(betRub);
            }
        }

        private void HandleFortunaPayoutComplete(int _)
        {
            if (!IsServerInitialized || !_fortunaSpinActive) return;
            _fortunaSpinActive = false;
            if (_pendingFortunaPayout > 0)
            {
                SyncCrewRubles.Value += _pendingFortunaPayout;
                CrewWalletPersistence.SetBalance(SyncCrewRubles.Value);
                _pendingFortunaPayout = 0;
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestFortunaSpinRpc(int betRub)
        {
            if (_fortunaSpinActive) return;
            if (betRub != 25 && betRub != 50 && betRub != 100) betRub = 50;
            if (SyncCrewRubles.Value < betRub)
            {
                RpcQuartermasterReaction("No cash.", 2, false, 0);
                return;
            }

            SyncCrewRubles.Value -= betRub;
            CrewWalletPersistence.SetBalance(SyncCrewRubles.Value);
            _fortunaSpinActive = true;

            FortunaSlotMachine.RollOutcome(betRub, out FortunaSymbol r0, out FortunaSymbol r1, out FortunaSymbol r2, out int payout, out WorldItemKind prize);
            _pendingFortunaPayout = payout;
            RpcStartFortunaSpin(betRub, (byte)r0, (byte)r1, (byte)r2, payout, (int)prize);
        }

        [ObserversRpc]
        private void RpcStartFortunaSpin(int betRub, byte r0, byte r1, byte r2, int payoutRub, int prizeKindInt)
        {
            ResolveRefs();
            fortunaMachine?.BeginSyncedSpin(betRub, (FortunaSymbol)r0, (FortunaSymbol)r1, (FortunaSymbol)r2, payoutRub, (WorldItemKind)prizeKindInt, creditLocallyOnEnd: false);
        }

        private void HandleDestinationSelected(BunkerDestination dest)
        {
            if (IsServerInitialized)
            {
                byte clamped = (byte)Mathf.Clamp((int)dest, 0, 2);
                SyncDestination.Value = clamped;
                ContractCycleState.SetSelectedDestination((BunkerDestination)clamped);
            }
            else if (IsClientInitialized)
            {
                ServerSetDestinationRpc((byte)dest);
            }
        }

        private void HandleConfirmDispatch(BunkerDestination dest)
        {
            if (IsServerInitialized)
            {
                ServerBeginDeployInternal((byte)dest);
            }
            else if (IsClientInitialized)
            {
                ServerRequestDeployRpc((byte)dest);
            }
            else
            {
                ContractCycleState.SetSelectedDestination(dest);
                deployStation?.ExecuteLocalDeploySequence();
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerSetDestinationRpc(byte destByte)
        {
            byte clamped = (byte)Mathf.Clamp(destByte, 0, 2);
            SyncDestination.Value = clamped;
            ContractCycleState.SetSelectedDestination((BunkerDestination)clamped);
        }

        private void HandleRublesChanged(int prev, int next, bool asServer)
        {
            CrewWalletPersistence.SetBalance(next);
        }

        private void RefreshSessionCounts()
        {
            LobbySessionState.ReadyPlayerCount = Mathf.Max(1, SyncReadyCount.Value);
            LobbySessionState.TotalConnectedPlayers = Mathf.Max(1, SyncTotalPlayers.Value);
        }

        private bool HandlePurchaseRequest(WorldItemKind kind)
        {
            if (!IsClientInitialized) return false;
            int price = QuartermasterShopController.GetPrice(kind);
            if (price < 0) return false;
            ServerRequestBuyItemRpc((int)kind);
            return SyncCrewRubles.Value >= price;
        }

        private void HandleDevGrantRequest()
        {
#if UNITY_EDITOR || DEBUG_CHEATS
            if (IsClientInitialized) ServerRequestDevGrantRpc();
#endif
        }

        private void HandleDeployRequest()
        {
            byte destByte = (byte)ContractCycleState.SelectedDestination;
            if (IsServerInitialized) ServerBeginDeployInternal(destByte);
            else if (IsClientInitialized) ServerRequestDeployRpc(destByte);
            else deployStation?.ExecuteLocalDeploySequence();
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestBuyItemRpc(int itemKindInt)
        {
            WorldItemKind kind = (WorldItemKind)itemKindInt;
            int price = QuartermasterShopController.GetPrice(kind);
            if (price < 0) return;

            if (SyncCrewRubles.Value < price)
            {
                RpcQuartermasterReaction("No cash.", 2, false, itemKindInt);
                return;
            }

            SyncCrewRubles.Value -= price;
            CrewWalletPersistence.SetBalance(SyncCrewRubles.Value);
            RpcQuartermasterReaction("Break it, buy it.", 1, true, itemKindInt);
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestDevGrantRpc()
        {
#if UNITY_EDITOR || DEBUG_CHEATS
            SyncCrewRubles.Value += 250;
            CrewWalletPersistence.SetBalance(SyncCrewRubles.Value);
#endif
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestDeployRpc(byte destByte)
        {
            ServerBeginDeployInternal(destByte);
        }

        private void ServerBeginDeployInternal(byte destByte)
        {
            if (_deployQueued) return;
            _deployQueued = true;
            _deployFadeTimer = 0f;

            byte clampedDest = (byte)Mathf.Clamp(destByte, 0, 2);
            SyncDestination.Value = clampedDest;
            ContractCycleState.SetSelectedDestination((BunkerDestination)clampedDest);

            // Snapshot truck crate manifest on server so every client carries the exact stowed gear into the sector!
            SyncCrateKinds.Clear();
            var stowed = new List<WorldItemKind>();
            if (cargoCrate != null)
            {
                stowed = cargoCrate.GetStowedKinds();
                for (int i = 0; i < stowed.Count; i++) SyncCrateKinds.Add((int)stowed[i]);
            }

            int[] kindsArr = new int[stowed.Count];
            for (int i = 0; i < stowed.Count; i++) kindsArr[i] = (int)stowed[i];
            int deploySeed = ProceduralBunkerRuntimeBuilder.PickFreshSeed();
            LobbySessionState.ActiveSeed = deploySeed;
            RpcBeginSyncedDeploy(kindsArr, deploySeed, clampedDest);
        }

        [ObserversRpc]
        private void RpcQuartermasterReaction(string barkLine, int reactMode, bool spawnItem, int itemKindInt)
        {
            ResolveRefs();
            quartermasterNpc?.PlayNetworkReaction(barkLine, reactMode);
            if (spawnItem)
            {
                shopController?.SpawnOnDeliveryTrayPublic((WorldItemKind)itemKindInt);
            }
        }

        [ObserversRpc]
        private void RpcBeginSyncedDeploy(int[] stowedKinds, int sectorSeed, byte destByte)
        {
            ResolveRefs();
            ContractCycleState.SetSelectedDestination((BunkerDestination)Mathf.Clamp(destByte, 0, 2));
            LobbySessionState.ActiveSeed = sectorSeed;
            // Save local held inventory + authoritative stowed crate manifest for Phase1_GreyboxTest!
            PlayerInventory inv = FindAnyObjectByType<PlayerInventory>();
            var crateList = new List<WorldItemKind>(stowedKinds != null ? stowedKinds.Length : 0);
            if (stowedKinds != null)
            {
                for (int i = 0; i < stowedKinds.Length; i++) crateList.Add((WorldItemKind)stowedKinds[i]);
            }

            CargoCarryOverPersistence.SaveForDeploy(inv != null ? inv.GetHeldItemKinds() : null, crateList);
            cabDivider?.SlamClosed(playAudio: true);
            deployStation?.ExecuteLocalDeploySequence();
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerTriggerCrewRitualRpc(byte kindByte, Vector3 worldPos, FishNet.Connection.NetworkConnection sender = null)
        {
            RpcPlayCrewRitual(kindByte, worldPos, sender != null ? sender.ClientId : -1);
        }

        [ObserversRpc]
        private void RpcPlayCrewRitual(byte kindByte, Vector3 worldPos, int originClientId)
        {
            if (ClientManager != null && ClientManager.Connection != null && ClientManager.Connection.ClientId == originClientId)
            {
                return;
            }

            CrewRitualController ritual = FindAnyObjectByType<CrewRitualController>();
            ritual?.PlayRemoteRitual(kindByte, worldPos);
        }

        private void Update()
        {
            if (!IsServerInitialized) return;

            int count = ServerManager != null ? Mathf.Max(1, ServerManager.Clients.Count) : 1;
            if (SyncTotalPlayers.Value != count) SyncTotalPlayers.Value = count;

            // Keep SyncCrateKinds mirroring the host's authoritative TruckCargoCrate.
            if (cargoCrate != null && cargoCrate.StowedCount != _lastCrateCount)
            {
                _lastCrateCount = cargoCrate.StowedCount;
                SyncCrateKinds.Clear();
                List<WorldItemKind> list = cargoCrate.GetStowedKinds();
                for (int i = 0; i < list.Count; i++) SyncCrateKinds.Add((int)list[i]);
            }

            if (_deployQueued)
            {
                _deployFadeTimer += Time.deltaTime;
                if (_deployFadeTimer >= 1.05f)
                {
                    _deployQueued = false;
                    if (KlaxonNetworkBootstrap.Instance != null)
                    {
                        KlaxonNetworkBootstrap.Instance.LoadGlobalScene(KlaxonNetworkBootstrap.SectorSceneName);
                    }
                }
            }
        }
    }
}
