using System;
using Klaxon.Core;
using Klaxon.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    public sealed class KlaxonUserSettings
    {
        public float MouseSensitivity = 0.14f;
        public float MasterVolume = 0.85f;
        public float SfxVolume = 0.85f;
        public float SirenVolume = 0.80f;
        public float VoiceVolume = 0.90f;
        public bool FilmGrainEnabled;
        public float FilmGrainIntensity = 0.07f; // Matches SettingsManager 0.00–0.10 policy
    }

    /// <summary>
    /// Pure UI Toolkit controller for the deadpan brutalist Cold-War Title Screen.
    /// Zero uGUI. Exposes: PLAY SOLO (unified FishNet localhost Host), HOST STEAM / JOIN STEAM (FishyFacepunch AppID 480),
    /// DIRECT IP (Tugboat UDP IP/Port fallback), DAILY SEED, SETTINGS, and QUIT.
    /// </summary>
    public sealed class TitleScreenController : MonoBehaviour
    {
        public static readonly KlaxonUserSettings CurrentSettings = new KlaxonUserSettings();

        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private KlaxonNetworkBootstrap netBootstrap;
        [SerializeField] private SettingsScreenController sharedSettingsScreen;
        [SerializeField] private string soloSceneName = "StagingLobby";

        private VisualElement _root;
        private VisualElement _settingsPanel;
        private VisualElement _directIpPanel;
        private Label _statusLabel;
        private Label _dailySeedLabel;
        private TextField _lobbyIdField;
        private TextField _ipField;
        private TextField _portField;

        public event Action<int> OnDailySeedSelected;

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (netBootstrap == null) netBootstrap = KlaxonNetworkBootstrap.Instance ?? FindAnyObjectByType<KlaxonNetworkBootstrap>();
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        private void OnEnable()
        {
            if (netBootstrap == null) netBootstrap = KlaxonNetworkBootstrap.Instance ?? FindAnyObjectByType<KlaxonNetworkBootstrap>();
            if (netBootstrap != null) netBootstrap.OnStatusChanged += SetStatus;
            BindUi();
        }

        private void OnDisable()
        {
            if (netBootstrap != null) netBootstrap.OnStatusChanged -= SetStatus;
        }

        private void Start()
        {
            BindUi();
            if (!string.IsNullOrEmpty(LobbySessionState.PendingDisconnectReason))
            {
                SetStatus(LobbySessionState.PendingDisconnectReason);
                LobbySessionState.PendingDisconnectReason = string.Empty;
            }
        }

        public static int ComputeUtcDailySeed(int sectorIndex = 1)
        {
            string key = $"KLAXON_{DateTime.UtcNow:yyyyMMdd}_S{sectorIndex}";
            uint hash = 2166136261u;
            for (int i = 0; i < key.Length; i++)
            {
                hash ^= key[i];
                hash *= 16777619u;
            }

            return (int)(hash & 0x7FFFFFFFu);
        }

        public void SetReferences(UIDocument doc, KlaxonNetworkBootstrap bootstrap, SettingsScreenController settingsScreen = null)
        {
            if (netBootstrap != null) netBootstrap.OnStatusChanged -= SetStatus;
            uiDocument = doc;
            netBootstrap = bootstrap;
            if (netBootstrap != null) netBootstrap.OnStatusChanged += SetStatus;
            if (settingsScreen != null) sharedSettingsScreen = settingsScreen;
            BindUi();
        }

        private void BindUi()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            _root = uiDocument.rootVisualElement;
            _settingsPanel = _root.Q<VisualElement>("settings-panel");
            _directIpPanel = _root.Q<VisualElement>("direct-ip-panel");
            _statusLabel = _root.Q<Label>("title-status");
            _dailySeedLabel = _root.Q<Label>("title-daily-seed");
            _lobbyIdField = _root.Q<TextField>("input-lobby-id");
            _ipField = _root.Q<TextField>("input-ip");
            _portField = _root.Q<TextField>("input-port");

            if (_ipField != null) _ipField.value = LobbySessionState.LastDirectIp;
            if (_portField != null) _portField.value = LobbySessionState.LastDirectPort.ToString();

            if (_dailySeedLabel != null)
            {
                _dailySeedLabel.text = $"DAILY UTC SEED ({DateTime.UtcNow:yyyy-MM-dd}): {ComputeUtcDailySeed(1)}";
            }

            BindButton("btn-solo", () =>
            {
                LobbySessionState.ActiveMode = LobbyLaunchMode.Solo;
                SetStatus("Starting solo session...");
                if (netBootstrap != null)
                {
                    if (!netBootstrap.StartSolo(soloSceneName))
                    {
                        SetStatus(netBootstrap.StatusMessage);
                    }
                }
                else
                {
                    SceneManager.LoadScene(soloSceneName);
                }
            });

            BindButton("btn-direct-ip-toggle", () =>
            {
                if (_directIpPanel == null) return;
                if (_directIpPanel.ClassListContains("hidden")) _directIpPanel.RemoveFromClassList("hidden");
                else _directIpPanel.AddToClassList("hidden");
            });

            BindButton("btn-host-local", () =>
            {
                ushort port = ParsePort();
                if (netBootstrap != null)
                {
                    netBootstrap.HostLocal(port, soloSceneName);
                    SetStatus(netBootstrap.StatusMessage);
                }
                else
                {
                    SetStatus("Missing KlaxonNetworkBootstrap.");
                }
            });

            BindButton("btn-join-local", () =>
            {
                string ip = _ipField != null ? _ipField.value.Trim() : "127.0.0.1";
                ushort port = ParsePort();
                if (netBootstrap != null)
                {
                    netBootstrap.JoinLocal(ip, port);
                    SetStatus(netBootstrap.StatusMessage);
                }
                else
                {
                    SetStatus("Missing KlaxonNetworkBootstrap.");
                }
            });

            BindButton("btn-host-steam", () =>
            {
                if (netBootstrap != null)
                {
                    netBootstrap.HostSteamLobby(soloSceneName);
                    SetStatus(netBootstrap.StatusMessage);
                }
                else
                {
                    SetStatus("Steam not running — use Direct IP or Solo.");
                }
            });

            BindButton("btn-join-steam", () =>
            {
                if (netBootstrap != null && _lobbyIdField != null && ulong.TryParse(_lobbyIdField.value.Trim(), out ulong id))
                {
                    netBootstrap.JoinSteamLobby(id);
                    SetStatus(netBootstrap.StatusMessage);
                }
                else
                {
                    SetStatus("Enter a valid numeric Steam Lobby ID or accept a Steam invite.");
                }
            });

            BindButton("btn-daily-seed", () =>
            {
                int seed = ComputeUtcDailySeed(1);
                LobbySessionState.ActiveSeed = seed;
                PlayerPrefs.SetInt("KLAXON_ACTIVE_SEED", seed);
                PlayerPrefs.Save();
                OnDailySeedSelected?.Invoke(seed);
                SetStatus($"Daily Seed armed: {seed}. Launching...");
                if (netBootstrap != null) netBootstrap.StartSolo(soloSceneName);
                else SceneManager.LoadScene(soloSceneName);
            });

            BindButton("btn-settings", () =>
            {
                if (sharedSettingsScreen == null) sharedSettingsScreen = FindAnyObjectByType<SettingsScreenController>();
                if (sharedSettingsScreen != null) sharedSettingsScreen.Open(() => { });
                else ToggleSettings(true);
            });
            BindButton("btn-settings-close", () => ToggleSettings(false));
            BindButton("btn-quit", () =>
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            });

            BindSlider("slider-sens", v => CurrentSettings.MouseSensitivity = v, CurrentSettings.MouseSensitivity);
            BindSlider("slider-master", v => { CurrentSettings.MasterVolume = v; AudioListener.volume = v; }, CurrentSettings.MasterVolume);
            BindSlider("slider-sfx", v => CurrentSettings.SfxVolume = v, CurrentSettings.SfxVolume);
            BindSlider("slider-siren", v => CurrentSettings.SirenVolume = v, CurrentSettings.SirenVolume);
            BindSlider("slider-voice", v => CurrentSettings.VoiceVolume = v, CurrentSettings.VoiceVolume);
            BindSlider("slider-grain", v => CurrentSettings.FilmGrainIntensity = Mathf.Clamp(v, 0f, 0.10f), CurrentSettings.FilmGrainIntensity);

            Toggle grainToggle = _root.Q<Toggle>("toggle-grain");
            if (grainToggle != null)
            {
                grainToggle.value = CurrentSettings.FilmGrainEnabled;
                grainToggle.RegisterValueChangedCallback(evt => CurrentSettings.FilmGrainEnabled = evt.newValue);
            }
        }

        private ushort ParsePort()
        {
            if (_portField != null && ushort.TryParse(_portField.value.Trim(), out ushort p) && p > 0) return p;
            return 7770;
        }

        private void BindButton(string name, Action onClick)
        {
            Button btn = _root?.Q<Button>(name);
            if (btn != null)
            {
                btn.clicked -= onClick;
                btn.clicked += onClick;
            }
        }

        private void BindSlider(string name, Action<float> onChanged, float initial)
        {
            Slider slider = _root?.Q<Slider>(name);
            if (slider != null)
            {
                slider.value = initial;
                slider.RegisterValueChangedCallback(evt => onChanged(evt.newValue));
            }
        }

        private void ToggleSettings(bool show)
        {
            if (_settingsPanel == null) return;
            if (show) _settingsPanel.RemoveFromClassList("hidden");
            else _settingsPanel.AddToClassList("hidden");
        }

        private void SetStatus(string msg)
        {
            if (_statusLabel != null) _statusLabel.text = $"STATUS: {msg}";
        }
    }
}
