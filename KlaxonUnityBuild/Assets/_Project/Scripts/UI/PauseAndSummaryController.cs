using System;
using Klaxon.Core;
using Klaxon.Settings;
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

        private VisualElement _pauseBackdrop;
        private VisualElement _summaryBackdrop;
        private VisualElement _summaryCard;
        private VisualElement _detonationFlash;
        private VisualElement _introSkipBanner;
        private Label _introSkipLabel;
        private Label _summaryTitle;
        private Label _summaryBody;
        private Button _summaryNextBtn;
        private bool _isPaused;
        private float _flashTimer;
        private float _flashDuration;
        private float _flashPeakOpacity = 1f;
        private Action _customRetryHandler;

        public bool IsPaused => _isPaused;
        public event Action<bool> OnPauseToggled;
        public event Action OnRestartRequested;

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
        }

        private void OnEnable() => BindUi();
        private void Start() => BindUi();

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
                if (paused) _pauseBackdrop.RemoveFromClassList("hidden");
                else _pauseBackdrop.AddToClassList("hidden");
            }

            UnityEngine.Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            UnityEngine.Cursor.visible = paused;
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

        public void ShowSummary(string title, string details, bool isDetonation = false, string primaryBtnLabel = null)
        {
            BindUiIfNeeded();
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

            if (_summaryBody != null) _summaryBody.text = details;
            if (_summaryNextBtn != null)
            {
                _summaryNextBtn.text = string.IsNullOrEmpty(primaryBtnLabel)
                    ? (isDetonation ? "RETRY SECTOR" : "CONTINUE / RETRY")
                    : primaryBtnLabel;
            }

            _summaryBackdrop?.RemoveFromClassList("hidden");
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        public void HideSummary()
        {
            _summaryBackdrop?.AddToClassList("hidden");
            if (_detonationFlash != null)
            {
                _flashTimer = 0f;
                _detonationFlash.AddToClassList("hidden");
            }
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame)
            {
                if (sharedSettingsScreen != null && sharedSettingsScreen.IsOpen)
                {
                    return;
                }

                SetPaused(!_isPaused);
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
            _summaryNextBtn = root.Q<Button>("btn-summary-next");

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
            BindBtn(root, "btn-main-menu", () =>
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(titleSceneName);
            });
            BindBtn(root, "btn-summary-next", () =>
            {
                Time.timeScale = 1f;
                HideSummary();
                if (_customRetryHandler != null)
                {
                    _customRetryHandler.Invoke();
                }
                else
                {
                    SceneManager.LoadScene(SceneManager.GetActiveScene().name);
                }
            });
            BindBtn(root, "btn-summary-menu", () =>
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(titleSceneName);
            });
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
