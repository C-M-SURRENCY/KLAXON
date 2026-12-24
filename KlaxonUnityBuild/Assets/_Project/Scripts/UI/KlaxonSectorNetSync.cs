using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using Klaxon.AI;
using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Items;
using Klaxon.Networking;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.UI
{
    /// <summary>
    /// Server-authoritative FishNet sync bridge for Phase1_GreyboxTest.unity:
    /// - Replicates SovietTruckIntro timeline &amp; synchronized Tab skip.
    /// - Enforces single-owner BombDolly Rigidbody physics on server, smooth client interpolation,
    ///   atomic 4-slot HandleGripNet mask, heat/integrity/state, and one-shot ObserversRpc juice/detonation.
    /// - Replicates ManualDoorLeaf angles/states, LootContainer open state, ContainmentCradleZone lock,
    ///   Act 2 Coolant Breakers &amp; Stabilizer Rods, Act 3 Evac countdown, BreakableVentGrate burst,
    ///   GeigerHunterAI pose/state/hunch, and synchronized Win/Loss debrief &amp; return-to-lobby transitions.
    /// </summary>
    public sealed class KlaxonSectorNetSync : NetworkBehaviour
    {
        // Truck & Sector SyncVars
        public readonly SyncVar<int> SyncSectorSeed = new SyncVar<int>(0);
        public readonly SyncVar<byte> SyncDestination = new SyncVar<byte>(0);
        public readonly SyncVar<byte> SyncTruckPhase = new SyncVar<byte>((byte)TruckIntroPhase.Idle);
        public readonly SyncVar<float> SyncTruckProgress = new SyncVar<float>(0f);
        public readonly SyncVar<bool> SyncBombCradled = new SyncVar<bool>(false);
        public readonly SyncVar<int> SyncStationsMask = new SyncVar<int>(0);
        public readonly SyncVar<float> SyncEvacRemaining = new SyncVar<float>(0f);

        // Bomb Dolly SyncVars
        public readonly SyncVar<Vector3> SyncDollyPos = new SyncVar<Vector3>();
        public readonly SyncVar<Quaternion> SyncDollyRot = new SyncVar<Quaternion>(Quaternion.identity);
        public readonly SyncVar<float> SyncBombHeat = new SyncVar<float>(GameConstants.BOMB_HEAT_START);
        public readonly SyncVar<float> SyncIntegrityHp = new SyncVar<float>(GameConstants.INTEGRITY_START_HP);
        public readonly SyncVar<byte> SyncIntegrityTier = new SyncVar<byte>(0);
        public readonly SyncVar<byte> SyncDollyState = new SyncVar<byte>(0);
        public readonly SyncVar<int> SyncHandlesMask = new SyncVar<int>(0);

        // Hunter SyncVars
        public readonly SyncVar<Vector3> SyncHunterPos = new SyncVar<Vector3>();
        public readonly SyncVar<float> SyncHunterYaw = new SyncVar<float>(0f);
        public readonly SyncVar<byte> SyncHunterState = new SyncVar<byte>(0);
        public readonly SyncVar<float> SyncHunterSpeed = new SyncVar<float>(0f);
        public readonly SyncVar<float> SyncHunterStride = new SyncVar<float>(0f);
        public readonly SyncVar<bool> SyncHunterCrawling = new SyncVar<bool>(false);
        public readonly SyncVar<bool> SyncHunterHiddenInVent = new SyncVar<bool>(false);

        // Watchman SyncVars (Section 8)
        public readonly SyncVar<bool> SyncWatchmanActive = new SyncVar<bool>(false);
        public readonly SyncVar<Vector3> SyncWatchmanPos = new SyncVar<Vector3>();
        public readonly SyncVar<float> SyncWatchmanYaw = new SyncVar<float>(0f);
        public readonly SyncVar<byte> SyncWatchmanState = new SyncVar<byte>(0);
        public readonly SyncVar<bool> SyncContainmentDoorOpen = new SyncVar<bool>(false);

        private readonly HandleGripNet _handleLocks = new HandleGripNet();
        private ProceduralBunkerRuntimeBuilder _bunkerBuilder;
        private SovietTruckIntro _truck;
        private BombDollyController _dolly;
        private GeigerHunterAI _hunter;
        private WatchmanAI _watchman;
        private BreakableVentGrate _ventGrate;
        private SectorLoopController _sectorLoop;
        private ManualDoorLeaf[] _doorLeaves;
        private LootContainer[] _containers;
        private ContainmentStationInteractable[] _stations;
        private float _snapshotTimer;
        private float _doorSyncTimer;
        private bool _grateBreakSent;
        private bool _detonationSent;
        private bool _serverSubscribed;

        private void Awake()
        {
            SyncSectorSeed.OnChange += HandleSectorSeedChanged;
            SyncDestination.OnChange += HandleDestinationChanged;
            ProceduralBunkerRuntimeBuilder.OnBunkerGenerated += HandleBunkerGenerated;
        }

        private void OnDestroy()
        {
            SyncSectorSeed.OnChange -= HandleSectorSeedChanged;
            SyncDestination.OnChange -= HandleDestinationChanged;
            ProceduralBunkerRuntimeBuilder.OnBunkerGenerated -= HandleBunkerGenerated;
        }

        private void HandleDestinationChanged(byte prev, byte next, bool asServer)
        {
            if (asServer) return;
            ContractCycleState.SetSelectedDestination((BunkerDestination)Mathf.Clamp(next, 0, 2));
        }

        private void HandleSectorSeedChanged(int prev, int next, bool asServer)
        {
            if (asServer || next == 0) return;
            ContractCycleState.SetSelectedDestination((BunkerDestination)Mathf.Clamp(SyncDestination.Value, 0, 2));
            LobbySessionState.ActiveSeed = next;
            if (_bunkerBuilder == null) _bunkerBuilder = FindAnyObjectByType<ProceduralBunkerRuntimeBuilder>();
            if (_bunkerBuilder != null && _bunkerBuilder.CurrentSeed != next)
            {
                _bunkerBuilder.BuildForSeed(next);
            }
        }

        private void HandleBunkerGenerated(int seed)
        {
            _ventGrate = null;
            _doorLeaves = null;
            _containers = null;
            _stations = null;
            ResolveSceneRefs();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ResolveSceneRefs();
            int seed = LobbySessionState.ActiveSeed != 0
                ? LobbySessionState.ActiveSeed
                : ProceduralBunkerRuntimeBuilder.PickFreshSeed();
            if (seed == 0) seed = 198601;
            LobbySessionState.ActiveSeed = seed;
            SyncDestination.Value = (byte)ContractCycleState.SelectedDestination;
            SyncSectorSeed.Value = seed;
            if (_bunkerBuilder != null && _bunkerBuilder.CurrentSeed != seed)
            {
                _bunkerBuilder.BuildForSeed(seed);
            }

            if (_dolly != null) _dolly.SetClientNetworkMirror(false);
            if (_hunter != null) _hunter.SetClientNetworkMirror(false);
            if (_watchman != null) _watchman.SetActiveForRun(false, Vector3.zero);
            if (!_serverSubscribed && ServerManager != null)
            {
                ServerManager.OnRemoteConnectionState += HandleRemoteClientState;
                _serverSubscribed = true;
            }
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (_serverSubscribed && ServerManager != null)
            {
                ServerManager.OnRemoteConnectionState -= HandleRemoteClientState;
                _serverSubscribed = false;
            }

            _handleLocks.ClearAll();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ResolveSceneRefs();
            if (!IsServerInitialized)
            {
                ContractCycleState.SetSelectedDestination((BunkerDestination)Mathf.Clamp(SyncDestination.Value, 0, 2));
                if (SyncSectorSeed.Value != 0 && _bunkerBuilder != null && _bunkerBuilder.CurrentSeed != SyncSectorSeed.Value)
                {
                    LobbySessionState.ActiveSeed = SyncSectorSeed.Value;
                    _bunkerBuilder.BuildForSeed(SyncSectorSeed.Value);
                }

                if (_dolly != null) _dolly.SetClientNetworkMirror(true);
                if (_hunter != null) _hunter.SetClientNetworkMirror(true);
                if (_watchman != null) _watchman.SetActiveForRun(false, Vector3.zero);
            }
        }

        private void ResolveSceneRefs()
        {
            if (_bunkerBuilder == null) _bunkerBuilder = FindAnyObjectByType<ProceduralBunkerRuntimeBuilder>();
            if (_truck == null) _truck = FindAnyObjectByType<SovietTruckIntro>();
            if (_dolly == null) _dolly = FindAnyObjectByType<BombDollyController>();
            if (_hunter == null) _hunter = FindAnyObjectByType<GeigerHunterAI>();
            if (_watchman == null) _watchman = FindAnyObjectByType<WatchmanAI>();
            if (_ventGrate == null) _ventGrate = FindAnyObjectByType<BreakableVentGrate>();
            if (_sectorLoop == null) _sectorLoop = FindAnyObjectByType<SectorLoopController>();
            if (_doorLeaves == null || _doorLeaves.Length == 0) _doorLeaves = FindObjectsByType<ManualDoorLeaf>();
            if (_containers == null || _containers.Length == 0) _containers = FindObjectsByType<LootContainer>();
            if (_stations == null || _stations.Length == 0) _stations = FindObjectsByType<ContainmentStationInteractable>();
        }

        private void HandleRemoteClientState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped || conn == null) return;
            if (_handleLocks.ReleaseAllForClient(conn.ClientId) > 0)
            {
                SyncHandlesMask.Value = _handleLocks.ActiveBitmask;
            }
        }

        private void Update()
        {
            if (!IsClientInitialized && !IsServerInitialized) return;
            ResolveSceneRefs();

            // Synchronized Tab intro skip
            if (IsClientInitialized && _truck != null && _truck.IsPlayingIntro &&
                Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
            {
                ServerSkipTruckIntroRpc();
            }

            if (IsServerInitialized)
            {
                TickServerReplication(Time.deltaTime);
            }
            else if (IsClientInitialized)
            {
                ApplyClientSnapshots();
            }
        }

        private void TickServerReplication(float dt)
        {
            _snapshotTimer += dt;
            if (_snapshotTimer >= 0.05f) // ~20 Hz compact snapshot
            {
                _snapshotTimer = 0f;

                if (_truck != null)
                {
                    SyncTruckPhase.Value = (byte)_truck.Phase;
                    SyncTruckProgress.Value = _truck.NormalizedProgress;
                }

                if (_dolly != null)
                {
                    SyncDollyPos.Value = _dolly.transform.position;
                    SyncDollyRot.Value = _dolly.transform.rotation;
                    SyncBombHeat.Value = Mathf.Round(_dolly.HeatPct * 4f) * 0.25f;
                    SyncIntegrityHp.Value = _dolly.IntegrityHp;
                    SyncIntegrityTier.Value = (byte)_dolly.Tier;
                    SyncDollyState.Value = (byte)_dolly.State;
                    SyncHandlesMask.Value = _handleLocks.ActiveBitmask;

                    if (_dolly.State == DollyState.Detonated && !_detonationSent)
                    {
                        _detonationSent = true;
                        RpcTriggerDetonation(_dolly.transform.position);
                    }
                }

                if (_hunter != null)
                {
                    SyncHunterPos.Value = _hunter.transform.position;
                    SyncHunterYaw.Value = _hunter.transform.eulerAngles.y;
                    SyncHunterState.Value = (byte)_hunter.State;
                    SyncHunterSpeed.Value = _hunter.CurrentMoveSpeed;
                    SyncHunterStride.Value = _hunter.StridePhase;
                    SyncHunterCrawling.Value = _hunter.IsCrawling;
                    SyncHunterHiddenInVent.Value = _hunter.IsHiddenInVent;
                }

                if (_watchman != null)
                {
                    SyncWatchmanActive.Value = _watchman.IsActiveForRun;
                    SyncWatchmanPos.Value = _watchman.transform.position;
                    SyncWatchmanYaw.Value = _watchman.transform.eulerAngles.y;
                    SyncWatchmanState.Value = (byte)_watchman.State;
                }

                GameObject cdGo = GameObject.Find("BlastDoor_CONTAINMENT_FINAL");
                if (cdGo != null)
                {
                    BlastDoorBulkhead cd = cdGo.GetComponent<BlastDoorBulkhead>();
                    if (cd != null) SyncContainmentDoorOpen.Value = cd.IsOpen || cd.State == BlastDoorState.Opening;
                }

                if (_ventGrate != null && _ventGrate.IsBroken && !_grateBreakSent)
                {
                    _grateBreakSent = true;
                    RpcBreakVentGrate(-_ventGrate.transform.right);
                }

                if (_sectorLoop != null)
                {
                    SyncEvacRemaining.Value = _sectorLoop.EvacRemainingSec;
                    SyncBombCradled.Value = _sectorLoop.Phase != SectorPhase.EntryHaul;
                }

                if (_stations != null)
                {
                    int mask = 0;
                    for (int i = 0; i < _stations.Length && i < 16; i++)
                    {
                        if (_stations[i] != null && _stations[i].IsCompleted) mask |= 1 << i;
                    }

                    SyncStationsMask.Value = mask;
                }
            }

            // Replicate active door/container states at low frequency (~5 Hz)
            _doorSyncTimer += dt;
            if (_doorSyncTimer >= 0.20f)
            {
                _doorSyncTimer = 0f;
                if (_doorLeaves != null)
                {
                    for (int i = 0; i < _doorLeaves.Length; i++)
                    {
                        ManualDoorLeaf leaf = _doorLeaves[i];
                        if (leaf != null && !leaf.IsClosed)
                        {
                            RpcSyncDoorLeaf(i, (byte)leaf.LeafState, leaf.AngleDeg, leaf.AngleDeg >= 0f ? 1f : -1f, Channel.Unreliable);
                        }
                    }
                }
            }
        }

        private void ApplyClientSnapshots()
        {
            if (_truck != null)
            {
                _truck.ApplyNetworkPhase((TruckIntroPhase)SyncTruckPhase.Value, SyncTruckProgress.Value);
            }

            if (_dolly != null)
            {
                _dolly.ApplyNetworkSnapshot(
                    SyncDollyPos.Value,
                    SyncDollyRot.Value,
                    SyncBombHeat.Value,
                    SyncIntegrityHp.Value,
                    (IntegrityTier)SyncIntegrityTier.Value,
                    (DollyState)SyncDollyState.Value,
                    SyncHandlesMask.Value);
            }

            if (_hunter != null)
            {
                _hunter.ApplyNetworkSnapshot(
                    SyncHunterPos.Value,
                    SyncHunterYaw.Value,
                    (HunterState)SyncHunterState.Value,
                    SyncHunterSpeed.Value,
                    SyncHunterStride.Value,
                    SyncHunterCrawling.Value,
                    SyncHunterHiddenInVent.Value);
            }

            if (_watchman != null)
            {
                _watchman.ApplyNetworkSnapshot(
                    SyncWatchmanActive.Value,
                    SyncWatchmanPos.Value,
                    SyncWatchmanYaw.Value,
                    (WatchmanState)SyncWatchmanState.Value);
            }

            GameObject cdGoClient = GameObject.Find("BlastDoor_CONTAINMENT_FINAL");
            if (cdGoClient != null)
            {
                BlastDoorBulkhead cdClient = cdGoClient.GetComponent<BlastDoorBulkhead>();
                if (cdClient != null)
                {
                    if (SyncContainmentDoorOpen.Value && cdClient.IsClosed) cdClient.ForceOpen();
                    else if (!SyncContainmentDoorOpen.Value && cdClient.IsOpen) cdClient.ForceClose();
                }
            }

            if (_stations != null)
            {
                int mask = SyncStationsMask.Value;
                bool armed = SyncBombCradled.Value;
                for (int i = 0; i < _stations.Length && i < 16; i++)
                {
                    if (_stations[i] != null)
                    {
                        _stations[i].ApplyNetworkState(armed, (mask & (1 << i)) != 0);
                    }
                }
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerSkipTruckIntroRpc()
        {
            if (_truck != null && _truck.IsPlayingIntro)
            {
                _truck.SkipIntro();
                RpcSkipTruckIntro();
            }
        }

        [ObserversRpc]
        private void RpcSkipTruckIntro()
        {
            if (!IsServerInitialized && _truck != null && _truck.IsPlayingIntro)
            {
                _truck.SkipIntro();
            }
        }

        [ObserversRpc]
        private void RpcBreakVentGrate(Vector3 outwardDir)
        {
            if (!IsServerInitialized && _ventGrate != null && !_ventGrate.IsBroken)
            {
                _ventGrate.BreakOpen(outwardDir);
            }
        }

        [ObserversRpc]
        private void RpcTriggerDetonation(Vector3 blastOrigin)
        {
            if (!IsServerInitialized && _dolly != null)
            {
                _dolly.ForceImmediateDetonation("THERMAL RUNAWAY");
            }
        }

        [ObserversRpc]
        private void RpcSyncDoorLeaf(int idx, byte stateByte, float angleDeg, float targetSign, Channel channel = Channel.Unreliable)
        {
            if (IsServerInitialized || _doorLeaves == null || idx < 0 || idx >= _doorLeaves.Length) return;
            _doorLeaves[idx]?.ApplyNetworkState((ManualDoorLeafState)stateByte, angleDeg, targetSign);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerOpenContainerRpc(int containerIdx)
        {
            if (_containers == null || containerIdx < 0 || containerIdx >= _containers.Length) return;
            if (_containers[containerIdx] != null && !_containers[containerIdx].IsOpen)
            {
                _containers[containerIdx].ApplyNetworkOpen();
                RpcOpenContainer(containerIdx);
            }
        }

        [ObserversRpc]
        private void RpcOpenContainer(int containerIdx)
        {
            if (!IsServerInitialized && _containers != null && containerIdx >= 0 && containerIdx < _containers.Length)
            {
                _containers[containerIdx]?.ApplyNetworkOpen();
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestClaimDollyHandleRpc(int slot, bool preferFront, NetworkConnection sender = null)
        {
            if (sender == null) return;
            bool ok = slot >= 0
                ? _handleLocks.TryClaim(slot, sender.ClientId)
                : _handleLocks.TryClaimNearestFree(sender.ClientId, preferFront, out slot);
            if (ok) SyncHandlesMask.Value = _handleLocks.ActiveBitmask;
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestReleaseDollyHandleRpc(int slot, NetworkConnection sender = null)
        {
            if (sender == null) return;
            bool ok = slot >= 0
                ? _handleLocks.Release(slot, sender.ClientId)
                : _handleLocks.ReleaseAllForClient(sender.ClientId) > 0;
            if (ok) SyncHandlesMask.Value = _handleLocks.ActiveBitmask;
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestReturnToLobbyRpc()
        {
            LobbySessionState.ActiveSeed = 0;
            if (KlaxonNetworkBootstrap.Instance != null)
            {
                KlaxonNetworkBootstrap.Instance.LoadGlobalScene(KlaxonNetworkBootstrap.LobbySceneName);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRequestRetrySectorRpc()
        {
            // Force a fresh procedural seed on retry!
            int nextSeed = (System.Environment.TickCount ^ UnityEngine.Random.Range(1, int.MaxValue)) & 0x7FFFFFFF;
            LobbySessionState.ActiveSeed = nextSeed == 0 ? 198602 : nextSeed;
            if (KlaxonNetworkBootstrap.Instance != null)
            {
                KlaxonNetworkBootstrap.Instance.LoadGlobalScene(KlaxonNetworkBootstrap.SectorSceneName);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerTriggerCrewRitualRpc(byte kindByte, Vector3 worldPos, NetworkConnection sender = null)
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
    }
}
