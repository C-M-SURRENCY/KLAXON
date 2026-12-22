using FishNet.Connection;
using FishNet.Managing;
using FishNet.Object;
using FishNet.Transporting;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Networking
{
    public enum KlaxonTransportMode
    {
        LocalTugboat,
        SteamFacepunch
    }

    /// <summary>
    /// Initializes FishNet with a dual-transport setup:
    /// - LocalTugboat (UDP 127.0.0.1:7770) for 2-instance local Host + Client testing without Steam
    /// - SteamFacepunch (FishyFacepunch / Facepunch.Steamworks P2P relay) for Steam friends-only lobbies
    /// Handles graceful teardown and exposes live role, ping, client count, and transport status.
    /// </summary>
    public sealed class KlaxonNetworkBootstrap : MonoBehaviour
    {
        [Header("FishNet References")]
        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private Multipass multipass;
        [SerializeField] private Tugboat tugboatTransport;
        [SerializeField] private FishyFacepunch.FishyFacepunch fishyFacepunchTransport;
        [SerializeField] private SteamLobbyService steamLobbyService;

        [Header("Local Dev Defaults")]
        [SerializeField] private string localAddress = "127.0.0.1";
        [SerializeField] private ushort localPort = 7770;
        [SerializeField] private int maxPlayers = GameConstants.MAX_PLAYERS;

        [Header("Spawnable Registration")]
        [SerializeField] private NetworkObject[] runtimeSpawnables;

        private KlaxonTransportMode _activeMode = KlaxonTransportMode.LocalTugboat;
        private string _statusMessage = "Offline";
        private bool _subscribed;

        public KlaxonTransportMode ActiveMode => _activeMode;
        public string StatusMessage => _statusMessage;
        public NetworkManager NetworkManager => networkManager;
        public SteamLobbyService SteamLobby => steamLobbyService;
        public bool IsServerRunning => networkManager != null && networkManager.ServerManager.Started;
        public bool IsClientRunning => networkManager != null && networkManager.ClientManager.Started;
        public bool IsHost => IsServerRunning && IsClientRunning;

        public string RoleLabel
        {
            get
            {
                if (IsHost) return "HOST";
                if (IsServerRunning) return "SERVER";
                if (IsClientRunning) return "CLIENT";
                return "OFFLINE";
            }
        }

        public string ActiveTransportName => _activeMode == KlaxonTransportMode.LocalTugboat
            ? "Tugboat (UDP)"
            : "FishyFacepunch (Steam P2P)";

        public long PingMs
        {
            get
            {
                if (networkManager == null || !IsClientRunning || networkManager.TimeManager == null)
                {
                    return 0;
                }

                return networkManager.TimeManager.RoundTripTime;
            }
        }

        public int ConnectedClientCount
        {
            get
            {
                if (networkManager == null || !IsServerRunning)
                {
                    return 0;
                }

                return networkManager.ServerManager.Clients.Count;
            }
        }

        private void Awake()
        {
            EnsureReferences();
            SubscribeCallbacks();
        }

        private void OnDestroy()
        {
            ShutdownAll();
            UnsubscribeCallbacks();
        }

        private void OnApplicationQuit()
        {
            ShutdownAll();
        }

        public void SetReferences(
            NetworkManager nm,
            Multipass mp,
            Tugboat tb,
            FishyFacepunch.FishyFacepunch ff,
            SteamLobbyService steamLobby)
        {
            UnsubscribeCallbacks();
            networkManager = nm;
            multipass = mp;
            tugboatTransport = tb;
            fishyFacepunchTransport = ff;
            steamLobbyService = steamLobby;
            SubscribeCallbacks();
        }

        public void HostLocal()
        {
            EnsureReferences();
            if (networkManager == null)
            {
                _statusMessage = "Missing NetworkManager.";
                return;
            }

            ShutdownAll();
            _activeMode = KlaxonTransportMode.LocalTugboat;
            SelectTransport(KlaxonTransportMode.LocalTugboat);

            if (tugboatTransport != null)
            {
                tugboatTransport.SetMaximumClients(maxPlayers);
                tugboatTransport.SetPort(localPort);
                tugboatTransport.SetClientAddress(localAddress);
            }

            bool serverOk = networkManager.ServerManager.StartConnection();
            bool clientOk = networkManager.ClientManager.StartConnection(localAddress, localPort);
            _statusMessage = serverOk && clientOk
                ? $"Hosting Local UDP {localAddress}:{localPort}"
                : $"HostLocal failed (srv={serverOk}, cli={clientOk})";
        }

        public void JoinLocal(string address = null, ushort port = 0)
        {
            EnsureReferences();
            if (networkManager == null)
            {
                _statusMessage = "Missing NetworkManager.";
                return;
            }

            ShutdownAll();
            _activeMode = KlaxonTransportMode.LocalTugboat;
            SelectTransport(KlaxonTransportMode.LocalTugboat);

            string addr = string.IsNullOrWhiteSpace(address) ? localAddress : address.Trim();
            ushort targetPort = port > 0 ? port : localPort;

            if (tugboatTransport != null)
            {
                tugboatTransport.SetClientAddress(addr);
                tugboatTransport.SetPort(targetPort);
            }

            bool ok = networkManager.ClientManager.StartConnection(addr, targetPort);
            _statusMessage = ok ? $"Joining Local {addr}:{targetPort}..." : $"JoinLocal failed ({addr}:{targetPort})";
        }

        public async void HostSteamLobby()
        {
            EnsureReferences();
            if (networkManager == null || steamLobbyService == null)
            {
                _statusMessage = "Missing NetworkManager or SteamLobbyService.";
                return;
            }

            ShutdownAll();
            _activeMode = KlaxonTransportMode.SteamFacepunch;
            SelectTransport(KlaxonTransportMode.SteamFacepunch);

            bool lobbyOk = await steamLobbyService.CreateLobbyAsync(maxPlayers, sector: 1, seed: 0, state: "Lobby");
            if (!lobbyOk)
            {
                _statusMessage = steamLobbyService.LastStatusMessage;
                return;
            }

            if (fishyFacepunchTransport != null)
            {
                fishyFacepunchTransport.SetMaximumClients(maxPlayers);
                fishyFacepunchTransport.LocalUserSteamID = Steamworks.SteamClient.SteamId.Value;
            }

            bool srvOk = networkManager.ServerManager.StartConnection();
            bool cliOk = networkManager.ClientManager.StartConnection();
            _statusMessage = srvOk && cliOk
                ? $"Hosting Steam Lobby {steamLobbyService.CurrentLobbyId}"
                : $"Steam Host failed (srv={srvOk}, cli={cliOk})";
        }

        public async void JoinSteamLobby(ulong lobbyId)
        {
            EnsureReferences();
            if (networkManager == null || steamLobbyService == null)
            {
                _statusMessage = "Missing NetworkManager or SteamLobbyService.";
                return;
            }

            ShutdownAll();
            _activeMode = KlaxonTransportMode.SteamFacepunch;
            SelectTransport(KlaxonTransportMode.SteamFacepunch);

            bool joined = await steamLobbyService.JoinLobbyByIdAsync(lobbyId);
            if (!joined)
            {
                _statusMessage = steamLobbyService.LastStatusMessage;
                return;
            }

            string hostSteamStr = steamLobbyService.HostSteamId.ToString();
            if (fishyFacepunchTransport != null)
            {
                fishyFacepunchTransport.SetClientAddress(hostSteamStr);
            }

            bool ok = networkManager.ClientManager.StartConnection(hostSteamStr);
            _statusMessage = ok ? $"Joining Steam Host {hostSteamStr}..." : "Steam Client start failed.";
        }

        public void Disconnect()
        {
            ShutdownAll();
            _statusMessage = "Disconnected";
        }

        public void ShutdownAll()
        {
            if (networkManager != null)
            {
                if (networkManager.ClientManager != null && networkManager.ClientManager.Started)
                {
                    networkManager.ClientManager.StopConnection();
                }

                if (networkManager.ServerManager != null && networkManager.ServerManager.Started)
                {
                    networkManager.ServerManager.StopConnection(true);
                }
            }

            if (steamLobbyService != null && steamLobbyService.HasLobby)
            {
                steamLobbyService.LeaveLobby();
            }
        }

        private void SelectTransport(KlaxonTransportMode mode)
        {
            if (multipass != null)
            {
                if (mode == KlaxonTransportMode.LocalTugboat && tugboatTransport != null)
                {
                    multipass.SetClientTransport(tugboatTransport);
                }
                else if (mode == KlaxonTransportMode.SteamFacepunch && fishyFacepunchTransport != null)
                {
                    multipass.SetClientTransport(fishyFacepunchTransport);
                }
            }
            else if (networkManager != null && networkManager.TransportManager != null)
            {
                networkManager.TransportManager.Transport = mode == KlaxonTransportMode.LocalTugboat
                    ? (Transport)tugboatTransport
                    : fishyFacepunchTransport;
            }
        }

        private void EnsureReferences()
        {
            if (networkManager == null) networkManager = GetComponent<NetworkManager>() ?? FindAnyObjectByType<NetworkManager>();
            if (multipass == null) multipass = GetComponent<Multipass>();
            if (tugboatTransport == null) tugboatTransport = GetComponent<Tugboat>();
            if (fishyFacepunchTransport == null) fishyFacepunchTransport = GetComponent<FishyFacepunch.FishyFacepunch>();
            if (steamLobbyService == null) steamLobbyService = GetComponent<SteamLobbyService>() ?? FindAnyObjectByType<SteamLobbyService>();
        }

        private void SubscribeCallbacks()
        {
            if (_subscribed || networkManager == null)
            {
                return;
            }

            if (networkManager.ServerManager != null)
            {
                networkManager.ServerManager.OnServerConnectionState += HandleServerState;
                networkManager.ServerManager.OnRemoteConnectionState += HandleRemoteClientState;
            }

            if (networkManager.ClientManager != null)
            {
                networkManager.ClientManager.OnClientConnectionState += HandleClientState;
            }

            _subscribed = true;
        }

        private void UnsubscribeCallbacks()
        {
            if (!_subscribed || networkManager == null)
            {
                return;
            }

            if (networkManager.ServerManager != null)
            {
                networkManager.ServerManager.OnServerConnectionState -= HandleServerState;
                networkManager.ServerManager.OnRemoteConnectionState -= HandleRemoteClientState;
            }

            if (networkManager.ClientManager != null)
            {
                networkManager.ClientManager.OnClientConnectionState -= HandleClientState;
            }

            _subscribed = false;
        }

        private void HandleServerState(ServerConnectionStateArgs args)
        {
            _statusMessage = $"Server: {args.ConnectionState} ({ActiveTransportName})";
        }

        private void HandleClientState(ClientConnectionStateArgs args)
        {
            _statusMessage = $"Client: {args.ConnectionState} ({ActiveTransportName})";
        }

        private void HandleRemoteClientState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Started)
            {
                _statusMessage = $"Client #{conn.ClientId} connected ({ConnectedClientCount} total)";
            }
            else if (args.ConnectionState == RemoteConnectionState.Stopped)
            {
                _statusMessage = $"Client #{conn.ClientId} disconnected ({ConnectedClientCount} total)";
            }
        }
    }
}
