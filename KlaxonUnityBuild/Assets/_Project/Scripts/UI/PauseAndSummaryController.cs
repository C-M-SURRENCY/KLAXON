using System;
using System.Collections.Generic;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Networking;
using Klaxon.Player;
using Klaxon.Settings;
using Klaxon.Voice;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// Pure UI Toolkit controller for Pause Menu, End-of-Sector / Deadpan Detonation Debrief screen,
    /// intro skip banner, and detonation white flash (softened automatically when ReducedFlashes is on).
    /// </summary>
    public sealed class PauseAndSummaryController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private SettingsScreenController sharedSettingsScreen;
        [SerializeField] private string titleSceneName = "TitleScreen";
        [SerializeField] private string lobbySceneName = "StagingLobby";

        private VisualElement _pauseBackdrop;
        private VisualElement _summaryBackdrop;
        private VisualElement _summaryCard;
        private VisualElement _detonationFlash;
        private VisualElement _introSkipBanner;
        private Label _introSkipLabel;
        private Label _summaryTitle;
        private Label _summaryBody;
        private Label _summaryStamp;
        private VisualElement _summaryLootIcons;
        private Button _summaryNextBtn;
        private Button _summaryLobbyBtn;
        private VisualElement _crewRosterBox;
        private GreyboxPlayerController _cachedPlayer;
        private CustomizationScreenController _cachedCustomUi;
        private QuartermasterShopController _cachedShopUi;
        private DriverDispatchController _cachedDispatchUi;
        private bool _summaryOpen;
        private float _rosterRefreshTimer;
        private bool _isPaused;
        private static int _lastSubModalCloseFrame = -1;

        public static void NotifySubModalClosed()
        {
            _lastSubModalCloseFrame = Time.frameCount;
        }
        private float _flashTimer;
        private float _flashDuration;
        private float _flashPeakOpacity = 1f;
        private Action _customRetryHandler;
        private Action _summaryPrimaryOverride;
        private AudioSource _stingSource;
        private AudioClip _quotaMissedStingClip;

        public bool IsPaused => _isPaused;
        public event Action<bool> OnPauseToggled;
        public event Action OnRestartRequested;

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            EnsureStingAudio();
        }

        private void OnDestroy()
        {
            if (_quotaMissedStingClip != null) Destroy(_quotaMissedStingClip);
        }

        private void OnEnable() => BindUi();
        private void Start()
        {
            BindUi();
            _cachedPlayer = FindAnyObjectByType<GreyboxPlayerController>();
            _cachedPlayer?.SetPauseControllerOwnsEscape(true);
        }

        public void SetCustomRetryHandler(Action handler)
        {
            _customRetryHandler = handler;
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            if (_pauseBackdrop != null)
            {
                if (paused)
                {
                    _pauseBackdrop.RemoveFromClassList("hidden");
                    RebuildCrewVoiceRoster();
                }
                else _pauseBackdrop.AddToClassList("hidden");
            }

            if (_cachedPlayer == null) _cachedPlayer = FindAnyObjectByType<GreyboxPlayerController>();
            if (_cachedPlayer != null)
            {
                _cachedPlayer.SetCursorUnlockedByUi(paused);
            }
            else
            {
                UnityEngine.Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
                UnityEngine.Cursor.visible = paused;
            }
            OnPauseToggled?.Invoke(paused);
        }

        public void SetSettingsScreen(SettingsScreenController settingsScreen)
        {
            sharedSettingsScreen = settingsScreen;
        }

        public void SetIntroSkipBannerVisible(bool visible, string text = null)
        {
            BindUiIfNeeded();
            if (_introSkipBanner == null) return;
            if (!string.IsNullOrEmpty(text) && _introSkipLabel != null)
            {
                _introSkipLabel.text = text;
            }

            if (visible) _introSkipBanner.RemoveFromClassList("hidden");
            else _introSkipBanner.AddToClassList("hidden");
        }

        public void TriggerDetonationFlash(float durationSec = 0.85f)
        {
            BindUiIfNeeded();
            bool reduced = SettingsManager.Instance != null && SettingsManager.Instance.Current.reducedFlashes;
            _flashDuration = Mathf.Max(0.15f, reduced ? durationSec * 0.45f : durationSec);
            _flashTimer = _flashDuration;
            _flashPeakOpacity = reduced ? 0.28f : 1.0f;

            if (_detonationFlash != null)
            {
                _detonationFlash.style.backgroundColor = reduced
                    ? new Color(0.55f, 0.36f, 0.28f, 1f)
                    : new Color(1.0f, 0.98f, 0.92f, 1f);
                _detonationFlash.style.opacity = _flashPeakOpacity;
                _detonationFlash.RemoveFromClassList("hidden");
            }
        }

        public void ShowSummary(
            string title,
            string details,
            bool isDetonation = false,
            string primaryBtnLabel = null,
            string stampText = null,
            Action primaryActionOverride = null,
            bool playMissedSting = false,
            IReadOnlyList<WorldItemKind> extractedKinds = null)
        {
            BindUiIfNeeded();
            _summaryPrimaryOverride = primaryActionOverride;

            if (_summaryCard != null)
            {
                if (isDetonation) _summaryCard.AddToClassList("modal-card-danger");
                else _summaryCard.RemoveFromClassList("modal-card-danger");
            }

            if (_summaryTitle != null)
            {
                _summaryTitle.text = title;
                if (isDetonation) _summaryTitle.AddToClassList("modal-title-danger");
                else _summaryTitle.RemoveFromClassList("modal-title-danger");
            }

            if (_summaryStamp != null)
            {
                if (!string.IsNullOrEmpty(stampText))
                {
                    _summaryStamp.text = stampText;
                    _summaryStamp.RemoveFromClassList("hidden");
                }
                else
                {
                    _summaryStamp.AddToClassList("hidden");
                }
            }

            if (_summaryLootIcons != null)
            {
                _summaryLootIcons.Clear();
                ItemIconCatalogSO icons = ItemIconCatalogSO.Instance;
                if (extractedKinds != null && extractedKinds.Count > 0 && icons != null)
                {
                    for (int i = 0; i < extractedKinds.Count; i++)
                    {
                        Sprite sp = icons.GetIcon(extractedKinds[i]);
                        if (sp == null) continue;
                        VisualElement badge = new VisualElement();
                        badge.AddToClassList("summary-loot-badge");
                        badge.style.backgroundImage = new StyleBackground(sp);
                        _summaryLootIcons.Add(badge);
                    }
                    _summaryLootIcons.RemoveFromClassList("hidden");
                }
                else
                {
                    _summaryLootIcons.AddToClassList("hidden");
                }
            }

            if (_summaryBody != null) _summaryBody.text = details;
            if (_summaryNextBtn != null)
            {
                string nextText = string.IsNullOrEmpty(primaryBtnLabel)
                    ? (isDetonation ? "GARAGE" : "CONTINUE")
                    : primaryBtnLabel;
                _summaryNextBtn.text = nextText;
                if (_summaryLobbyBtn != null)
                {
                    if (string.Equals(nextText.Trim(), "GARAGE", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(nextText.Trim(), "RETURN TO LOBBY", StringComparison.OrdinalIgnoreCase))
                        _summaryLobbyBtn.AddToClassList("hidden");
                    else
                        _summaryLobbyBtn.RemoveFromClassList("hidden");
                }
            }

            if (playMissedSting && _stingSource != null && _quotaMissedStingClip != null)
            {
                _stingSource.PlayOneShot(_quotaMissedStingClip, 0.90f);
            }

            _summaryOpen = true;
            _summaryBackdrop?.RemoveFromClassList("hidden");
            if (_cachedPlayer == null) _cachedPlayer = FindAnyObjectByType<GreyboxPlayerController>();
            if (_cachedPlayer != null) _cachedPlayer.SetCursorUnlockedByUi(true);
            else
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
            }
        }

        private void EnsureStingAudio()
        {
            _stingSource = gameObject.AddComponent<AudioSource>();
            _stingSource.playOnAwake = false;
            _stingSource.spatialBlend = 0f;
            KlaxonAudioGroups.Route(_stingSource, KlaxonAudioChannel.UI);

            const int sr = 22050;
            int len = (int)(sr * 1.1f);
            float[] buf = new float[len];
            var rng = new System.Random(1985);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Harsh metallic shutter slam + falling Soviet klaxon sting
                float slam = t < 0.25f ? (Mathf.Sin(t * Mathf.PI * 2f * 68f) * 0.8f + n * 0.5f) * Mathf.Exp(-t * 14f) : 0f;
                float horn = Mathf.Sin(t * Mathf.PI * 2f * (220f - t * 68f)) * 0.45f * Mathf.Exp(-t * 1.9f);
                buf[i] = Mathf.Clamp(slam + horn, -1f, 1f);
            }

            _quotaMissedStingClip = AudioClip.Create("Greybox_QuotaMissedSting", len, 1, sr, false);
            _quotaMissedStingClip.SetData(buf, 0);
            _stingSource.clip = _quotaMissedStingClip;
        }

        public void HideSummary()
        {
            _summaryOpen = false;
            _summaryBackdrop?.AddToClassList("hidden");
            if (_detonationFlash != null)
            {
                _flashTimer = 0f;
                _detonationFlash.AddToClassList("hidden");
            }
            if (!_isPaused)
            {
                if (_cachedPlayer == null) _cachedPlayer = FindAnyObjectByType<GreyboxPlayerController>();
                if (_cachedPlayer != null) _cachedPlayer.SetCursorUnlockedByUi(false);
            }
        }

        private bool IsAnySubModalOpen()
        {
            if (sharedSettingsScreen != null && sharedSettingsScreen.IsOpen) return true;
            if (_cachedCustomUi == null) _cachedCustomUi = FindAnyObjectByType<CustomizationScreenController>();
            if (_cachedCustomUi != null && _cachedCustomUi.IsOpen) return true;
            if (_cachedShopUi == null) _cachedShopUi = FindAnyObjectByType<QuartermasterShopController>();
            if (_cachedShopUi != null && _cachedShopUi.IsOpen) return true;
            if (_cachedDispatchUi == null) _cachedDispatchUi = FindAnyObjectByType<DriverDispatchController>();
            if (_cachedDispatchUi != null && _cachedDispatchUi.IsOpen) return true;
            return false;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            bool pauseKeyPressed = kb != null && (kb.pKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame);
            if (pauseKeyPressed && !_summaryOpen && _lastSubModalCloseFrame != Time.frameCount)
            {
                if (IsAnySubModalOpen())
                {
                    return;
                }

                SetPaused(!_isPaused);
            }

            if (_isPaused)
            {
                _rosterRefreshTimer += Time.unscaledDeltaTime;
                if (_rosterRefreshTimer >= 0.20f)
                {
                    _rosterRefreshTimer = 0f;
                    RebuildCrewVoiceRoster();
                }
            }

            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(_flashTimer / Mathf.Max(0.05f, _flashDuration));
                if (_detonationFlash != null)
                {
                    // Hold sharp peak briefly, then decay smoothly.
                    float alpha = u > 0.7f ? _flashPeakOpacity : _flashPeakOpacity * (u / 0.7f);
                    _detonationFlash.style.opacity = alpha;
                }

                if (_flashTimer <= 0f)
                {
                    _detonationFlash?.AddToClassList("hidden");
                }
            }
        }

        private void BindUiIfNeeded()
        {
            if (_summaryBackdrop == null || _detonationFlash == null)
            {
                BindUi();
            }
        }

        private void BindUi()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null) return;
            VisualElement root = uiDocument.rootVisualElement;
            _pauseBackdrop = root.Q<VisualElement>("pause-backdrop");
            _summaryBackdrop = root.Q<VisualElement>("summary-backdrop");
            _summaryCard = root.Q<VisualElement>("summary-card");
            _detonationFlash = root.Q<VisualElement>("detonation-flash");
            _introSkipBanner = root.Q<VisualElement>("intro-skip-banner");
            _introSkipLabel = root.Q<Label>("intro-skip-label");
            _summaryTitle = root.Q<Label>("summary-title");
            _summaryBody = root.Q<Label>("summary-body");
            _summaryStamp = root.Q<Label>("summary-stamp");
            _summaryLootIcons = root.Q<VisualElement>("summary-loot-icons");
            _summaryNextBtn = root.Q<Button>("btn-summary-next");
            _summaryLobbyBtn = root.Q<Button>("btn-summary-lobby");
            _crewRosterBox = root.Q<VisualElement>("pause-crew-roster");

            BindBtn(root, "btn-resume", () => SetPaused(false));
            BindBtn(root, "btn-pause-settings", () =>
            {
                if (sharedSettingsScreen == null) sharedSettingsScreen = FindAnyObjectByType<SettingsScreenController>();
                if (sharedSettingsScreen != null)
                {
                    _pauseBackdrop?.AddToClassList("hidden");
                    sharedSettingsScreen.Open(() =>
                    {
                        if (_isPaused) _pauseBackdrop?.RemoveFromClassList("hidden");
                    });
                }
            });
            BindBtn(root, "btn-restart", () =>
            {
                Time.timeScale = 1f;
                OnRestartRequested?.Invoke();
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            });
            BindBtn(root, "btn-return-lobby", () =>
            {
                Time.timeScale = 1f;
                _isPaused = false;
                Klaxon.Acoustics.KlaxonAudioMixerHook.ResetDreadSilenceDuckImmediate();
                if (KlaxonNetworkBootstrap.Instance != null && KlaxonNetworkBootstrap.Instance.IsServerRunning)
                    KlaxonNetworkBootstrap.Instance.LoadGlobalScene(lobbySceneName);
                else
                    SceneManager.LoadScene(lobbySceneName);
            });
            BindBtn(root, "btn-main-menu", () =>
            {
                Time.timeScale = 1f;
                _isPaused = false;
                if (KlaxonNetworkBootstrap.Instance != null) KlaxonNetworkBootstrap.Instance.Disconnect(returnToTitle: true);
                else SceneManager.LoadScene(titleSceneName);
            });
            BindBtn(root, "btn-summary-next", () =>
            {
                Time.timeScale = 1f;
                HideSummary();
                if (_summaryPrimaryOverride != null)
                {
                    Action cb = _summaryPrimaryOverride;
                    _summaryPrimaryOverride = null;
                    cb.Invoke();
                }
                else if (_customRetryHandler != null)
                {
                    _customRetryHandler.Invoke();
                }
                else
                {
                    SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                }
            });
            BindBtn(root, "btn-summary-lobby", () =>
            {
                Time.timeScale = 1f;
                _summaryOpen = false;
                Klaxon.Acoustics.KlaxonAudioMixerHook.ResetDreadSilenceDuckImmediate();
                if (KlaxonNetworkBootstrap.Instance != null && KlaxonNetworkBootstrap.Instance.IsServerRunning)
                    KlaxonNetworkBootstrap.Instance.LoadGlobalScene(lobbySceneName);
                else
                    SceneManager.LoadScene(lobbySceneName);
            });
            BindBtn(root, "btn-summary-menu", () =>
            {
                Time.timeScale = 1f;
                _summaryOpen = false;
                if (KlaxonNetworkBootstrap.Instance != null) KlaxonNetworkBootstrap.Instance.Disconnect(returnToTitle: true);
                else SceneManager.LoadScene(titleSceneName);
            });
        }

        private void RebuildCrewVoiceRoster()
        {
            if (_crewRosterBox == null) return;
            _crewRosterBox.Clear();

            Label hdr = new Label("CREW COMMS (PROXIMITY VOIP)");
            hdr.style.color = new Color(0.84f, 0.68f, 0.32f, 1f);
            hdr.style.fontSize = 10f;
            hdr.style.marginBottom = 4f;
            hdr.style.unityFontStyleAndWeight = FontStyle.Bold;
            _crewRosterBox.Add(hdr);

            bool any = false;
            for (int i = 0; i < NetworkPlayer.ActivePlayers.Count; i++)
            {
                NetworkPlayer np = NetworkPlayer.ActivePlayers[i];
                if (np == null) continue;
                any = true;
                int slot = Mathf.Clamp(np.StencilSlot.Value, 1, 4);
                string sym = SettingsManager.Instance != null && SettingsManager.Instance.Current.colorblindTapeSymbols
                    ? SettingsManager.GetTapeSymbolForSlot(slot) + " "
                    : string.Empty;
                int cid = np.OwnerId;
                bool isSelf = np.IsOwner;
                bool muted = !isSelf && NetworkVoiceBridge.IsClientMuted(cid);
                NetworkVoiceBridge vb = np.GetComponent<NetworkVoiceBridge>();
                float rms = vb != null ? vb.SmoothedRms : 0f;
                bool speaking = vb != null && vb.IsSpeaking;

                VisualElement row = new VisualElement();
                row.AddToClassList("crew-roster-row");
                VisualElement left = new VisualElement();
                left.AddToClassList("crew-roster-left");

                VisualElement pip = new VisualElement();
                pip.AddToClassList("crew-voice-pip");
                pip.style.backgroundColor = muted
                    ? new Color(0.55f, 0.16f, 0.14f, 1f)
                    : speaking
                        ? (rms >= VoiceConstants.YellMinRms ? new Color(0.98f, 0.66f, 0.16f, 1f) : new Color(0.24f, 0.90f, 0.38f, 1f))
                        : new Color(0.24f, 0.28f, 0.24f, 1f);
                left.Add(pip);

                string deadTag = np.SyncIsDead.Value ? " [DEAD]" : string.Empty;
                Label lbl = new Label($"{sym}OP-0{slot}{(isSelf ? " (YOU)" : "")}{deadTag}");
                lbl.AddToClassList("crew-roster-label");
                left.Add(lbl);
                row.Add(left);

                if (!isSelf)
                {
                    Button muteBtn = new Button(() =>
                    {
                        NetworkVoiceBridge.ToggleClientMuted(cid);
                        RebuildCrewVoiceRoster();
                    }) { text = muted ? "UNMUTE" : "MUTE" };
                    muteBtn.AddToClassList("crew-mute-btn");
                    if (muted) muteBtn.AddToClassList("crew-mute-btn-active");
                    row.Add(muteBtn);
                }

                _crewRosterBox.Add(row);
            }

            if (!any)
            {
                Label solo = new Label("OP-01 (SOLO / OFFLINE)");
                solo.AddToClassList("crew-roster-label");
                _crewRosterBox.Add(solo);
            }
        }

        private static void BindBtn(VisualElement root, string name, Action onClick)
        {
            Button btn = root.Q<Button>(name);
            if (btn != null)
            {
                btn.clicked -= onClick;
                btn.clicked += onClick;
            }
        }
    }
}
