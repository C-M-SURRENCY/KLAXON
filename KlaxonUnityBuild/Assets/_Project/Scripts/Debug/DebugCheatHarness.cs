#if DEBUG_CHEATS || UNITY_EDITOR
using Klaxon.Acoustics;
using Klaxon.BombDolly;
using Klaxon.Input;
using Klaxon.Items;
using Klaxon.Player;
using Klaxon.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Klaxon.DebugTools
{
    /// <summary>
    /// Solo Phase 1 test harness & HUD bridge compiled ONLY under DEBUG_CHEATS || UNITY_EDITOR.
    /// F1: Toggle UI Toolkit debug panel (unlocks cursor for clicking buttons)
    /// F2: Cycle 0–3 simulated teammate spring handles
    /// F3: Cycle bomb heat (0, 40, 75, 98)
    /// F4: (Reserved for live Cel-Dither / Outline A/B toggle)
    /// F5: Trigger Drop impulse (+15% heat, -25 HP, detach all, ACT_DOLLY_DROP)
    /// F7: Trigger WallScrape impulse (+8% heat, -12 HP, ACT_DOLLY_WALL_SCRAPE)
    /// </summary>
    public sealed class DebugCheatHarness : MonoBehaviour
    {
        private static readonly float[] HeatPresets = { 0f, 40f, 75f, 98f };

        [Header("References")]
        [SerializeField] private UIDocument debugDocument;
        [SerializeField] private KlaxonHudController hudController;
        [SerializeField] private GreyboxPlayerController playerController;
        [SerializeField] private KlaxonInputReader inputReader;
        [SerializeField] private BombDollyController bombDolly;
        [SerializeField] private SimulatedHandAnchor simulatedHands;
        [SerializeField] private CanteenItem canteen;

        private VisualElement _panel;
        private Label _summaryLabel;
        private bool _panelOpen;
        private int _heatPresetIndex;

        public void SetReferences(
            UIDocument debugDoc,
            KlaxonHudController hud,
            GreyboxPlayerController player,
            KlaxonInputReader reader,
            BombDollyController dolly,
            SimulatedHandAnchor simHands,
            CanteenItem canteenItem)
        {
            debugDocument = debugDoc;
            hudController = hud;
            playerController = player;
            inputReader = reader;
            bombDolly = dolly;
            simulatedHands = simHands;
            canteen = canteenItem;
            BindUi();
        }

        private void OnEnable()
        {
            AcousticBus.OnEventEmitted += HandleAcousticEvent;
            BindUi();
        }

        private void OnDisable()
        {
            AcousticBus.OnEventEmitted -= HandleAcousticEvent;
        }

        private void Start()
        {
            BindUi();
            if (hudController != null)
            {
                hudController.BindBomb(bombDolly);
                hudController.BindCanteen(canteen);
                if (playerController != null) hudController.BindInventory(playerController.Inventory);
            }

            RefreshSummary();
        }

        private void Update()
        {
            // Keep HUD prompt, gripState & hold progress synchronized without violating .asmdef DAG.
            if (hudController != null && playerController != null)
            {
                hudController.SetPrompt(playerController.CurrentPrompt, playerController.HoldProgressNormalized);
                hudController.SetGripStateLabel(playerController.GripState.ToString().ToUpperInvariant());
            }

            if (inputReader == null)
            {
                return;
            }

            if (inputReader.DebugTogglePressedThisFrame)
            {
                TogglePanel();
            }

            if (inputReader.DebugSimHandlesPressedThisFrame)
            {
                simulatedHands?.CycleSimulatedHandCount();
                RefreshSummary();
            }

            // F3 toggles ALL dev telemetry & physics stats (strictly hidden during normal play!).
            if (inputReader.DebugCycleHeatPressedThisFrame)
            {
                hudController?.TogglePhysicsDebug();
            }

            if (inputReader.DebugScrapePressedThisFrame && bombDolly != null)
            {
                bombDolly.TriggerWallScrape(1.4f, bombDolly.transform.position + bombDolly.transform.right * 0.55f);
                RefreshSummary();
            }

            if (inputReader.DebugDropPressedThisFrame && bombDolly != null)
            {
                bombDolly.TriggerDrop(bombDolly.transform.position);
                RefreshSummary();
            }

            // F6 cycles bomb heat preset for testing runaway/gauges.
            if (inputReader.DebugPhysicsPressedThisFrame)
            {
                _heatPresetIndex = (_heatPresetIndex + 1) % HeatPresets.Length;
                bombDolly?.SetDebugHeat(HeatPresets[_heatPresetIndex]);
                RefreshSummary();
            }

            RefreshSummary();
        }

        private void TogglePanel()
        {
            _panelOpen = !_panelOpen;
            if (_panel != null)
            {
                if (_panelOpen)
                {
                    _panel.RemoveFromClassList("hidden");
                }
                else
                {
                    _panel.AddToClassList("hidden");
                }
            }

            if (playerController != null)
            {
                playerController.SetCursorUnlockedByUi(_panelOpen);
            }
        }

        private void BindUi()
        {
            if (debugDocument == null || debugDocument.rootVisualElement == null)
            {
                return;
            }

            VisualElement root = debugDocument.rootVisualElement;
            _panel = root.Q<VisualElement>("debug-panel");
            _summaryLabel = root.Q<Label>("debug-summary");

            BindButton(root, "btn-sim-0", () => SetSimHands(0));
            BindButton(root, "btn-sim-1", () => SetSimHands(1));
            BindButton(root, "btn-sim-2", () => SetSimHands(2));
            BindButton(root, "btn-sim-3", () => SetSimHands(3));

            BindButton(root, "btn-heat-0", () => SetHeat(0f));
            BindButton(root, "btn-heat-40", () => SetHeat(40f));
            BindButton(root, "btn-heat-75", () => SetHeat(75f));
            BindButton(root, "btn-heat-98", () => SetHeat(98f));

            BindButton(root, "btn-scrape", () =>
            {
                if (bombDolly != null)
                {
                    bombDolly.TriggerWallScrape(1.2f, bombDolly.transform.position + bombDolly.transform.right * 0.55f);
                }
            });

            BindButton(root, "btn-drop", () =>
            {
                if (bombDolly != null)
                {
                    bombDolly.TriggerDrop(bombDolly.transform.position);
                }
            });

            BindButton(root, "btn-pour", () => canteen?.UseOnBomb(bombDolly));
            BindButton(root, "btn-refill", () => canteen?.CompleteRefill());
            BindButton(root, "btn-wet", () =>
            {
                if (bombDolly != null)
                {
                    bombDolly.SetDebugWetSurface(!bombDolly.IsOnWetSurface);
                }
            });
            BindButton(root, "btn-reset", () =>
            {
                simulatedHands?.ReleaseAll();
                bombDolly?.ResetDolly();
            });
        }

        private static void BindButton(VisualElement root, string name, System.Action onClick)
        {
            Button btn = root.Q<Button>(name);
            if (btn != null)
            {
                btn.clicked -= onClick;
                btn.clicked += onClick;
            }
        }

        private void SetSimHands(int count)
        {
            simulatedHands?.SetSimulatedHandCount(count);
            RefreshSummary();
        }

        private void SetHeat(float value)
        {
            bombDolly?.SetDebugHeat(value);
            RefreshSummary();
        }

        private void RefreshSummary()
        {
            if (_summaryLabel == null)
            {
                return;
            }

            int simCount = simulatedHands != null ? simulatedHands.ActiveSimulatedCount : 0;
            int totalGrips = bombDolly != null ? bombDolly.ActiveGripCount : 0;
            _summaryLabel.text = $"Sim Hands: {simCount} | Total Grips: {totalGrips}/4 | F1 Closes Panel";
        }

        private void HandleAcousticEvent(AcousticEvent evt)
        {
            if (hudController == null)
            {
                return;
            }

            hudController.PushAcousticLine($"{evt.Id}  r={evt.BaseRadiusM:0.0}m  prio={evt.DecoyPriority}");
        }
    }
}
#endif
