using System;
using System.Threading.Tasks;
using Klaxon.Core;
using Steamworks;
using Steamworks.Data;
using UnityEngine;

namespace Klaxon.Networking
{
    /// <summary>
    /// Facepunch.Steamworks lobby service for friends-only P2P invites (zero dedicated servers).
    /// Canonical lobby metadata keys: klaxon_ver, sector, seed, state.
    /// Gracefully reports status when Steam desktop client is not running locally.
    /// </summary>
    public sealed class SteamLobbyService : MonoBehaviour
    {
        public const string KeyVersion = "klaxon_ver";
        public const string KeySector = "sector";
        public const string KeySeed = "seed";
        public const string KeyState = "state";

        [SerializeField] private uint steamAppId = 480; // Spacewar dev test ID until Valve assigns KLAXON AppID
        [SerializeField] private string buildVersion = "0.1.0";

        private Lobby? _currentLobby;
        private bool _steamInitialized;

        public event Action<ulong> OnLobbyCreated;
        public event Action<ulong, ulong> OnLobbyJoined; // (lobbyId, hostSteamId)
        public event Action<ulong, ulong> OnInviteAccepted; // (lobbyId, hostSteamId)
        public event Action OnLobbyLeft;
        public event Action<string> OnStatusChanged;

        public bool IsSteamInitialized => _steamInitialized;
        public bool HasLobby => _currentLobby.HasValue;
        public ulong CurrentLobbyId => _currentLobby.HasValue ? _currentLobby.Value.Id.Value : 0UL;
        public ulong HostSteamId => _currentLobby.HasValue ? _currentLobby.Value.Owner.Id.Value : 0UL;
        public bool IsHost => _currentLobby.HasValue && _steamInitialized && _currentLobby.Value.Owner.Id == SteamClient.SteamId;
        public string LastStatusMessage { get; private set; } = "Steam idle";

        private void Awake()
        {
            SteamMatchmaking.OnLobbyGameCreated += HandleLobbyGameCreated;
            SteamFriends.OnGameLobbyJoinRequested += HandleGameLobbyJoinRequested;
        }

        private void Update()
        {
            if (_steamInitialized)
            {
                SteamClient.RunCallbacks();
            }
        }

        private void OnDestroy()
        {
            SteamMatchmaking.OnLobbyGameCreated -= HandleLobbyGameCreated;
            SteamFriends.OnGameLobbyJoinRequested -= HandleGameLobbyJoinRequested;
            LeaveLobby();
        }

        private void OnApplicationQuit()
        {
            LeaveLobby();
            if (_steamInitialized)
            {
                SteamClient.Shutdown();
                _steamInitialized = false;
            }
        }

        public bool EnsureSteamInitialized()
        {
            if (_steamInitialized)
            {
                return true;
            }

            try
            {
                SteamClient.Init(steamAppId, asyncCallbacks: true);
                _steamInitialized = true;
                SetStatus($"Steam initialized (AppID {steamAppId})");
                return true;
            }
            catch (Exception ex)
            {
                _steamInitialized = false;
                SetStatus("Steam not running — use Direct IP or Solo.");
                Debug.LogWarning($"[KLAXON] SteamClient.Init({steamAppId}) failed: {ex.Message}. Use Direct IP (Tugboat) or Solo.");
                return false;
            }
        }

        public async Task<bool> CreateLobbyAsync(int maxPlayers = GameConstants.MAX_PLAYERS, int sector = 1, int seed = 0, string state = "Lobby")
        {
            if (!EnsureSteamInitialized())
            {
                return false;
            }

            try
            {
                Lobby? created = await SteamMatchmaking.CreateLobbyAsync(Mathf.Clamp(maxPlayers, 1, GameConstants.MAX_PLAYERS));
                if (!created.HasValue)
                {
                    SetStatus("Failed to create Steam lobby.");
                    return false;
                }

                Lobby lobby = created.Value;
                lobby.SetFriendsOnly();
                lobby.SetJoinable(true);
                lobby.SetData(KeyVersion, buildVersion);
                lobby.SetData(KeySector, sector.ToString());
                lobby.SetData(KeySeed, seed.ToString());
                lobby.SetData(KeyState, state);

                _currentLobby = lobby;
                try { SteamFriends.SetRichPresence("connect", lobby.Id.ToString()); } catch { }
                try { SteamFriends.SetRichPresence("status", $"Sector 0{sector} — {state}"); } catch { }
                SetStatus($"Steam lobby created: {lobby.Id.Value}");
                OnLobbyCreated?.Invoke(lobby.Id.Value);
                return true;
            }
            catch (Exception ex)
            {
                SetStatus($"CreateLobby error: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> JoinLobbyByIdAsync(ulong lobbyId)
        {
            if (!EnsureSteamInitialized())
            {
                return false;
            }

            try
            {
                Lobby? joined = await SteamMatchmaking.JoinLobbyAsync(new SteamId { Value = lobbyId });
                if (!joined.HasValue)
                {
                    SetStatus($"Could not join Steam lobby {lobbyId}");
                    return false;
                }

                _currentLobby = joined.Value;
                ulong hostId = _currentLobby.Value.Owner.Id.Value;
                try { SteamFriends.SetRichPresence("connect", lobbyId.ToString()); } catch { }
                SetStatus($"Joined Steam lobby {lobbyId} (host {hostId})");
                OnLobbyJoined?.Invoke(lobbyId, hostId);
                return true;
            }
            catch (Exception ex)
            {
                SetStatus($"JoinLobby error: {ex.Message}");
                return false;
            }
        }

        public void OpenInviteOverlay()
        {
            if (!_currentLobby.HasValue || !_steamInitialized)
            {
                SetStatus("No active Steam lobby to invite friends.");
                return;
            }

            SteamFriends.OpenGameInviteOverlay(_currentLobby.Value.Id);
        }

        public void SetLobbyData(string key, string value)
        {
            if (_currentLobby.HasValue && IsHost)
            {
                _currentLobby.Value.SetData(key, value);
            }
        }

        public string GetLobbyData(string key)
        {
            return _currentLobby.HasValue ? _currentLobby.Value.GetData(key) : string.Empty;
        }

        public void LeaveLobby()
        {
            if (_currentLobby.HasValue)
            {
                try
                {
                    _currentLobby.Value.Leave();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[KLAXON] Lobby.Leave error: {ex.Message}");
                }

                _currentLobby = null;
                try { SteamFriends.ClearRichPresence(); } catch { }
                SetStatus("Left Steam lobby.");
                OnLobbyLeft?.Invoke();
            }
        }

        private void HandleLobbyGameCreated(Lobby lobby, uint ip, ushort port, SteamId serverId)
        {
            SetStatus($"Lobby game created (host {serverId.Value})");
        }

        private async void HandleGameLobbyJoinRequested(Lobby lobby, SteamId friendId)
        {
            if (await JoinLobbyByIdAsync(lobby.Id.Value))
            {
                OnInviteAccepted?.Invoke(lobby.Id.Value, HostSteamId);
            }
        }

        private void SetStatus(string msg)
        {
            LastStatusMessage = msg;
            OnStatusChanged?.Invoke(msg);
        }
    }
}
