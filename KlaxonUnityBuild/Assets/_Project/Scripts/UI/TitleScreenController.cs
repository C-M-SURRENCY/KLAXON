using System;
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
        public float FilmGrainIntensity = 0.04f; // Clamped 0.00 - 0.10 per INV-03
    }

    /// <summary>
    /// Pure UI Toolkit controller for the deadpan brutalist Cold-War Title Screen.
    /// Zero uGUI. Exposes solo arena launch, Tugboat local host/join, Steam lobby host/join,
    /// deterministic UTC Daily Seed launch, operator settings (incl. optional 0–10% film grain), and Quit.
    /// </summary>
    public sealed class TitleScreenController : MonoBehaviour
    {
        public static readonly KlaxonUserSettings CurrentSettings = new KlaxonUserSettings();

        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private KlaxonNetworkBootstrap netBootstrap;
        [SerializeField] private SettingsScreenController sharedSettingsScreen;
        [SerializeField] private string soloSceneName = "Phase1_GreyboxTest";
        [SerializeField] private string netSceneName = "Phase2_NetworkTest";

        private VisualElement _root;
        private VisualElement _settingsPanel;
        private Label _statusLabel;
        private Label _dailySeedLabel;
        private TextField _lobbyIdField;

        public event Action<int> OnDailySeedSelected;

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (netBootstrap == null) netBootstrap = FindAnyObjectByType<KlaxonNetworkBootstrap>();
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        private void OnEnable() => BindUi();
        private void Start() => BindUi();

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
            uiDocument = doc;
            netBootstrap = bootstrap;
            if (settingsScreen != null) sharedSettingsScreen = settingsScreen;
            BindUi();
        }

        private void BindUi()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            _root = uiDocument.rootVisualElement;
            _settingsPanel = _root.Q<VisualElement>("settings-panel");
            _statusLabel = _root.Q<Label>("title-status");
            _dailySeedLabel = _root.Q<Label>("title-daily-seed");
            _lobbyIdField = _root.Q<TextField>("input-lobby-id");

            if (_dailySeedLabel != null)
            {
                _dailySeedLabel.text = $"DAILY UTC SEED ({DateTime.UtcNow:yyyy-MM-dd}): {ComputeUtcDailySeed(1)}";
            }

            BindButton("btn-solo", () =>
            {
                SetStatus("Loading Solo Arena...");
                SceneManager.LoadScene(soloSceneName);
            });

            BindButton("btn-host-local", () =>
            {
                if (netBootstrap != null)
                {
                    netBootstrap.HostLocal();
                    SetStatus(netBootstrap.StatusMessage);
                }
                else
                {
                    SceneManager.LoadScene(netSceneName);
                }
            });

            BindButton("btn-join-local", () =>
            {
                if (netBootstrap != null)
                {
                    netBootstrap.JoinLocal();
                    SetStatus(netBootstrap.StatusMessage);
                }
                else
                {
                    SceneManager.LoadScene(netSceneName);
                }
            });

            BindButton("btn-host-steam", () =>
            {
                if (netBootstrap != null)
                {
                    netBootstrap.HostSteamLobby();
                    SetStatus(netBootstrap.StatusMessage);
                }
                else
                {
                    SetStatus("Load Phase2_NetworkTest scene to host Steam lobby.");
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
                    SetStatus("Enter a valid numeric Steam Lobby ID.");
                }
            });

            BindButton("btn-daily-seed", () =>
            {
                int seed = ComputeUtcDailySeed(1);
                PlayerPrefs.SetInt("KLAXON_ACTIVE_SEED", seed);
                PlayerPrefs.Save();
                OnDailySeedSelected?.Invoke(seed);
                SetStatus($"Daily Seed armed: {seed}. Launching...");
                SceneManager.LoadScene(soloSceneName);
            });

            BindButton("btn-settings", () =>
            {
                if (sharedSettingsScreen == null) sharedSettingsScreen = FindAnyObjectByType<SettingsScreenController>();
                if (sharedSettingsScreen != null)
                {
                    sharedSettingsScreen.Open(() => { });
                }
                else
                {
                    ToggleSettings(true);
                }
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
