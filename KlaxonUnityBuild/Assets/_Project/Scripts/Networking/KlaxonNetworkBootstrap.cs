using System;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Transporting;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using Klaxon.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Klaxon.Networking
{
    public enum KlaxonTransportMode
    {
        LocalTugboat,
        SteamFacepunch
    }

    /// <summary>
    /// Persistent dual-transport FishNet bootstrap spanning TitleScreen -> StagingLobby -> Phase1_GreyboxTest.
    /// - Primary (Worldwide): FishyFacepunch + Facepunch.Steamworks (AppID 480) with Steam P2P relay.
    /// - Fallback (Direct IP / Tailscale / ZeroTier / LAN): Tugboat UDP (default port 7770).
    /// - Solo Mode: Runs local FishNet Host on Tugboat localhost so Solo &amp; Multiplayer share ONE code path.
    /// </summary>
    public sealed class KlaxonNetworkBootstrap : MonoBehaviour
    {
        public const string TitleSceneName = "TitleScreen";
        public const string LobbySceneName = "StagingLobby";
        public const string SectorSceneName = "Phase1_GreyboxTest";

        public static KlaxonNetworkBootstrap Instance { get; private set; }

        [Header("FishNet References")]
        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private Multipass multipass;
        [SerializeField] private Tugboat tugboatTransport;
        [SerializeField] private FishyFacepunch.FishyFacepunch fishyFacepunchTransport;
        [SerializeField] private SteamLobbyService steamLobbyService;

        [Header("Local / Direct IP Defaults")]
        [SerializeField] private string localAddress = "127.0.0.1";
        [SerializeField] private ushort localPort = 7770;
        [SerializeField] private int maxPlayers = GameConstants.MAX_PLAYERS;

        private KlaxonTransportMode _activeMode = KlaxonTransportMode.LocalTugboat;
        private string _statusMessage = "STANDBY";
        private string _pendingGlobalSceneAfterStart;
        private bool _intentionalDisconnect;
        private bool _subscribed;
        private bool _steamSubscribed;

        public event Action<string> OnStatusChanged;
        public event Action<string> OnDisconnectedWithReason;

        public KlaxonTransportMode ActiveMode => _activeMode;
        public string StatusMessage => _statusMessage;
        public NetworkManager NetworkManager => networkManager;
        public SteamLobbyService SteamLobby => steamLobbyService;
        public ushort ActivePort => localPort;
        public bool IsServerRunning => networkManager != null && networkManager.ServerManager != null && networkManager.ServerManager.Started;
        public bool IsClientRunning => networkManager != null && networkManager.ClientManager != null && networkManager.ClientManager.Started;
        public bool IsHost => IsServerRunning && IsClientRunning;

        public string ActiveLobbyIdString => steamLobbyService != null && steamLobbyService.HasLobby
            ? steamLobbyService.CurrentLobbyId.ToString()
            : string.Empty;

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
            ? $"Tugboat UDP ({localPort})"
            : "Steam P2P (Relay)";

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
                if (IsServerRunning && networkManager.ServerManager != null)
                {
                    return Mathf.Max(1, networkManager.ServerManager.Clients.Count);
                }

                return Mathf.Max(1, LobbySessionState.TotalConnectedPlayers);
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureReferences();
            ConfigureMultipassManualServerRouting();
            SubscribeCallbacks();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                ShutdownAll(intentional: true);
                UnsubscribeCallbacks();
                Instance = null;
            }
        }

        private void OnApplicationQuit()
        {
            ShutdownAll(intentional: true);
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
            ConfigureMultipassManualServerRouting();
            SubscribeCallbacks();
        }

        private void ConfigureMultipassManualServerRouting()
        {
            if (multipass != null)
            {
                // Keep per-transport server start so Tugboat/Solo never fails when Steam is closed!
                multipass.GlobalServerActions = false;
            }
        }

        /// <summary>
        /// Unified Solo launch: starts local FishNet Host on Tugboat localhost so Solo &amp; Co-op share one code path.
        /// </summary>
        public bool StartSolo(string targetScene = LobbySceneName)
        {
            LobbySessionState.ActiveMode = LobbyLaunchMode.Solo;
            return StartTugboatHost(targetScene, requestedPort: 0, bindAny: false);
        }

        public bool HostLocal(ushort port = 0, string targetScene = LobbySceneName)
        {
            LobbySessionState.ActiveMode = LobbyLaunchMode.HostLocal;
            return StartTugboatHost(targetScene, port, bindAny: true);
        }

        private bool StartTugboatHost(string targetScene, ushort requestedPort, bool bindAny)
        {
            EnsureReferences();
            if (networkManager == null || tugboatTransport == null)
            {
                SetStatus("Missing NetworkManager or Tugboat transport.");
                return false;
            }

            ShutdownAll(intentional: true);
            _intentionalDisconnect = false;
            _activeMode = KlaxonTransportMode.LocalTugboat;
            SelectTransport(KlaxonTransportMode.LocalTugboat);

            ushort portToUse = requestedPort > 0 ? requestedPort : localPort;
            tugboatTransport.SetMaximumClients(maxPlayers);
            tugboatTransport.SetServerBindAddress(bindAny ? "0.0.0.0" : "127.0.0.1", IPAddressType.IPv4);
            tugboatTransport.SetClientAddress("127.0.0.1");

            bool serverOk = false;
            ushort triedPort = portToUse;
            int attempts = bindAny ? 1 : 6;
            for (int i = 0; i < attempts; i++)
            {
                triedPort = (ushort)(portToUse + i);
                tugboatTransport.SetPort(triedPort);
                serverOk = StartSelectedServer(tugboatTransport);
                if (serverOk) break;
            }

            if (!serverOk)
            {
                SetStatus($"Failed to bind UDP port {triedPort}.");
                return false;
            }

            localPort = triedPort;
            LobbySessionState.LastDirectPort = triedPort;
            _pendingGlobalSceneAfterStart = targetScene;

            bool clientOk = StartClientOnSelected("127.0.0.1");
            SetStatus(clientOk
                ? $"Hosting UDP {triedPort} — loading {targetScene}..."
                : $"Server started on UDP {triedPort}, local client start failed.");

            if (IsServerRunning && !string.IsNullOrEmpty(_pendingGlobalSceneAfterStart))
            {
                string scene = _pendingGlobalSceneAfterStart;
                _pendingGlobalSceneAfterStart = null;
                LoadGlobalScene(scene);
            }

            return serverOk && clientOk;
        }

        public bool JoinLocal(string address = null, ushort port = 0)
        {
            EnsureReferences();
            if (networkManager == null || tugboatTransport == null)
            {
                SetStatus("Missing NetworkManager or Tugboat transport.");
                return false;
            }

            ShutdownAll(intentional: true);
            _intentionalDisconnect = false;
            _activeMode = KlaxonTransportMode.LocalTugboat;
            SelectTransport(KlaxonTransportMode.LocalTugboat);

            string addr = string.IsNullOrWhiteSpace(address) ? localAddress : address.Trim();
            ushort targetPort = port > 0 ? port : localPort;
            LobbySessionState.ActiveMode = LobbyLaunchMode.JoinLocal;
            LobbySessionState.LastDirectIp = addr;
            LobbySessionState.LastDirectPort = targetPort;

            tugboatTransport.SetClientAddress(addr);
            tugboatTransport.SetPort(targetPort);

            bool ok = StartClientOnSelected(addr);
            SetStatus(ok ? $"Connecting to {addr}:{targetPort}..." : $"Direct IP connect failed ({addr}:{targetPort}).");
            return ok;
        }

        public async void HostSteamLobby(string targetScene = LobbySceneName)
        {
            EnsureReferences();
            if (networkManager == null || steamLobbyService == null || fishyFacepunchTransport == null)
            {
                SetStatus("Steam transport unavailable — use Direct IP or Solo.");
                return;
            }

            ShutdownAll(intentional: true);
            _intentionalDisconnect = false;
            _activeMode = KlaxonTransportMode.SteamFacepunch;
            LobbySessionState.ActiveMode = LobbyLaunchMode.HostSteam;
            SelectTransport(KlaxonTransportMode.SteamFacepunch);
            SetStatus("Creating Friends-only Steam Lobby...");

            bool lobbyOk = await steamLobbyService.CreateLobbyAsync(maxPlayers, sector: 1, seed: LobbySessionState.ActiveSeed, state: "Lobby");
            if (!lobbyOk)
            {
                SetStatus("Steam not running — use Direct IP or Solo.");
                return;
            }

            fishyFacepunchTransport.SetMaximumClients(maxPlayers);
            fishyFacepunchTransport.LocalUserSteamID = Steamworks.SteamClient.SteamId.Value;

            _pendingGlobalSceneAfterStart = targetScene;
            bool srvOk = StartSelectedServer(fishyFacepunchTransport);
            bool cliOk = srvOk && StartClientOnSelected(string.Empty);
            if (!srvOk || !cliOk)
            {
                steamLobbyService.LeaveLobby();
                _pendingGlobalSceneAfterStart = null;
                SetStatus($"Steam Host failed (srv={srvOk}, cli={cliOk}).");
                return;
            }

            SetStatus($"Hosting Steam Lobby {steamLobbyService.CurrentLobbyId}");
            if (IsServerRunning && !string.IsNullOrEmpty(_pendingGlobalSceneAfterStart))
            {
                string scene = _pendingGlobalSceneAfterStart;
                _pendingGlobalSceneAfterStart = null;
                LoadGlobalScene(scene);
            }
        }

        public async void JoinSteamLobby(ulong lobbyId)
        {
            EnsureReferences();
            if (networkManager == null || steamLobbyService == null || fishyFacepunchTransport == null)
            {
                SetStatus("Steam transport unavailable — use Direct IP or Solo.");
                return;
            }

            ShutdownAll(intentional: true);
            _intentionalDisconnect = false;
            _activeMode = KlaxonTransportMode.SteamFacepunch;
            LobbySessionState.ActiveMode = LobbyLaunchMode.JoinSteam;
            SelectTransport(KlaxonTransportMode.SteamFacepunch);
            SetStatus($"Joining Steam Lobby {lobbyId}...");

            bool joined = await steamLobbyService.JoinLobbyByIdAsync(lobbyId);
            if (!joined)
            {
                SetStatus(steamLobbyService.LastStatusMessage);
                return;
            }

            string hostSteamStr = steamLobbyService.HostSteamId.ToString();
            fishyFacepunchTransport.LocalUserSteamID = Steamworks.SteamClient.SteamId.Value;
            fishyFacepunchTransport.SetClientAddress(hostSteamStr);
            bool ok = StartClientOnSelected(hostSteamStr);
            SetStatus(ok ? $"Joining Steam Host {hostSteamStr}..." : "Steam Client start failed.");
        }

        public void CopyLobbyIdToClipboard()
        {
            string id = ActiveLobbyIdString;
            if (!string.IsNullOrEmpty(id))
            {
                GUIUtility.systemCopyBuffer = id;
                SetStatus($"Copied Steam Lobby ID: {id}");
            }
            else if (IsServerRunning)
            {
                GUIUtility.systemCopyBuffer = $"127.0.0.1:{localPort}";
                SetStatus($"Copied local endpoint: 127.0.0.1:{localPort}");
            }
        }

        public void OpenInviteOverlay()
        {
            if (steamLobbyService != null && steamLobbyService.HasLobby)
            {
                steamLobbyService.OpenInviteOverlay();
            }
            else
            {
                SetStatus("No active Steam Lobby.");
            }
        }

        public void LoadGlobalScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName)) return;
            if (networkManager != null && IsServerRunning && networkManager.SceneManager != null)
            {
                var moved = new System.Collections.Generic.List<NetworkObject>(NetworkPlayer.ActivePlayers.Count);
                for (int i = 0; i < NetworkPlayer.ActivePlayers.Count; i++)
                {
                    NetworkPlayer np = NetworkPlayer.ActivePlayers[i];
                    if (np != null && np.NetworkObject != null && np.NetworkObject.IsSpawned)
                    {
                        moved.Add(np.NetworkObject);
                    }
                }

                SceneLoadData sld = new SceneLoadData(sceneName)
                {
                    ReplaceScenes = ReplaceOption.All,
                    MovedNetworkObjects = moved.ToArray()
                };
                networkManager.SceneManager.LoadGlobalScenes(sld);
                Debug.Log($"[KLAXON Net] Server LoadGlobalScenes -> {sceneName} (moved {moved.Count} player(s))");
            }
            else
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(sceneName);
            }
        }

        public void Disconnect(bool returnToTitle = true, string reason = null)
        {
            ShutdownAll(intentional: true);
            SetStatus(string.IsNullOrEmpty(reason) ? "Disconnected." : reason);
            if (!string.IsNullOrEmpty(reason))
            {
                LobbySessionState.PendingDisconnectReason = reason;
            }

            if (returnToTitle)
            {
                Time.timeScale = 1f;
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
                if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != TitleSceneName)
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(TitleSceneName);
                }
            }
        }

        public void ShutdownAll(bool intentional = false)
        {
            _intentionalDisconnect = intentional;
            _pendingGlobalSceneAfterStart = null;

            if (multipass != null)
            {
                try { multipass.Shutdown(); } catch (Exception ex) { Debug.LogWarning($"[KLAXON Net] Multipass shutdown warning: {ex.Message}"); }
            }
            else if (networkManager != null)
            {
                if (networkManager.ClientManager != null && networkManager.ClientManager.Started)
                    networkManager.ClientManager.StopConnection();
                if (networkManager.ServerManager != null && networkManager.ServerManager.Started)
                    networkManager.ServerManager.StopConnection(true);
            }

            if (steamLobbyService != null && steamLobbyService.HasLobby)
            {
                steamLobbyService.LeaveLobby();
            }

            LobbySessionState.TotalConnectedPlayers = 1;
            LobbySessionState.ReadyPlayerCount = 1;
        }

        private bool StartSelectedServer(Transport transport)
        {
            if (multipass != null)
            {
                multipass.GlobalServerActions = false;
                return multipass.StartConnection(true, transport.Index);
            }

            return networkManager != null && networkManager.ServerManager.StartConnection();
        }

        private bool StartClientOnSelected(string address)
        {
            if (multipass != null)
            {
                if (!string.IsNullOrEmpty(address))
                    multipass.SetClientAddress(address, multipass.ClientTransport.Index);
                return multipass.StartConnection(false);
            }

            return string.IsNullOrEmpty(address)
                ? networkManager.ClientManager.StartConnection()
                : networkManager.ClientManager.StartConnection(address);
        }

        private void SelectTransport(KlaxonTransportMode mode)
        {
            if (multipass != null)
            {
                multipass.GlobalServerActions = false;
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
            if (!_subscribed && networkManager != null)
            {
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

            if (!_steamSubscribed && steamLobbyService != null)
            {
                steamLobbyService.OnInviteAccepted += HandleSteamInviteAccepted;
                _steamSubscribed = true;
            }
        }

        private void UnsubscribeCallbacks()
        {
            if (_subscribed && networkManager != null)
            {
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

            if (_steamSubscribed && steamLobbyService != null)
            {
                steamLobbyService.OnInviteAccepted -= HandleSteamInviteAccepted;
                _steamSubscribed = false;
            }
        }

        private void HandleSteamInviteAccepted(ulong lobbyId, ulong hostSteamId)
        {
            if (fishyFacepunchTransport == null || networkManager == null) return;
            _activeMode = KlaxonTransportMode.SteamFacepunch;
            LobbySessionState.ActiveMode = LobbyLaunchMode.JoinSteam;
            SelectTransport(KlaxonTransportMode.SteamFacepunch);
            string hostStr = hostSteamId.ToString();
            fishyFacepunchTransport.LocalUserSteamID = Steamworks.SteamClient.SteamId.Value;
            fishyFacepunchTransport.SetClientAddress(hostStr);
            StartClientOnSelected(hostStr);
            SetStatus($"Accepted Steam invite — connecting to {hostStr}...");
        }

        private void HandleServerState(ServerConnectionStateArgs args)
        {
            SetStatus($"Server: {args.ConnectionState} ({ActiveTransportName})");
            if (args.ConnectionState == LocalConnectionState.Started && !string.IsNullOrEmpty(_pendingGlobalSceneAfterStart))
            {
                string scene = _pendingGlobalSceneAfterStart;
                _pendingGlobalSceneAfterStart = null;
                LoadGlobalScene(scene);
            }
        }

        private void HandleClientState(ClientConnectionStateArgs args)
        {
            SetStatus($"Client: {args.ConnectionState} ({ActiveTransportName})");
            if (args.ConnectionState == LocalConnectionState.Stopped && !_intentionalDisconnect)
            {
                string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                if (activeScene != TitleSceneName)
                {
                    string reason = "CONNECTION LOST — HOST DISCONNECTED";
                    LobbySessionState.PendingDisconnectReason = reason;
                    OnDisconnectedWithReason?.Invoke(reason);
                    Time.timeScale = 1f;
                    UnityEngine.Cursor.lockState = CursorLockMode.None;
                    UnityEngine.Cursor.visible = true;
                    UnityEngine.SceneManagement.SceneManager.LoadScene(TitleSceneName);
                }
            }
        }

        private void HandleRemoteClientState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Started)
            {
                LobbySessionState.TotalConnectedPlayers = Mathf.Max(1, networkManager.ServerManager.Clients.Count);
                SetStatus($"Crew member #{conn.ClientId} connected ({LobbySessionState.TotalConnectedPlayers}/{maxPlayers})");
            }
            else if (args.ConnectionState == RemoteConnectionState.Stopped)
            {
                LobbySessionState.TotalConnectedPlayers = Mathf.Max(1, networkManager.ServerManager.Clients.Count);
                SetStatus($"Crew member #{conn.ClientId} disconnected ({LobbySessionState.TotalConnectedPlayers}/{maxPlayers})");
            }
        }

        private void SetStatus(string msg)
        {
            _statusMessage = msg;
            OnStatusChanged?.Invoke(msg);
        }
    }
}
