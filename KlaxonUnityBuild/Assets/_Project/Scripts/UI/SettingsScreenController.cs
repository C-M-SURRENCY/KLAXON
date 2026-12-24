using System;
using System.Collections.Generic;
using System.Linq;
using Klaxon.Settings;
using Klaxon.Voice;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// Shared AAA 5-tab UI Toolkit Settings screen mounted identically from both
    /// TitleScreenController and PauseAndSummaryController. Zero uGUI.
    /// Includes 15-second Display Revert safety dialog, live URP/Volume/AudioMixer preview,
    /// interactive New Input System key rebinding with duplicate-conflict detection, and Esc priority chain.
    /// </summary>
    public sealed class SettingsScreenController : MonoBehaviour
    {
        private static readonly int[] FpsChoices = { 30, 60, 90, 120, 144, 240, -1 };
        private static readonly string[] FpsLabels = { "30", "60", "90", "120", "144", "240", "Unlimited" };

        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private InputActionAsset inputActionsAsset;

        private VisualElement _root;
        private VisualElement _backdrop;
        private VisualElement _revertModal;
        private Label _dirtyIndicator;
        private Label _revertCountdownLabel;
        private Label _conflictBanner;
        private VisualElement _rebindContainer;

        private Button[] _tabButtons = new Button[5];
        private VisualElement[] _tabPages = new VisualElement[5];
        private SettingsTab _activeTab = SettingsTab.Display;

        private SettingsData _workingCopy;
        private SettingsData _snapshotBeforeDisplayChange;
        private bool _isDirty;
        private bool _isOpen;
        private bool _revertModalActive;
        private float _revertTimerSec;
        private Action _onClosedCallback;

        // Deduplicated resolutions & dynamic refresh rates
        private readonly List<Vector2Int> _resolutions = new List<Vector2Int>();
        private readonly List<RefreshRate> _refreshRates = new List<RefreshRate>();

        // Rebind state
        private InputActionRebindingExtensions.RebindingOperation _activeRebindOp;
        private readonly Dictionary<string, Button> _rebindButtons = new Dictionary<string, Button>();
        private bool _listeningPttKey;
        private readonly List<string> _micDevices = new List<string>();
        private VisualElement _voiceMeterFill;
        private VisualElement _voiceGateMarker;
        private Label _voiceMicStatus;
        private Label _voicePttWarning;
        private Button _btnVoicePtt;
        private Button _btnTestMic;

        public bool IsOpen => _isOpen;

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            if (inputActionsAsset != null)
            {
                SettingsManager.Instance.RegisterInputActionAsset(inputActionsAsset);
            }
        }

        private void OnEnable()
        {
            BindUi();
        }

        private void OnDisable()
        {
            CancelActiveRebind();
            _listeningPttKey = false;
            FishNetProximityVoiceSystem.StopLoopbackIfActive();
        }

        public void SetReferences(UIDocument doc, InputActionAsset actions)
        {
            uiDocument = doc;
            inputActionsAsset = actions;
            if (actions != null && Application.isPlaying) SettingsManager.Instance.RegisterInputActionAsset(actions);
            BindUi();
        }

        public void Open(Action onClosed = null)
        {
            _onClosedCallback = onClosed;
            _workingCopy = SettingsManager.Instance.Current.Clone();
            _isDirty = false;
            _isOpen = true;
            BindUi();
            PopulateVoiceDevices();
            PopulateControlsFromWorkingCopy();
            SwitchTab(_activeTab);
            _backdrop?.RemoveFromClassList("hidden");
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        public void Close()
        {
            CancelActiveRebind();
            _listeningPttKey = false;
            FishNetProximityVoiceSystem.Instance.SetLoopbackEnabled(false);
            UpdateTestMicButtonVisual(false);
            if (_revertModalActive)
            {
                RevertDisplaySafetyChanges();
            }

            _isOpen = false;
            PauseAndSummaryController.NotifySubModalClosed();
            _backdrop?.AddToClassList("hidden");
            Action cb = _onClosedCallback;
            _onClosedCallback = null;
            cb?.Invoke();
        }

        private void Update()
        {
            if (!_isOpen)
            {
                return;
            }

            // Esc priority: (1) cancel active rebind/PTT capture, (2) revert display safety modal, (3) close Settings.
            if (_listeningPttKey)
            {
                PollPttRebindKey();
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (_activeRebindOp != null)
                {
                    CancelActiveRebind();
                    return;
                }

                if (_revertModalActive)
                {
                    RevertDisplaySafetyChanges();
                    return;
                }

                Close();
                return;
            }

            if (_revertModalActive)
            {
                _revertTimerSec -= Time.unscaledDeltaTime;
                if (_revertCountdownLabel != null)
                {
                    _revertCountdownLabel.text = $"Reverting automatically in {Mathf.CeilToInt(Mathf.Max(0f, _revertTimerSec))} seconds...";
                }

                if (_revertTimerSec <= 0f)
                {
                    RevertDisplaySafetyChanges();
                }
            }

            UpdateVoiceLiveMeter();
        }

        private void BindUi()
        {
            if (uiDocument == null || uiDocument.rootVisualElement == null)
            {
                return;
            }

            _root = uiDocument.rootVisualElement;
            _backdrop = _root.Q<VisualElement>("settings-backdrop");
            _revertModal = _root.Q<VisualElement>("revert-modal");
            _dirtyIndicator = _root.Q<Label>("dirty-indicator");
            _revertCountdownLabel = _root.Q<Label>("revert-countdown");
            _conflictBanner = _root.Q<Label>("rebind-conflict");
            _rebindContainer = _root.Q<VisualElement>("rebind-container");
            _voiceMeterFill = _root.Q<VisualElement>("voice-meter-fill");
            _voiceGateMarker = _root.Q<VisualElement>("voice-gate-marker");
            _voiceMicStatus = _root.Q<Label>("voice-mic-status");
            _voicePttWarning = _root.Q<Label>("voice-ptt-warning");
            _btnVoicePtt = _root.Q<Button>("btn-voice-ptt");
            _btnTestMic = _root.Q<Button>("btn-test-mic");

            _tabButtons = new[]
            {
                _root.Q<Button>("tab-display"),
                _root.Q<Button>("tab-graphics"),
                _root.Q<Button>("tab-audio"),
                _root.Q<Button>("tab-controls"),
                _root.Q<Button>("tab-accessibility")
            };
            _tabPages = new[]
            {
                _root.Q<VisualElement>("page-display"),
                _root.Q<VisualElement>("page-graphics"),
                _root.Q<VisualElement>("page-audio"),
                _root.Q<VisualElement>("page-controls"),
                _root.Q<VisualElement>("page-accessibility")
            };

            for (int i = 0; i < _tabButtons.Length; i++)
            {
                SettingsTab tab = (SettingsTab)i;
                if (_tabButtons[i] != null)
                {
                    _tabButtons[i].clicked -= () => SwitchTab(tab);
                    _tabButtons[i].clicked += () => SwitchTab(tab);
                }
            }

            BindButton("btn-apply", ApplyChanges);
            BindButton("btn-revert", RevertWorkingCopy);
            BindButton("btn-reset-tab", ResetCurrentTab);
            BindButton("btn-back", Close);
            BindButton("btn-keep-display", ConfirmDisplaySafetyChanges);
            BindButton("btn-revert-display", RevertDisplaySafetyChanges);
            BindButton("btn-voice-ptt", BeginPttRebind);
            BindButton("btn-test-mic", ToggleMicLoopbackTest);

            BuildDisplayDropdowns();
            BuildStaticDropdowns();
            WireValueCallbacks();
            BuildRebindRows();
        }

        private void BuildDisplayDropdowns()
        {
            _resolutions.Clear();
            foreach (Resolution r in Screen.resolutions)
            {
                Vector2Int pair = new Vector2Int(r.width, r.height);
                if (!_resolutions.Contains(pair))
                {
                    _resolutions.Add(pair);
                }
            }

            if (_resolutions.Count == 0)
            {
                _resolutions.Add(new Vector2Int(1920, 1080));
                _resolutions.Add(new Vector2Int(1280, 720));
            }

            _resolutions.Sort((a, b) => (b.x * b.y).CompareTo(a.x * a.y));

            DropdownField ddRes = _root.Q<DropdownField>("dd-resolution");
            if (ddRes != null)
            {
                ddRes.choices = _resolutions.Select(r => $"{r.x} x {r.y}").ToList();
            }

            DropdownField ddMode = _root.Q<DropdownField>("dd-display-mode");
            if (ddMode != null)
            {
                ddMode.choices = new List<string> { "Exclusive Fullscreen", "Borderless Fullscreen", "Windowed" };
            }

            DropdownField ddFps = _root.Q<DropdownField>("dd-fps-limit");
            if (ddFps != null)
            {
                ddFps.choices = FpsLabels.ToList();
            }

            RebuildRefreshDropdownForCurrentResolution();
        }

        private void RebuildRefreshDropdownForCurrentResolution()
        {
            _refreshRates.Clear();
            int w = _workingCopy != null ? _workingCopy.resolutionWidth : Screen.currentResolution.width;
            int h = _workingCopy != null ? _workingCopy.resolutionHeight : Screen.currentResolution.height;

            foreach (Resolution r in Screen.resolutions)
            {
                if (r.width == w && r.height == h)
                {
                    double hz = r.refreshRateRatio.value;
                    if (!_refreshRates.Any(existing => Math.Abs(existing.value - hz) < 0.5))
                    {
                        _refreshRates.Add(r.refreshRateRatio);
                    }
                }
            }

            if (_refreshRates.Count == 0)
            {
                _refreshRates.Add(new RefreshRate { numerator = 60, denominator = 1 });
            }

            _refreshRates.Sort((a, b) => b.value.CompareTo(a.value));

            DropdownField ddRefresh = _root.Q<DropdownField>("dd-refresh");
            if (ddRefresh != null)
            {
                ddRefresh.choices = _refreshRates.Select(rr => $"{Mathf.RoundToInt((float)rr.value)} Hz").ToList();
            }
        }

        private void BuildStaticDropdowns()
        {
            SetChoices("dd-preset", "Low", "Medium", "High", "Ultra", "Custom");
            SetChoices("dd-texture", "Full", "Half", "Quarter");
            SetChoices("dd-shadows", "Off", "Low", "Medium", "High", "Ultra");
            SetChoices("dd-aa", "Off", "FXAA", "SMAA");
            SetChoices("dd-aniso", "Disabled", "Enable", "Force Enable");
            SetChoices("dd-voice-mode", "Push-to-Talk", "Open Mic");
            SetChoices("dd-sub-size", "Small", "Medium", "Large");
            SetChoices("dd-grip-mode", "Hold", "Toggle");
            SetChoices("dd-crouch-mode", "Hold", "Toggle");
            SetChoices("dd-sprint-mode", "Hold", "Toggle");
            SetChoices("dd-crosshair-style", "Dot", "Minimal", "Off");
            SetChoices("dd-language", Enum.GetValues(typeof(KlaxonLanguage)).Cast<KlaxonLanguage>().Select(LocalizationHook.GetDisplayName).ToArray());
        }

        private void WireValueCallbacks()
        {
            if (_root == null) return;

            // Display
            DropdownField ddRes = _root.Q<DropdownField>("dd-resolution");
            ddRes?.RegisterValueChangedCallback(evt =>
            {
                if (_workingCopy == null) return;
                int idx = ddRes.index;
                if (idx >= 0 && idx < _resolutions.Count)
                {
                    _workingCopy.resolutionWidth = _resolutions[idx].x;
                    _workingCopy.resolutionHeight = _resolutions[idx].y;
                    RebuildRefreshDropdownForCurrentResolution();
                    MarkDirty();
                }
            });

            DropdownField ddRefresh = _root.Q<DropdownField>("dd-refresh");
            ddRefresh?.RegisterValueChangedCallback(evt =>
            {
                if (_workingCopy == null) return;
                int idx = ddRefresh.index;
                if (idx >= 0 && idx < _refreshRates.Count)
                {
                    _workingCopy.refreshRateNumerator = (int)Math.Max(1, _refreshRates[idx].numerator);
                    _workingCopy.refreshRateDenominator = (int)Math.Max(1, _refreshRates[idx].denominator);
                    MarkDirty();
                }
            });

            WireDropdownIndex("dd-display-mode", i => { _workingCopy.displayMode = (KlaxonDisplayMode)i; });
            WireToggle("tg-vsync", v => { _workingCopy.vSync = v; UpdateVSyncDimState(v); });
            WireDropdownIndex("dd-fps-limit", i => { _workingCopy.frameRateLimit = FpsChoices[Mathf.Clamp(i, 0, FpsChoices.Length - 1)]; });
            WireSlider("sl-brightness", "val-brightness", v => { _workingCopy.brightnessEv = v; SettingsManager.Instance.ApplyPreview(_workingCopy); }, v => $"{v:+0.0;-0.0;0.0} EV");

            // Graphics
            DropdownField ddPreset = _root.Q<DropdownField>("dd-preset");
            ddPreset?.RegisterValueChangedCallback(evt =>
            {
                if (_workingCopy == null) return;
                KlaxonQualityPreset p = (KlaxonQualityPreset)ddPreset.index;
                if (p != KlaxonQualityPreset.Custom)
                {
                    _workingCopy.ApplyQualityPreset(p);
                    PopulateControlsFromWorkingCopy();
                }

                SettingsManager.Instance.ApplyPreview(_workingCopy);
                MarkDirty();
            });

            WireDropdownIndex("dd-texture", i => { _workingCopy.textureQuality = (KlaxonTextureQuality)i; SetCustomPreset(); });
            WireDropdownIndex("dd-shadows", i => { _workingCopy.shadowQuality = (KlaxonShadowQuality)i; SetCustomPreset(); });
            WireDropdownIndex("dd-aa", i => { _workingCopy.antiAliasing = (KlaxonAntiAliasingMode)i; SetCustomPreset(); });
            WireDropdownIndex("dd-aniso", i => { _workingCopy.anisotropicFiltering = (KlaxonAnisotropicMode)i; SetCustomPreset(); });
            WireSlider("sl-render-scale", "val-render-scale", v => { _workingCopy.renderScale = v; SetCustomPreset(); }, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireSlider("sl-fov", "val-fov", v => { _workingCopy.fieldOfViewDeg = v; SettingsManager.Instance.ApplyPreview(_workingCopy); }, v => $"{Mathf.RoundToInt(v)}°");
            WireSlider("sl-grain", "val-grain", v => { _workingCopy.filmGrainIntensity = v; SettingsManager.Instance.ApplyPreview(_workingCopy); }, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireToggle("tg-ao-fog", v => { _workingCopy.ambientOcclusionFogEnabled = v; SetCustomPreset(); });
            WireToggle("tg-motion-blur", v => { _workingCopy.motionBlurEnabled = v; SetCustomPreset(); });
            WireToggle("tg-chroma", v => { _workingCopy.chromaticAberrationEnabled = v; SetCustomPreset(); });
            WireToggle("tg-vignette", v => { _workingCopy.vignetteEnabled = v; SetCustomPreset(); });

            // Audio
            WireSlider("sl-master", "val-master", v => { _workingCopy.masterVolume = v; SettingsManager.Instance.ApplyPreview(_workingCopy); }, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireSlider("sl-sfx", "val-sfx", v => { _workingCopy.sfxVolume = v; SettingsManager.Instance.ApplyPreview(_workingCopy); }, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireSlider("sl-ambient", "val-ambient", v => { _workingCopy.ambientVolume = v; SettingsManager.Instance.ApplyPreview(_workingCopy); }, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireSlider("sl-siren", "val-siren", v => { _workingCopy.sirenVolume = v; SettingsManager.Instance.ApplyPreview(_workingCopy); }, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireSlider("sl-voice", "val-voice", v => { _workingCopy.voiceVolume = v; SettingsManager.Instance.ApplyPreview(_workingCopy); }, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireSlider("sl-ui", "val-ui", v => { _workingCopy.uiVolume = v; SettingsManager.Instance.ApplyPreview(_workingCopy); }, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireToggle("tg-mute-unfocused", v => _workingCopy.muteWhenUnfocused = v);
            WireDropdownIndex("dd-voice-device", i =>
            {
                if (i >= 0 && i < _micDevices.Count)
                {
                    _workingCopy.voiceInputDevice = i == 0 ? string.Empty : _micDevices[i];
                    SettingsManager.Instance.ApplyPreview(_workingCopy);
                }
            });
            WireDropdownIndex("dd-voice-mode", i =>
            {
                _workingCopy.voiceMode = (KlaxonVoiceMode)i;
                UpdatePttRowDimState(_workingCopy.voiceMode);
                SettingsManager.Instance.ApplyPreview(_workingCopy);
            });
            WireSlider("sl-mic-gain", "val-mic-gain", v =>
            {
                _workingCopy.micInputGain = v;
                SettingsManager.Instance.ApplyPreview(_workingCopy);
            }, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireSlider("sl-voice-gate", "val-voice-gate", v =>
            {
                _workingCopy.voiceNoiseGate = v;
                UpdateVoiceGateMarker(v);
                SettingsManager.Instance.ApplyPreview(_workingCopy);
            }, v => $"{v:0.000}");
            WireToggle("tg-subtitles", v => _workingCopy.subtitlesEnabled = v);
            WireDropdownIndex("dd-sub-size", i => _workingCopy.subtitleSize = (KlaxonSubtitleSize)i);

            // Controls
            WireToggle("tg-link-sens", v => _workingCopy.linkSensitivityXY = v);
            WireSlider("sl-sens-x", "val-sens-x", v =>
            {
                _workingCopy.mouseSensitivityX = v;
                if (_workingCopy.linkSensitivityXY)
                {
                    _workingCopy.mouseSensitivityY = v;
                    Slider sy = _root.Q<Slider>("sl-sens-y");
                    sy?.SetValueWithoutNotify(v);
                    SetLabel("val-sens-y", $"{v:0.00}");
                }
            }, v => $"{v:0.00}");
            WireSlider("sl-sens-y", "val-sens-y", v =>
            {
                _workingCopy.mouseSensitivityY = v;
                if (_workingCopy.linkSensitivityXY)
                {
                    _workingCopy.mouseSensitivityX = v;
                    Slider sx = _root.Q<Slider>("sl-sens-x");
                    sx?.SetValueWithoutNotify(v);
                    SetLabel("val-sens-x", $"{v:0.00}");
                }
            }, v => $"{v:0.00}");
            WireToggle("tg-invert-y", v => _workingCopy.invertY = v);
            WireDropdownIndex("dd-grip-mode", i => _workingCopy.handleGripMode = (KlaxonInputMode)i);
            WireDropdownIndex("dd-crouch-mode", i => _workingCopy.crouchMode = (KlaxonInputMode)i);
            WireDropdownIndex("dd-sprint-mode", i => _workingCopy.sprintMode = (KlaxonInputMode)i);
            WireSlider("sl-headbob", "val-headbob", v => _workingCopy.headBobShakeIntensity = v, v => $"{Mathf.RoundToInt(v * 100f)}%");
            WireDropdownIndex("dd-crosshair-style", i => _workingCopy.crosshairStyle = (KlaxonCrosshairStyle)i);
            WireSlider("sl-crosshair-opacity", "val-crosshair-opacity", v => _workingCopy.crosshairOpacity = v, v => $"{Mathf.RoundToInt(v * 100f)}%");

            // Accessibility
            WireToggle("tg-reduced-flash", v => _workingCopy.reducedFlashes = v);
            WireToggle("tg-high-contrast", v => _workingCopy.highContrastHud = v);
            WireToggle("tg-colorblind-symbols", v => _workingCopy.colorblindTapeSymbols = v);
            WireDropdownIndex("dd-language", i => { _workingCopy.language = (KlaxonLanguage)i; LocalizationHook.SetLanguage(_workingCopy.language); });
        }

        private void BuildRebindRows()
        {
            if (_rebindContainer == null)
            {
                return;
            }

            _rebindContainer.Clear();
            _rebindButtons.Clear();

            InputActionAsset asset = inputActionsAsset ?? SettingsManager.Instance.ActiveInputAsset;
            if (asset == null)
            {
                Label info = new Label("Input actions not loaded yet — open gameplay scene to customize bindings.");
                info.AddToClassList("setting-note");
                _rebindContainer.Add(info);
                return;
            }

            InputActionMap map = asset.FindActionMap("Gameplay", false);
            if (map == null)
            {
                return;
            }

            foreach (InputAction action in map.actions)
            {
                if (action.name == "Look") continue;

                for (int bIdx = 0; bIdx < action.bindings.Count; bIdx++)
                {
                    InputBinding binding = action.bindings[bIdx];
                    if (binding.isComposite) continue;

                    string rowLabel = binding.isPartOfComposite
                        ? $"{action.name} ({binding.name.ToUpperInvariant()})"
                        : action.name;

                    VisualElement row = new VisualElement();
                    row.AddToClassList("rebind-row");

                    Label lbl = new Label(rowLabel);
                    lbl.AddToClassList("setting-label");
                    row.Add(lbl);

                    VisualElement controls = new VisualElement();
                    controls.AddToClassList("setting-control-wrap");

                    int capturedIdx = bIdx;
                    InputAction capturedAction = action;
                    string key = $"{action.id}:{bIdx}";

                    Button bindBtn = new Button(() => StartInteractiveRebind(capturedAction, capturedIdx, key));
                    bindBtn.AddToClassList("rebind-btn");
                    bindBtn.text = action.GetBindingDisplayString(bIdx);
                    _rebindButtons[key] = bindBtn;
                    controls.Add(bindBtn);

                    Button resetBtn = new Button(() =>
                    {
                        capturedAction.RemoveBindingOverride(capturedIdx);
                        bindBtn.text = capturedAction.GetBindingDisplayString(capturedIdx);
                        CheckDuplicateBindingConflicts(map);
                        MarkDirty();
                    }) { text = "RESET" };
                    resetBtn.AddToClassList("rebind-reset-btn");
                    controls.Add(resetBtn);

                    row.Add(controls);
                    _rebindContainer.Add(row);
                }
            }
        }

        private void StartInteractiveRebind(InputAction action, int bindingIndex, string uiKey)
        {
            CancelActiveRebind();
            if (!_rebindButtons.TryGetValue(uiKey, out Button btn)) return;

            bool wasEnabled = action.enabled;
            action.Disable();
            btn.text = "PRESS KEY (ESC)...";
            btn.AddToClassList("rebind-btn-listening");

            _activeRebindOp = action.PerformInteractiveRebinding(bindingIndex)
                .WithControlsExcluding("Mouse")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnCancel(op =>
                {
                    op.Dispose();
                    _activeRebindOp = null;
                    btn.RemoveFromClassList("rebind-btn-listening");
                    btn.text = action.GetBindingDisplayString(bindingIndex);
                    if (wasEnabled) action.Enable();
                })
                .OnComplete(op =>
                {
                    op.Dispose();
                    _activeRebindOp = null;
                    btn.RemoveFromClassList("rebind-btn-listening");
                    btn.text = action.GetBindingDisplayString(bindingIndex);
                    if (wasEnabled) action.Enable();
                    CheckDuplicateBindingConflicts(action.actionMap);
                    MarkDirty();
                })
                .Start();
        }

        private void CancelActiveRebind()
        {
            if (_activeRebindOp != null)
            {
                _activeRebindOp.Cancel();
            }
        }

        private void CheckDuplicateBindingConflicts(InputActionMap map)
        {
            if (_conflictBanner == null || map == null) return;
            var seen = new Dictionary<string, string>();
            var conflicts = new List<string>();

            foreach (InputAction a in map.actions)
            {
                for (int i = 0; i < a.bindings.Count; i++)
                {
                    if (a.bindings[i].isComposite) continue;
                    string path = a.bindings[i].effectivePath;
                    if (string.IsNullOrEmpty(path)) continue;

                    if (seen.TryGetValue(path, out string otherAction))
                    {
                        conflicts.Add($"{a.GetBindingDisplayString(i)} ({otherAction} / {a.name})");
                    }
                    else
                    {
                        seen[path] = a.name;
                    }
                }
            }

            if (conflicts.Count > 0)
            {
                _conflictBanner.text = $"DUPLICATE BINDING CONFLICT: {string.Join(", ", conflicts)}";
                _conflictBanner.RemoveFromClassList("hidden");
            }
            else
            {
                _conflictBanner.AddToClassList("hidden");
            }
        }

        private void PopulateControlsFromWorkingCopy()
        {
            if (_workingCopy == null || _root == null) return;

            int resIdx = _resolutions.FindIndex(r => r.x == _workingCopy.resolutionWidth && r.y == _workingCopy.resolutionHeight);
            SetDropdownIndex("dd-resolution", resIdx >= 0 ? resIdx : 0);
            RebuildRefreshDropdownForCurrentResolution();
            SetDropdownIndex("dd-refresh", 0);
            SetDropdownIndex("dd-display-mode", (int)_workingCopy.displayMode);
            SetToggle("tg-vsync", _workingCopy.vSync);
            UpdateVSyncDimState(_workingCopy.vSync);
            int fpsIdx = Array.IndexOf(FpsChoices, _workingCopy.frameRateLimit);
            SetDropdownIndex("dd-fps-limit", fpsIdx >= 0 ? fpsIdx : 3);
            SetSlider("sl-brightness", "val-brightness", _workingCopy.brightnessEv, v => $"{v:+0.0;-0.0;0.0} EV");

            SetDropdownIndex("dd-preset", (int)_workingCopy.qualityPreset);
            SetDropdownIndex("dd-texture", (int)_workingCopy.textureQuality);
            SetDropdownIndex("dd-shadows", (int)_workingCopy.shadowQuality);
            SetDropdownIndex("dd-aa", (int)_workingCopy.antiAliasing);
            SetDropdownIndex("dd-aniso", (int)_workingCopy.anisotropicFiltering);
            SetSlider("sl-render-scale", "val-render-scale", _workingCopy.renderScale, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetSlider("sl-fov", "val-fov", _workingCopy.fieldOfViewDeg, v => $"{Mathf.RoundToInt(v)}°");
            SetSlider("sl-grain", "val-grain", _workingCopy.filmGrainIntensity, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetToggle("tg-ao-fog", _workingCopy.ambientOcclusionFogEnabled);
            SetToggle("tg-motion-blur", _workingCopy.motionBlurEnabled);
            SetToggle("tg-chroma", _workingCopy.chromaticAberrationEnabled);
            SetToggle("tg-vignette", _workingCopy.vignetteEnabled);

            SetSlider("sl-master", "val-master", _workingCopy.masterVolume, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetSlider("sl-sfx", "val-sfx", _workingCopy.sfxVolume, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetSlider("sl-ambient", "val-ambient", _workingCopy.ambientVolume, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetSlider("sl-siren", "val-siren", _workingCopy.sirenVolume, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetSlider("sl-voice", "val-voice", _workingCopy.voiceVolume, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetSlider("sl-ui", "val-ui", _workingCopy.uiVolume, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetToggle("tg-mute-unfocused", _workingCopy.muteWhenUnfocused);
            SetDropdownIndex("dd-voice-mode", (int)_workingCopy.voiceMode);
            UpdatePttRowDimState(_workingCopy.voiceMode);
            if (_micDevices.Count > 0)
            {
                int devIdx = string.IsNullOrEmpty(_workingCopy.voiceInputDevice)
                    ? 0
                    : _micDevices.FindIndex(d => string.Equals(d, _workingCopy.voiceInputDevice, StringComparison.Ordinal));
                SetDropdownIndex("dd-voice-device", devIdx >= 0 ? devIdx : 0);
            }
            if (_btnVoicePtt != null) _btnVoicePtt.text = FishNetProximityVoiceSystem.FormatPttDisplay(_workingCopy.voicePttKey);
            SetSlider("sl-mic-gain", "val-mic-gain", _workingCopy.micInputGain, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetSlider("sl-voice-gate", "val-voice-gate", _workingCopy.voiceNoiseGate, v => $"{v:0.000}");
            UpdateVoiceGateMarker(_workingCopy.voiceNoiseGate);
            SetToggle("tg-subtitles", _workingCopy.subtitlesEnabled);
            SetDropdownIndex("dd-sub-size", (int)_workingCopy.subtitleSize);

            SetToggle("tg-link-sens", _workingCopy.linkSensitivityXY);
            SetSlider("sl-sens-x", "val-sens-x", _workingCopy.mouseSensitivityX, v => $"{v:0.00}");
            SetSlider("sl-sens-y", "val-sens-y", _workingCopy.mouseSensitivityY, v => $"{v:0.00}");
            SetToggle("tg-invert-y", _workingCopy.invertY);
            SetDropdownIndex("dd-grip-mode", (int)_workingCopy.handleGripMode);
            SetDropdownIndex("dd-crouch-mode", (int)_workingCopy.crouchMode);
            SetDropdownIndex("dd-sprint-mode", (int)_workingCopy.sprintMode);
            SetSlider("sl-headbob", "val-headbob", _workingCopy.headBobShakeIntensity, v => $"{Mathf.RoundToInt(v * 100f)}%");
            SetDropdownIndex("dd-crosshair-style", (int)_workingCopy.crosshairStyle);
            SetSlider("sl-crosshair-opacity", "val-crosshair-opacity", _workingCopy.crosshairOpacity, v => $"{Mathf.RoundToInt(v * 100f)}%");

            SetToggle("tg-reduced-flash", _workingCopy.reducedFlashes);
            SetToggle("tg-high-contrast", _workingCopy.highContrastHud);
            SetToggle("tg-colorblind-symbols", _workingCopy.colorblindTapeSymbols);
            SetDropdownIndex("dd-language", (int)_workingCopy.language);
        }

        private void ApplyChanges()
        {
            if (_workingCopy == null) return;
            SettingsData prev = SettingsManager.Instance.Current.Clone();
            bool displayChanged =
                prev.resolutionWidth != _workingCopy.resolutionWidth ||
                prev.resolutionHeight != _workingCopy.resolutionHeight ||
                prev.refreshRateNumerator != _workingCopy.refreshRateNumerator ||
                prev.displayMode != _workingCopy.displayMode;

            if (displayChanged)
            {
                _snapshotBeforeDisplayChange = prev;
                SettingsManager.Instance.ApplyPreview(_workingCopy, applyDisplayModeAndRes: true);
                _revertModalActive = true;
                _revertTimerSec = 15.0f;
                _revertModal?.RemoveFromClassList("hidden");
                return;
            }

            SettingsManager.Instance.ApplyAndSave(_workingCopy, applyDisplayModeAndRes: false);
            _isDirty = false;
            UpdateDirtyBadge();
        }

        private void ConfirmDisplaySafetyChanges()
        {
            _revertModalActive = false;
            _revertModal?.AddToClassList("hidden");
            _snapshotBeforeDisplayChange = null;
            SettingsManager.Instance.ApplyAndSave(_workingCopy, applyDisplayModeAndRes: false);
            _isDirty = false;
            UpdateDirtyBadge();
        }

        private void RevertDisplaySafetyChanges()
        {
            _revertModalActive = false;
            _revertModal?.AddToClassList("hidden");
            if (_snapshotBeforeDisplayChange != null)
            {
                _workingCopy = _snapshotBeforeDisplayChange.Clone();
                SettingsManager.Instance.ApplyPreview(_workingCopy, applyDisplayModeAndRes: true);
                _snapshotBeforeDisplayChange = null;
                PopulateControlsFromWorkingCopy();
            }

            _isDirty = false;
            UpdateDirtyBadge();
        }

        private void RevertWorkingCopy()
        {
            _workingCopy = SettingsManager.Instance.Current.Clone();
            SettingsManager.Instance.ApplyPreview(_workingCopy, applyDisplayModeAndRes: false);
            PopulateControlsFromWorkingCopy();
            _isDirty = false;
            UpdateDirtyBadge();
        }

        private void ResetCurrentTab()
        {
            if (_workingCopy == null) return;
            _workingCopy.ResetTab(_activeTab);
            if (_activeTab == SettingsTab.Controls)
            {
                InputActionAsset asset = inputActionsAsset ?? SettingsManager.Instance.ActiveInputAsset;
                asset?.RemoveAllBindingOverrides();
                BuildRebindRows();
            }

            PopulateControlsFromWorkingCopy();
            SettingsManager.Instance.ApplyPreview(_workingCopy, applyDisplayModeAndRes: false);
            MarkDirty();
        }

        private void SwitchTab(SettingsTab tab)
        {
            _activeTab = tab;
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                bool active = i == (int)tab;
                if (_tabButtons[i] != null)
                {
                    if (active) _tabButtons[i].AddToClassList("tab-btn-active");
                    else _tabButtons[i].RemoveFromClassList("tab-btn-active");
                }

                if (_tabPages[i] != null)
                {
                    if (active) _tabPages[i].RemoveFromClassList("hidden");
                    else _tabPages[i].AddToClassList("hidden");
                }
            }
        }

        private void SetCustomPreset()
        {
            _workingCopy.qualityPreset = KlaxonQualityPreset.Custom;
            DropdownField dd = _root?.Q<DropdownField>("dd-preset");
            if (dd != null) dd.SetValueWithoutNotify("Custom");
            SettingsManager.Instance.ApplyPreview(_workingCopy);
        }

        private void UpdateVSyncDimState(bool vsyncOn)
        {
            VisualElement row = _root?.Q<VisualElement>("row-fps-limit");
            Label note = _root?.Q<Label>("note-vsync");
            if (row != null)
            {
                if (vsyncOn) row.AddToClassList("dimmed");
                else row.RemoveFromClassList("dimmed");
            }

            if (note != null)
            {
                if (vsyncOn) note.RemoveFromClassList("hidden");
                else note.AddToClassList("hidden");
            }
        }

        private void PopulateVoiceDevices()
        {
            _micDevices.Clear();
            _micDevices.Add("Default");
            string[] devs = Microphone.devices;
            if (devs != null)
            {
                for (int i = 0; i < devs.Length; i++)
                {
                    if (!string.IsNullOrEmpty(devs[i]) && !_micDevices.Contains(devs[i]))
                    {
                        _micDevices.Add(devs[i]);
                    }
                }
            }

            DropdownField ddDev = _root?.Q<DropdownField>("dd-voice-device");
            if (ddDev != null) ddDev.choices = new List<string>(_micDevices);
        }

        private void BeginPttRebind()
        {
            CancelActiveRebind();
            _listeningPttKey = true;
            if (_btnVoicePtt != null)
            {
                _btnVoicePtt.text = "PRESS KEY (ESC)...";
                _btnVoicePtt.AddToClassList("rebind-btn-listening");
            }
        }

        private void PollPttRebindKey()
        {
            Mouse m = Mouse.current;
            if (m != null)
            {
                if (m.backButton.wasPressedThisFrame) { FinishPttRebind("mouse4"); return; }
                if (m.forwardButton.wasPressedThisFrame) { FinishPttRebind("mouse5"); return; }
                if (m.middleButton.wasPressedThisFrame) { FinishPttRebind("mouse3"); return; }
            }

            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame)
            {
                _listeningPttKey = false;
                if (_btnVoicePtt != null)
                {
                    _btnVoicePtt.RemoveFromClassList("rebind-btn-listening");
                    _btnVoicePtt.text = FishNetProximityVoiceSystem.FormatPttDisplay(_workingCopy?.voicePttKey);
                }
                return;
            }

            foreach (var keyCtrl in kb.allKeys)
            {
                if (keyCtrl != null && keyCtrl.wasPressedThisFrame && keyCtrl.keyCode != Key.None)
                {
                    FinishPttRebind(keyCtrl.keyCode.ToString().ToLowerInvariant());
                    return;
                }
            }
        }

        private void FinishPttRebind(string keyName)
        {
            _listeningPttKey = false;
            if (_workingCopy != null) _workingCopy.voicePttKey = keyName;
            if (_btnVoicePtt != null)
            {
                _btnVoicePtt.RemoveFromClassList("rebind-btn-listening");
                _btnVoicePtt.text = FishNetProximityVoiceSystem.FormatPttDisplay(keyName);
            }

            if (_voicePttWarning != null)
            {
                if (string.Equals(keyName, "v", StringComparison.OrdinalIgnoreCase))
                {
                    _voicePttWarning.text = "WARNING: [V] is used for Crew Rituals — recommend [T] or [Mouse4].";
                    _voicePttWarning.RemoveFromClassList("hidden");
                }
                else
                {
                    _voicePttWarning.AddToClassList("hidden");
                }
            }

            SettingsManager.Instance.ApplyPreview(_workingCopy);
            MarkDirty();
        }

        private void ToggleMicLoopbackTest()
        {
            var voice = FishNetProximityVoiceSystem.Instance;
            bool next = !voice.IsLoopbackEnabled;
            voice.SetLoopbackEnabled(next);
            UpdateTestMicButtonVisual(next);
        }

        private void UpdateTestMicButtonVisual(bool active)
        {
            if (_btnTestMic == null) return;
            _btnTestMic.text = active ? "STOP TEST" : "TEST MIC";
            if (active) _btnTestMic.AddToClassList("voice-test-btn-active");
            else _btnTestMic.RemoveFromClassList("voice-test-btn-active");
        }

        private void UpdatePttRowDimState(KlaxonVoiceMode mode)
        {
            VisualElement row = _root?.Q<VisualElement>("row-voice-ptt");
            if (row == null) return;
            if (mode == KlaxonVoiceMode.OpenMic) row.AddToClassList("dimmed");
            else row.RemoveFromClassList("dimmed");
        }

        private void UpdateVoiceGateMarker(float gateThreshold)
        {
            if (_voiceGateMarker == null) return;
            // Meter maps 0.0..0.75 RMS across 0..100% width for clear Whisper/Talk/Scream resolution
            float pct = Mathf.Clamp01(gateThreshold / 0.75f) * 100f;
            _voiceGateMarker.style.left = Length.Percent(pct);
        }

        private void UpdateVoiceLiveMeter()
        {
            if (_voiceMicStatus != null)
            {
                if (!FishNetProximityVoiceSystem.HasLocalMicrophone)
                {
                    _voiceMicStatus.text = "MIC: NO MIC DETECTED — voice capture disabled cleanly.";
                }
                else
                {
                    string dev = FishNetProximityVoiceSystem.ActiveMicDeviceName;
                    string state = FishNetProximityVoiceSystem.IsLocalTransmitting ? "TRANSMITTING" : "READY";
                    _voiceMicStatus.text = $"MIC: {state} ({dev}) — 16 kHz IMA ADPCM (8.1 KB/s active)";
                }
            }

            if (_voiceMeterFill == null) return;
            float rms = FishNetProximityVoiceSystem.LocalCurrentRms;
            float pct = Mathf.Clamp01(rms / 0.75f) * 100f;
            _voiceMeterFill.style.width = Length.Percent(pct);
            Color fillCol = rms >= VoiceConstants.ScreamMinRms
                ? new Color(1.0f, 0.24f, 0.18f, 1f)
                : rms >= VoiceConstants.YellMinRms
                    ? new Color(0.98f, 0.68f, 0.16f, 1f)
                    : new Color(0.24f, 0.88f, 0.38f, 1f);
            _voiceMeterFill.style.backgroundColor = fillCol;
        }

        private void MarkDirty()
        {
            _isDirty = true;
            UpdateDirtyBadge();
        }

        private void UpdateDirtyBadge()
        {
            if (_dirtyIndicator != null)
            {
                _dirtyIndicator.text = _isDirty ? "● UNSAVED CHANGES" : "SAVED";
            }
        }

        private void SetChoices(string name, params string[] choices)
        {
            DropdownField dd = _root?.Q<DropdownField>(name);
            if (dd != null) dd.choices = choices.ToList();
        }

        private void SetDropdownIndex(string name, int idx)
        {
            DropdownField dd = _root?.Q<DropdownField>(name);
            if (dd != null && dd.choices.Count > 0)
            {
                dd.index = Mathf.Clamp(idx, 0, dd.choices.Count - 1);
            }
        }

        private void SetToggle(string name, bool val)
        {
            Toggle tg = _root?.Q<Toggle>(name);
            tg?.SetValueWithoutNotify(val);
        }

        private void SetSlider(string sliderName, string valLabelName, float val, Func<float, string> fmt)
        {
            Slider sl = _root?.Q<Slider>(sliderName);
            sl?.SetValueWithoutNotify(val);
            SetLabel(valLabelName, fmt(val));
        }

        private void SetLabel(string name, string text)
        {
            Label l = _root?.Q<Label>(name);
            if (l != null) l.text = text;
        }

        private void WireDropdownIndex(string name, Action<int> onChanged)
        {
            DropdownField dd = _root?.Q<DropdownField>(name);
            dd?.RegisterValueChangedCallback(evt =>
            {
                if (_workingCopy == null) return;
                onChanged(dd.index);
                MarkDirty();
            });
        }

        private void WireToggle(string name, Action<bool> onChanged)
        {
            Toggle tg = _root?.Q<Toggle>(name);
            tg?.RegisterValueChangedCallback(evt =>
            {
                if (_workingCopy == null) return;
                onChanged(evt.newValue);
                MarkDirty();
            });
        }

        private void WireSlider(string name, string labelName, Action<float> onChanged, Func<float, string> fmt)
        {
            Slider sl = _root?.Q<Slider>(name);
            sl?.RegisterValueChangedCallback(evt =>
            {
                if (_workingCopy == null) return;
                onChanged(evt.newValue);
                SetLabel(labelName, fmt(evt.newValue));
                MarkDirty();
            });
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
    }
}
