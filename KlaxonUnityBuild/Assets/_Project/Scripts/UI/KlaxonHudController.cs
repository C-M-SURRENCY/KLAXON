using System.Collections.Generic;
using Klaxon.BombDolly;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Items;
using Klaxon.Player;
using Klaxon.Settings;
using Klaxon.Voice;
using UnityEngine;
using UnityEngine.UIElements;

namespace Klaxon.UI
{
    /// <summary>
    /// Minimalist, diegetic-first UI Toolkit HUD controller (zero uGUI).
    /// Normal play shows ONLY:
    /// - Subtle bottom 4-slot hand inventory bar (fades gently when empty/unused)
    /// - Minimal centered dot crosshair (respects SettingsManager)
    /// - Single-line contextual world-target prompt + thin hold bar
    /// - Ultra-subtle EOD helmet visor framing
    /// All telemetry, heat %, integrity HP, acoustic log, and physics debug stats are strictly
    /// hidden during normal play and gated behind the F3 dev toggle.
    /// </summary>
    public sealed class KlaxonHudController : MonoBehaviour
    {
        [SerializeField] private UIDocument hudDocument;
        [SerializeField] private GreyboxPlayerController boundPlayer;
        [SerializeField] private BombDollyController boundDolly;
        [SerializeField] private CanteenItem boundCanteen;
        [SerializeField] private PlayerInventory boundInventory;

        private float _nextAutoBindTime;
        private bool _hasExternalPromptThisFrame;
        private bool _hasInteractableTarget;
        private string _displayedPrompt = string.Empty;
        private float _promptHoldGraceTimer;
        private float _smoothedHoldFill;
        private float _reticleBoost01;

        private VisualElement _root;
        private VisualElement _devDebugGroup;
        private bool _devStatsVisible;

        private Label _heatValue;
        private VisualElement _heatBarFill;
        private Label _integrityValue;
        private VisualElement _integrityBarFill;
        private Label _tierBadge;
        private Label _runawayTimer;

        private Label _dollyStateValue;
        private Label _gripsValue;
        private Label[] _handlePips = new Label[4];
        private Label _speedValue;
        private Label _tiltDropsValue;
        private Label _surfaceValue;

        private VisualElement _promptGroup;
        private Label _promptBanner;
        private VisualElement _refillBarTrack;
        private VisualElement _refillBarFill;
        private VisualElement _centerReticle;
        private VisualElement _visorSteamHaze;
        private VisualElement _damageFlash;
        private VisualElement _evacStrip;
        private Label _evacStripLabel;
        private VisualElement _barkGroup;
        private Label _barkLabel;
        private VisualElement _voiceHudPip;
        private VisualElement _voiceHudDot;
        private Label _voiceHudLabel;
        private Klaxon.Data.CharacterAppearanceApplier _localMirrorAvatar;
        private float _barkTimer;
        private float _steamHazeOpacity;
        private Label[] _acousticLines = new Label[4];

        // Minimal 4-slot bottom hand bar
        private VisualElement _hotbarRoot;
        private VisualElement[] _slotBoxes = new VisualElement[4];
        private VisualElement[] _slotIcons = new VisualElement[4];
        private Label[] _slotCodes = new Label[4];
        private WorldItemKind[] _lastSlotKinds = new WorldItemKind[4];

        // Dev stats
        private Label _dbgKinematic;
        private Label _dbgVelocity;
        private Label _dbgHands;
        private Label _dbgForce;
        private Label _dbgContacts;
        private Label _dbgStrain;
        private Label _dbgHeat;
        private string _currentGripStateLabel = "FREE";

        private readonly Queue<string> _acousticHistory = new Queue<string>(4);
        private string _currentPrompt = string.Empty;
        private float _currentHoldProgress;

        public bool DevStatsVisible => _devStatsVisible;

        private void Awake()
        {
            if (hudDocument == null) hudDocument = GetComponent<UIDocument>();
        }

        private void OnEnable() => QueryElements();

        public void BindPlayer(GreyboxPlayerController player) => boundPlayer = player;
        public void BindBomb(BombDollyController dolly) => boundDolly = dolly;
        public void BindCanteen(CanteenItem canteen) => boundCanteen = canteen;
        public void BindInventory(PlayerInventory inv) => boundInventory = inv;

        public void BindDocument(UIDocument doc)
        {
            hudDocument = doc;
            QueryElements();
        }

        public void SetPrompt(string promptText, float holdProgress01)
        {
            _currentPrompt = promptText ?? string.Empty;
            _currentHoldProgress = Mathf.Clamp01(holdProgress01);
            _hasExternalPromptThisFrame = true;
        }

        public void SetVisorSteamHaze(float haze01)
        {
            _steamHazeOpacity = Mathf.Clamp01(haze01);
            if (_visorSteamHaze != null)
            {
                _visorSteamHaze.style.opacity = _steamHazeOpacity;
            }
        }

        public void SetDamageFlash(float flash01)
        {
            if (_damageFlash != null)
            {
                _damageFlash.style.opacity = Mathf.Clamp01(flash01);
            }
        }

        public void ShowBark(string text, float durationSec = 2.6f)
        {
            if (_barkGroup == null || _barkLabel == null) return;
            _barkLabel.text = text ?? string.Empty;
            _barkTimer = durationSec;
            if (!string.IsNullOrEmpty(text)) _barkGroup.RemoveFromClassList("hidden");
        }

        public void SetEvacCountdown(bool active, float remainingSec)
        {
            if (_evacStrip == null) return;
            if (active)
            {
                _evacStrip.RemoveFromClassList("hidden");
                if (_evacStripLabel != null)
                {
                    _evacStripLabel.text = $"EVACUATE TO TRUCK  //  {Mathf.Max(0f, remainingSec):0.0}s";
                }
            }
            else
            {
                _evacStrip.AddToClassList("hidden");
            }
        }

        public void SetGripStateLabel(string gripStateLabel)
        {
            _currentGripStateLabel = string.IsNullOrEmpty(gripStateLabel) ? "FREE" : gripStateLabel;
        }

        public void PushAcousticLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (_acousticHistory.Count >= 4) _acousticHistory.Dequeue();
            _acousticHistory.Enqueue(line);
        }

        public void TogglePhysicsDebug()
        {
            _devStatsVisible = !_devStatsVisible;
            if (_devDebugGroup != null)
            {
                if (_devStatsVisible) _devDebugGroup.RemoveFromClassList("hidden");
                else _devDebugGroup.AddToClassList("hidden");
            }
        }

        private void QueryElements()
        {
            if (hudDocument == null || hudDocument.rootVisualElement == null) return;
            _root = hudDocument.rootVisualElement;
            _devDebugGroup = _root.Q<VisualElement>("dev-debug-group");
            if (_devDebugGroup != null && !_devStatsVisible) _devDebugGroup.AddToClassList("hidden");

            _heatValue = _root.Q<Label>("heat-value");
            _heatBarFill = _root.Q<VisualElement>("heat-bar-fill");
            _integrityValue = _root.Q<Label>("integrity-value");
            _integrityBarFill = _root.Q<VisualElement>("integrity-bar-fill");
            _tierBadge = _root.Q<Label>("tier-badge");
            _runawayTimer = _root.Q<Label>("runaway-timer");

            _dollyStateValue = _root.Q<Label>("dolly-state-value");
            _gripsValue = _root.Q<Label>("grips-value");
            _handlePips = new[] { _root.Q<Label>("pip-fl"), _root.Q<Label>("pip-fr"), _root.Q<Label>("pip-rl"), _root.Q<Label>("pip-rr") };
            _speedValue = _root.Q<Label>("speed-value");
            _tiltDropsValue = _root.Q<Label>("tilt-drops-value");
            _surfaceValue = _root.Q<Label>("surface-value");

            _promptGroup = _root.Q<VisualElement>("prompt-group");
            _promptBanner = _root.Q<Label>("prompt-banner");
            _refillBarTrack = _root.Q<VisualElement>("refill-bar-track");
            _refillBarFill = _root.Q<VisualElement>("refill-bar-fill");
            _centerReticle = _root.Q<VisualElement>("center-reticle");
            _visorSteamHaze = _root.Q<VisualElement>("visor-steam-haze");
            _damageFlash = _root.Q<VisualElement>("damage-flash");
            _evacStrip = _root.Q<VisualElement>("evac-strip");
            _evacStripLabel = _root.Q<Label>("evac-strip-label");
            _barkGroup = _root.Q<VisualElement>("bark-group");
            _barkLabel = _root.Q<Label>("bark-label");
            _voiceHudPip = _root.Q<VisualElement>("voice-hud-pip");
            _voiceHudDot = _root.Q<VisualElement>("voice-hud-dot");
            _voiceHudLabel = _root.Q<Label>("voice-hud-label");
            _acousticLines = new[] { _root.Q<Label>("acoustic-0"), _root.Q<Label>("acoustic-1"), _root.Q<Label>("acoustic-2"), _root.Q<Label>("acoustic-3") };

            _hotbarRoot = _root.Q<VisualElement>("hotbar-root");
            for (int i = 0; i < 4; i++)
            {
                _slotBoxes[i] = _root.Q<VisualElement>($"slot-{i}");
                _slotIcons[i] = _root.Q<VisualElement>($"slot-icon-{i}");
                _slotCodes[i] = _root.Q<Label>($"slot-code-{i}");
                _lastSlotKinds[i] = (WorldItemKind)(-1);
            }

            _dbgKinematic = _root.Q<Label>("dbg-kinematic");
            _dbgVelocity = _root.Q<Label>("dbg-velocity");
            _dbgHands = _root.Q<Label>("dbg-hands");
            _dbgForce = _root.Q<Label>("dbg-force");
            _dbgContacts = _root.Q<Label>("dbg-contacts");
            _dbgStrain = _root.Q<Label>("dbg-strain");
            _dbgHeat = _root.Q<Label>("dbg-heat");
        }

        private void Update()
        {
            if (_root == null)
            {
                QueryElements();
                if (_root == null) return;
            }

            if ((boundPlayer == null || boundInventory == null) && Time.unscaledTime >= _nextAutoBindTime)
            {
                _nextAutoBindTime = Time.unscaledTime + 0.5f;
                if (boundPlayer == null) boundPlayer = FindAnyObjectByType<GreyboxPlayerController>();
                if (boundInventory == null && boundPlayer != null) boundInventory = boundPlayer.Inventory;
                if (boundDolly == null && boundPlayer != null) boundDolly = boundPlayer.BombDolly;
                if (boundDolly == null) boundDolly = FindAnyObjectByType<BombDollyController>();
            }

            // Guarantee prompts & grip state ALWAYS reach the HUD in BOTH Editor and standalone builds
            // (never rely solely on #if DEBUG_CHEATS DebugCheatHarness!).
            if (boundPlayer != null)
            {
                if (!_hasExternalPromptThisFrame)
                {
                    if (boundPlayer.IsPromptSuppressedByUi || boundPlayer.IsDead || boundPlayer.IsExternalMovementLocked)
                    {
                        _currentPrompt = string.Empty;
                        _currentHoldProgress = 0f;
                    }
                    else
                    {
                        _currentPrompt = boundPlayer.CurrentPrompt ?? string.Empty;
                        _currentHoldProgress = Mathf.Clamp01(boundPlayer.HoldProgressNormalized);
                    }
                }

                _hasInteractableTarget = boundPlayer.HasInteractableTarget && !string.IsNullOrEmpty(_currentPrompt);
                _currentGripStateLabel = boundPlayer.GripState.ToString().ToUpperInvariant();
            }
            else
            {
                _hasInteractableTarget = !string.IsNullOrEmpty(_currentPrompt);
            }
            _hasExternalPromptThisFrame = false;

            UpdateMinimalHotbar();
            UpdatePromptAndHoldBar();
            UpdateVoiceHudPip();
            ApplyHudSettingsVisuals();

            if (_barkTimer > 0f)
            {
                _barkTimer -= Time.unscaledDeltaTime;
                if (_barkTimer <= 0f) _barkGroup?.AddToClassList("hidden");
            }

            if (_devStatsVisible)
            {
                UpdateBombTelemetry();
                UpdateDollyStatus();
                UpdateAcousticLog();
                UpdatePhysicsDebug();
            }
        }

        private void UpdateVoiceHudPip()
        {
            bool tx = FishNetProximityVoiceSystem.IsLocalTransmitting;
            float rms = FishNetProximityVoiceSystem.LocalSmoothedRms;

            // Mirror chest mic LED + head talk bob on local player's mirror avatar inside StagingLobby!
            if (_localMirrorAvatar == null)
            {
                GameObject mir = GameObject.Find("LocalPlayerMirrorAvatar");
                if (mir != null) _localMirrorAvatar = mir.GetComponent<Klaxon.Data.CharacterAppearanceApplier>();
            }
            if (_localMirrorAvatar != null)
            {
                _localMirrorAvatar.SetRadioSpeaking(tx ? rms : 0f);
            }

            if (_voiceHudPip == null) return;
            if (!tx || rms < 0.015f)
            {
                _voiceHudPip.AddToClassList("hidden");
                return;
            }

            _voiceHudPip.RemoveFromClassList("hidden");
            Color c;
            string tag;
            if (rms >= VoiceConstants.ScreamMinRms)
            {
                c = new Color(1.0f, 0.24f, 0.18f, 1f);
                tag = "MIC !!";
            }
            else if (rms >= VoiceConstants.YellMinRms)
            {
                c = new Color(0.98f, 0.68f, 0.16f, 1f);
                tag = "MIC !";
            }
            else
            {
                c = new Color(0.24f, 0.88f, 0.38f, 1f);
                tag = "MIC";
            }

            if (_voiceHudDot != null) _voiceHudDot.style.backgroundColor = c;
            if (_voiceHudLabel != null)
            {
                _voiceHudLabel.text = tag;
                _voiceHudLabel.style.color = c;
            }
        }

        private void UpdateMinimalHotbar()
        {
            if (_hotbarRoot == null) return;
            if (boundInventory == null) boundInventory = FindAnyObjectByType<PlayerInventory>();

            bool empty = boundInventory == null || boundInventory.IsEmpty;
            float idleAge = boundInventory != null ? (Time.time - boundInventory.LastActivityTime) : 99f;
            float targetOpacity = empty
                ? (idleAge < 2.2f ? 0.58f : 0.24f)
                : (idleAge < 3.0f ? 0.92f : 0.62f);
            _hotbarRoot.style.opacity = Mathf.Lerp(_hotbarRoot.resolvedStyle.opacity, targetOpacity, Time.deltaTime * 6f);

            int active = boundInventory != null ? boundInventory.ActiveSlot : 0;
            for (int i = 0; i < 4; i++)
            {
                if (_slotBoxes[i] != null)
                {
                    if (i == active) _slotBoxes[i].AddToClassList("hotbar-slot-active");
                    else _slotBoxes[i].RemoveFromClassList("hotbar-slot-active");
                }

                WorldItemPickup item = boundInventory != null ? boundInventory.GetSlot(i) : null;
                WorldItemKind kind = item != null ? item.Kind : WorldItemKind.None;

                if (_slotIcons[i] != null && _lastSlotKinds[i] != kind)
                {
                    _lastSlotKinds[i] = kind;
                    Sprite icon = kind != WorldItemKind.None && ItemIconCatalogSO.Instance != null
                        ? ItemIconCatalogSO.Instance.GetIcon(kind)
                        : null;
                    _slotIcons[i].style.backgroundImage = icon != null ? new StyleBackground(icon) : StyleKeyword.None;
                    _slotIcons[i].style.display = icon != null ? DisplayStyle.Flex : DisplayStyle.None;
                }

                if (_slotCodes[i] != null)
                {
                    bool hasIcon = _slotIcons[i] != null && _slotIcons[i].style.display == DisplayStyle.Flex;
                    if (item == null) _slotCodes[i].text = string.Empty;
                    else if (item.Kind == WorldItemKind.Canteen) _slotCodes[i].text = item.Charges <= 0 ? "EMPTY" : string.Empty;
                    else if (item.Kind == WorldItemKind.NagantRevolver) _slotCodes[i].text = $"{item.Charges}";
                    else if (item.Kind == WorldItemKind.SovietFlashlight)
                    {
                        SovietFlashlightItem fl = item.GetComponent<SovietFlashlightItem>();
                        _slotCodes[i].text = fl != null ? $"{Mathf.RoundToInt(fl.Battery01 * 100f)}%" : "ON";
                    }
                    else if (item.ValueRub > 0) _slotCodes[i].text = $"{item.ValueRub}₽";
                    else _slotCodes[i].text = hasIcon ? string.Empty : item.SlotCode;
                }
            }
        }

        private void ApplyHudSettingsVisuals()
        {
            SettingsData sd = SettingsManager.Instance.Current;
            if (_centerReticle != null)
            {
                if (sd.crosshairStyle == KlaxonCrosshairStyle.Off)
                {
                    _centerReticle.AddToClassList("hidden");
                }
                else
                {
                    _centerReticle.RemoveFromClassList("hidden");
                    float targetBoost = _hasInteractableTarget ? 1f : 0f;
                    _reticleBoost01 = Mathf.MoveTowards(_reticleBoost01, targetBoost, Time.unscaledDeltaTime * 10f);
                    if (_hasInteractableTarget) _centerReticle.AddToClassList("center-reticle-active");
                    else _centerReticle.RemoveFromClassList("center-reticle-active");

                    float baseOpacity = Mathf.Clamp01(sd.crosshairOpacity);
                    _centerReticle.style.opacity = Mathf.Lerp(baseOpacity, Mathf.Max(baseOpacity, 0.96f), _reticleBoost01);
                    float baseSz = sd.crosshairStyle == KlaxonCrosshairStyle.Dot ? 4.5f : 8f;
                    float sz = baseSz + _reticleBoost01 * 3.5f;
                    _centerReticle.style.width = sz;
                    _centerReticle.style.height = sz;
                    _centerReticle.style.marginLeft = -sz * 0.5f;
                    _centerReticle.style.marginTop = -sz * 0.5f;
                }
            }
        }

        private void UpdatePromptAndHoldBar()
        {
            if (_promptGroup == null) return;

            bool suppressed = boundPlayer != null && (boundPlayer.IsPromptSuppressedByUi || boundPlayer.IsDead || boundPlayer.IsExternalMovementLocked);
            if (suppressed)
            {
                _displayedPrompt = string.Empty;
                _promptHoldGraceTimer = 0f;
            }
            else if (!string.IsNullOrEmpty(_currentPrompt))
            {
                _displayedPrompt = _currentPrompt;
                _promptHoldGraceTimer = 0.065f; // ~4 frames hysteresis kills micro raycast edge flicker
            }
            else if (_promptHoldGraceTimer > 0f)
            {
                _promptHoldGraceTimer -= Time.unscaledDeltaTime;
                if (_promptHoldGraceTimer <= 0f)
                {
                    _displayedPrompt = string.Empty;
                }
            }
            else
            {
                _displayedPrompt = string.Empty;
            }

            if (string.IsNullOrEmpty(_displayedPrompt))
            {
                _promptGroup.AddToClassList("hidden");
            }
            else
            {
                _promptGroup.RemoveFromClassList("hidden");
                string formatted = FormatPromptKeycaps(_displayedPrompt);
                if (_promptBanner != null && _promptBanner.text != formatted)
                {
                    _promptBanner.text = formatted;
                }
            }

            if (_refillBarTrack != null && _refillBarFill != null)
            {
                if (_currentHoldProgress > 0.005f && !string.IsNullOrEmpty(_displayedPrompt))
                {
                    _smoothedHoldFill = _currentHoldProgress < _smoothedHoldFill
                        ? _currentHoldProgress
                        : Mathf.Lerp(_smoothedHoldFill, _currentHoldProgress, Time.unscaledDeltaTime * 22f);
                    _refillBarTrack.RemoveFromClassList("hidden");
                    _refillBarFill.style.width = Length.Percent(Mathf.Clamp01(_smoothedHoldFill) * 100f);
                }
                else
                {
                    _smoothedHoldFill = 0f;
                    _refillBarTrack.AddToClassList("hidden");
                }
            }
        }

        private static string FormatPromptKeycaps(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            SettingsManager sm = SettingsManager.Instance;
            if (sm == null || sm.ActiveInputAsset == null) return raw;

            string s = raw;
            if (s.IndexOf("[E]", System.StringComparison.Ordinal) >= 0)
                s = s.Replace("[E]", $"[{sm.GetActionKeyLabel("Interact", "E")}]");
            if (s.IndexOf("[Hold E]", System.StringComparison.Ordinal) >= 0)
                s = s.Replace("[Hold E]", $"[Hold {sm.GetActionKeyLabel("Interact", "E")}]");
            if (s.IndexOf("[HOLD E]", System.StringComparison.Ordinal) >= 0)
                s = s.Replace("[HOLD E]", $"[Hold {sm.GetActionKeyLabel("Interact", "E")}]");
            if (s.IndexOf("[G]", System.StringComparison.Ordinal) >= 0)
                s = s.Replace("[G]", $"[{sm.GetActionKeyLabel("DropItem", "G")}]");
            if (s.IndexOf("[X]", System.StringComparison.Ordinal) >= 0)
                s = s.Replace("[X]", $"[{sm.GetActionKeyLabel("ThrowItem", "X")}]");
            if (s.IndexOf("[F]", System.StringComparison.Ordinal) >= 0)
                s = s.Replace("[F]", $"[{sm.GetActionKeyLabel("Flashlight", "F")}]");
            if (s.IndexOf("[Shift]", System.StringComparison.Ordinal) >= 0)
                s = s.Replace("[Shift]", $"[{sm.GetActionKeyLabel("Sprint", "Shift")}]");
            return s;
        }

        private void UpdatePhysicsDebug()
        {
            if (boundDolly == null) return;
            if (_dbgKinematic != null) _dbgKinematic.text = $"isKinematic: {boundDolly.IsKinematic}";
            if (_dbgVelocity != null)
            {
                Vector3 v = boundDolly.CurrentVelocity;
                _dbgVelocity.text = $"vel: ({v.x:0.00}, {v.y:0.00}, {v.z:0.00}) | {v.magnitude:0.00} m/s";
            }

            if (_dbgHands != null) _dbgHands.text = $"activeHands: {boundDolly.ActiveGripCount} / 4";
            if (_dbgForce != null) _dbgForce.text = $"maxForce: {boundDolly.LastMaxHandleForceN:0} N";
            if (_dbgContacts != null) _dbgContacts.text = $"contacts: {boundDolly.GroundContactCount} / 4";
            if (_dbgStrain != null) _dbgStrain.text = $"grip: {_currentGripStateLabel} | strain: {boundDolly.CurrentStrain01 * 100f:0}%";
            if (_dbgHeat != null) _dbgHeat.text = $"heat: {boundDolly.HeatPct:0.0}% | pitch: {boundDolly.WheelRattlePitch:0.00}x";
        }

        private void UpdateBombTelemetry()
        {
            if (boundDolly == null) return;
            if (_heatValue != null) _heatValue.text = $"{boundDolly.HeatPct:0.0}%";
            if (_heatBarFill != null) _heatBarFill.style.width = Length.Percent(Mathf.Clamp(boundDolly.HeatPct, 0f, 100f));
            if (_integrityValue != null) _integrityValue.text = $"{boundDolly.IntegrityHp:0} HP";
            if (_integrityBarFill != null) _integrityBarFill.style.width = Length.Percent(Mathf.Clamp(boundDolly.IntegrityHp, 0f, 100f));
            if (_tierBadge != null) _tierBadge.text = boundDolly.Tier.ToString().ToUpperInvariant();
            if (_runawayTimer != null)
            {
                if (boundDolly.State == DollyState.Runaway)
                {
                    _runawayTimer.RemoveFromClassList("hidden");
                    _runawayTimer.text = $"FUSE: {boundDolly.RunawayFuseRemainingSec:0.00}s";
                }
                else
                {
                    _runawayTimer.AddToClassList("hidden");
                }
            }
        }

        private void UpdateDollyStatus()
        {
            if (boundDolly == null) return;
            if (_dollyStateValue != null) _dollyStateValue.text = $"STATE: {boundDolly.State}";
            if (_gripsValue != null) _gripsValue.text = $"GRIPS: {boundDolly.ActiveGripCount}/4";
            if (_speedValue != null) _speedValue.text = $"SPEED: {boundDolly.CurrentSpeedMps:0.00} m/s";
            if (_tiltDropsValue != null) _tiltDropsValue.text = $"TILT: {boundDolly.CurrentTiltDeg:0.0}° | DROPS: {boundDolly.DropCount}";
            if (_surfaceValue != null) _surfaceValue.text = boundDolly.IsOnWetSurface ? "WET" : "DRY";

            DollyHandleAnchor[] handles = boundDolly.Handles;
            for (int i = 0; i < _handlePips.Length; i++)
            {
                Label pip = _handlePips[i];
                if (pip == null) continue;
                pip.RemoveFromClassList("grip-pip-player");
                pip.RemoveFromClassList("grip-pip-sim");
                if (handles != null && i < handles.Length && handles[i] != null && handles[i].IsOccupied)
                {
                    pip.AddToClassList(handles[i].IsSimulated ? "grip-pip-sim" : "grip-pip-player");
                }
            }
        }

        private void UpdateAcousticLog()
        {
            int idx = 0;
            foreach (string line in _acousticHistory)
            {
                if (idx < _acousticLines.Length && _acousticLines[idx] != null) _acousticLines[idx].text = line;
                idx++;
            }

            for (; idx < _acousticLines.Length; idx++)
            {
                if (_acousticLines[idx] != null) _acousticLines[idx].text = "—";
            }
        }
    }
}
