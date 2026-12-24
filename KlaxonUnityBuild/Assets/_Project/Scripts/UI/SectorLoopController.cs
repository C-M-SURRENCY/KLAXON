using System;
using System.Collections.Generic;
using System.Text;
using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Items;
using Klaxon.Player;
using UnityEngine;

namespace Klaxon.UI
{
    public enum SectorPhase
    {
        EntryHaul,
        ContainmentArmed,
        Act3Evacuation,
        Won,
        LostDeath,
        LostDetonation
    }

    /// <summary>
    /// End-to-end Sector 1 playable loop controller:
    /// 1. ENTRY HAUL: Truck ramp -> Blast Door -> haul BombDolly to Act2_BombCradleZone.
    /// 2. CONTAINMENT LOCK: Smoothly clamps bomb in cradle, flips cradle lamp green, arms 2 Coolant Breakers + 3 Stabilizer Rods.
    /// 3. ACT 3 KLAXON EVAC: All 5 stations completed -> EmergencyKlaxonSystem.SetAct3Evacuation(true) + 60s countdown.
    /// 4. EXTRACTION: Player enters Soviet truck tailgate bed zone -> Victory Debrief &amp; Payout breakdown.
    /// 5. LOSS: Bomb detonation (handled with DetonationSequenceController) OR player killed -> Run Lost Debrief.
    /// Owns master ResetSectorState() so Play Again / Retry resets doors, grate, containers, stations, player HP, and loop cleanly.
    /// </summary>
    public sealed class SectorLoopController : MonoBehaviour
    {
        [Header("Loop References")]
        [SerializeField] private BombDollyController bombDolly;
        [SerializeField] private GreyboxPlayerController playerController;
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private ContainmentCradleZone cradleZone;
        [SerializeField] private ContainmentStationInteractable[] stations;
        [SerializeField] private EmergencyKlaxonSystem emergencyKlaxon;
        [SerializeField] private DetonationSequenceController detonationController;
        [SerializeField] private PauseAndSummaryController pauseAndSummary;
        [SerializeField] private KlaxonHudController hudController;
        [SerializeField] private Renderer cradleStatusLamp;
        [SerializeField] private TextMesh wallStatusBoardText;
        [SerializeField] private Collider extractionTriggerBounds;

        [Header("Contract Tuning")]
        [SerializeField] private int baseContractPayRub = 350;
        [SerializeField] private float evacCountdownSec = 60f;

        private SectorPhase _phase = SectorPhase.EntryHaul;
        private float _sectorElapsedSec;
        private float _evacRemainingSec;
        private float _deathDelayTimer;
        private int _completedStations;
        private MaterialPropertyBlock _lampMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public SectorPhase Phase => _phase;
        public float EvacRemainingSec => _evacRemainingSec;
        public int CompletedStations => _completedStations;
        public int TotalStations => stations != null ? stations.Length : 0;

        private void Awake()
        {
            _lampMpb = new MaterialPropertyBlock();
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
            if (cradleZone != null) cradleZone.OnBombEnteredCradle += HandleBombLockedInCradle;
            if (stations != null)
            {
                for (int i = 0; i < stations.Length; i++)
                {
                    if (stations[i] != null) stations[i].OnStationCompleted += HandleStationCompleted;
                }
            }

            if (playerController != null) playerController.OnPlayerDied += HandlePlayerDied;
            if (bombDolly != null) bombDolly.OnBombDetonated += HandleBombDetonated;
        }

        private void Start()
        {
            ResolveReferences();
            if (pauseAndSummary != null)
            {
                // Override retry handler so Play Again / Retry resets EVERY new system cleanly!
                pauseAndSummary.SetCustomRetryHandler(ResetFullSectorState);
            }

            ResetLocalVisuals();
        }

        public void RebindGeneratedContainment(
            ContainmentCradleZone newCradle,
            ContainmentStationInteractable[] newStations,
            Renderer newLamp,
            TextMesh newBoardText)
        {
            if (cradleZone != null) cradleZone.OnBombEnteredCradle -= HandleBombLockedInCradle;
            if (stations != null)
            {
                for (int i = 0; i < stations.Length; i++)
                {
                    if (stations[i] != null) stations[i].OnStationCompleted -= HandleStationCompleted;
                }
            }

            cradleZone = newCradle;
            stations = newStations;
            cradleStatusLamp = newLamp;
            wallStatusBoardText = newBoardText;

            if (isActiveAndEnabled)
            {
                if (cradleZone != null) cradleZone.OnBombEnteredCradle += HandleBombLockedInCradle;
                if (stations != null)
                {
                    for (int i = 0; i < stations.Length; i++)
                    {
                        if (stations[i] != null) stations[i].OnStationCompleted += HandleStationCompleted;
                    }
                }
            }

            ResetLocalVisuals();
        }

        private void OnDisable()
        {
            if (cradleZone != null) cradleZone.OnBombEnteredCradle -= HandleBombLockedInCradle;
            if (stations != null)
            {
                for (int i = 0; i < stations.Length; i++)
                {
                    if (stations[i] != null) stations[i].OnStationCompleted -= HandleStationCompleted;
                }
            }

            if (playerController != null) playerController.OnPlayerDied -= HandlePlayerDied;
            if (bombDolly != null) bombDolly.OnBombDetonated -= HandleBombDetonated;
        }

        public void SetReferences(
            BombDollyController dolly,
            GreyboxPlayerController player,
            ContainmentCradleZone cradle,
            ContainmentStationInteractable[] stationList,
            EmergencyKlaxonSystem emergency,
            DetonationSequenceController detCtrl,
            PauseAndSummaryController pauseUi,
            KlaxonHudController hud,
            Renderer lamp,
            TextMesh statusBoard,
            Collider truckExtractBox)
        {
            bombDolly = dolly;
            playerController = player;
            playerInventory = player != null ? player.GetComponent<PlayerInventory>() : null;
            cradleZone = cradle;
            stations = stationList;
            emergencyKlaxon = emergency;
            detonationController = detCtrl;
            pauseAndSummary = pauseUi;
            hudController = hud;
            cradleStatusLamp = lamp;
            wallStatusBoardText = statusBoard;
            extractionTriggerBounds = truckExtractBox;
        }

        private void ResolveReferences()
        {
            if (bombDolly == null) bombDolly = FindAnyObjectByType<BombDollyController>();
            if (playerController == null) playerController = FindAnyObjectByType<GreyboxPlayerController>();
            if (playerInventory == null && playerController != null) playerInventory = playerController.GetComponent<PlayerInventory>();
            if (cradleZone == null) cradleZone = FindAnyObjectByType<ContainmentCradleZone>();
            if (stations == null || stations.Length == 0) stations = FindObjectsByType<ContainmentStationInteractable>();
            if (emergencyKlaxon == null) emergencyKlaxon = FindAnyObjectByType<EmergencyKlaxonSystem>();
            if (detonationController == null) detonationController = FindAnyObjectByType<DetonationSequenceController>();
            if (pauseAndSummary == null) pauseAndSummary = FindAnyObjectByType<PauseAndSummaryController>();
            if (hudController == null) hudController = FindAnyObjectByType<KlaxonHudController>();
            if (hudController != null)
            {
                if (playerController != null) hudController.BindPlayer(playerController);
                if (bombDolly != null) hudController.BindBomb(bombDolly);
                if (playerInventory != null) hudController.BindInventory(playerInventory);
            }
        }

        private void HandleBombLockedInCradle(BombDollyController dolly)
        {
            if (_phase != SectorPhase.EntryHaul || dolly == null) return;

            if (playerController != null && playerController.IsHoldingHandle)
            {
                playerController.BeginReleaseAndClearBumper();
            }

            dolly.LockInCradle(cradleZone != null ? cradleZone.transform.position : dolly.transform.position);
            _phase = SectorPhase.ContainmentArmed;
            _completedStations = 0;

            SetCradleLamp(new Color(0.22f, 0.90f, 0.38f, 1f), 2.8f);
            if (stations != null)
            {
                for (int i = 0; i < stations.Length; i++)
                {
                    if (stations[i] != null) stations[i].SetArmed(true);
                }
            }

            UpdateWallBoard($"BOMB LOCKED\nENGAGE STATIONS: 0/{TotalStations}");
            Debug.Log("[KLAXON Loop] Bomb locked in Act2_BombCradleZone. Containment stations armed!");
        }

        private void HandleStationCompleted(ContainmentStationInteractable st)
        {
            if (_phase != SectorPhase.ContainmentArmed) return;
            _completedStations++;
            int total = TotalStations;

            if (_completedStations >= total && total > 0)
            {
                BeginAct3Evacuation();
            }
            else
            {
                UpdateWallBoard($"BOMB LOCKED\nENGAGE STATIONS: {_completedStations}/{total}");
            }
        }

        public void BeginAct3Evacuation()
        {
            if (_phase == SectorPhase.Act3Evacuation || _phase == SectorPhase.Won) return;
            _phase = SectorPhase.Act3Evacuation;
            _evacRemainingSec = evacCountdownSec;
            emergencyKlaxon?.SetAct3Evacuation(true);
            UpdateWallBoard($"EVACUATE NOW\nTRUCK BED — {_evacRemainingSec:0}s");
            Debug.Log("[KLAXON Loop] All containment stations engaged! ACT 3 KLAXON EVACUATION STARTED!");
        }

        private void HandlePlayerDied()
        {
            if (_phase == SectorPhase.Won || _phase == SectorPhase.LostDeath || _phase == SectorPhase.LostDetonation) return;
            _phase = SectorPhase.LostDeath;
            _deathDelayTimer = 1.4f;
        }

        private void HandleBombDetonated()
        {
            if (_phase == SectorPhase.Won) return;
            _phase = SectorPhase.LostDetonation;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (hudController != null)
            {
                if (playerController != null) hudController.SetDamageFlash(playerController.DamageFlash01);
                hudController.SetEvacCountdown(_phase == SectorPhase.Act3Evacuation, _evacRemainingSec);
            }

            if (_phase == SectorPhase.EntryHaul || _phase == SectorPhase.ContainmentArmed || _phase == SectorPhase.Act3Evacuation)
            {
                _sectorElapsedSec += dt;
                // PowerDips modifier: occasional eerie flicker/dip on random active hallway bulbs!
                if (ContractCycleState.ActiveModifier == ContractModifier.PowerDips && !EmergencyKlaxonSystem.IsEmergencyActive)
                {
                    _powerDipTimer -= dt;
                    if (_powerDipTimer <= 0f)
                    {
                        _powerDipTimer = UnityEngine.Random.Range(7.5f, 14.0f);
                        var fixtures = BunkerLightFixture.ActiveRegistry;
                        if (fixtures.Count > 0)
                        {
                            BunkerLightFixture pick = fixtures[UnityEngine.Random.Range(0, fixtures.Count)];
                            if (pick != null && !pick.IsKickLight) pick.TriggerMonsterDisruption();
                        }
                    }
                }
            }

            if (_phase == SectorPhase.Act3Evacuation)
            {
                _evacRemainingSec = Mathf.Max(0f, _evacRemainingSec - dt);
                UpdateWallBoard($"EVACUATE NOW\nTRUCK BED — {Mathf.CeilToInt(_evacRemainingSec)}s");

                if (CheckPlayerInExtractionZone())
                {
                    TriggerVictoryDebrief();
                    return;
                }

                if (_evacRemainingSec <= 0f)
                {
                    // Seal expired -> force runaway/detonation!
                    _phase = SectorPhase.LostDetonation;
                    if (bombDolly != null) bombDolly.ForceImmediateDetonation("EVACUATION WINDOW EXPIRED");
                }
            }
            else if (_phase == SectorPhase.LostDeath)
            {
                _deathDelayTimer -= Time.unscaledDeltaTime;
                if (_deathDelayTimer <= 0f && pauseAndSummary != null)
                {
                    ShowFailedRunSummary(bombDetonated: false, crewLost: true, causeLabel: "GEIGER HUNTER CONTACT");
                    _deathDelayTimer = 999f;
                }
            }
        }

        private int SumCarriedLootValue()
        {
            int lost = 0;
            if (playerInventory != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    WorldItemPickup item = playerInventory.GetSlot(i);
                    if (item != null && !item.IsShattered && item.ValueRub > 0) lost += item.ValueRub;
                }
            }

            return lost;
        }

        public void NotifyExternalRunFailure(bool bombDetonated, bool crewLost, string causeLabel)
        {
            ShowFailedRunSummary(bombDetonated, crewLost, causeLabel);
        }

        private void ShowFailedRunSummary(bool bombDetonated, bool crewLost, string causeLabel)
        {
            if (_contractOutcomeRecorded) return;
            _contractOutcomeRecorded = true;

            int lostLoot = SumCarriedLootValue();
            ContractOutcome outcome = ContractCycleState.RecordRunFailed(bombDetonated, crewLost, lostLoot);

            if (outcome == ContractOutcome.QuotaMissed)
            {
                int shortBy = Mathf.Max(0, ContractCycleState.QuotaTarget - ContractCycleState.QuotaEarned);
                string body =
                    $"QUOTA SHORT BY: {shortBy} ₽ ({ContractCycleState.QuotaEarned} / {ContractCycleState.QuotaTarget} ₽)\n" +
                    $"BOMBS DETONATED: {ContractCycleState.TotalBombsDetonated}  |  CREW LOST: {ContractCycleState.TotalCrewLost}\n" +
                    $"LOOT DESTROYED: {ContractCycleState.TotalLootDestroyedValue} ₽\n" +
                    $"CAUSE: {causeLabel}";
                pauseAndSummary?.ShowSummary(
                    "CONTRACT TERMINATED",
                    body,
                    isDetonation: true,
                    primaryBtnLabel: "NEW CONTRACT",
                    stampText: "QUOTA MISSED",
                    primaryActionOverride: () =>
                    {
                        ContractCycleState.StartNewContract();
                        ReturnToLobbySynced();
                    },
                    playMissedSting: true);
            }
            else if (outcome == ContractOutcome.CycleCleared)
            {
                pauseAndSummary?.ShowSummary(
                    $"CYCLE {ContractCycleState.CurrentCycle - 1:00} CLEARED",
                    $"QUOTA MET DESPITE CASUALTIES.\nSURPLUS BONUS: +{ContractCycleState.LastSurplusBonus} ₽\nNEXT QUOTA: {ContractCycleState.QuotaTarget} ₽",
                    isDetonation: false,
                    primaryBtnLabel: "RETURN TO LOBBY",
                    stampText: "APPROVED",
                    primaryActionOverride: ReturnToLobbySynced);
            }
            else
            {
                string title = bombDetonated ? "SIGNAL LOST // OBJECT LOST" : "OPERATOR KILLED — RUN FAILED";
                string stamp = bombDetonated ? "MISSION FAILED" : "FAILED";
                string body =
                    $"CAUSE: {causeLabel}\n" +
                    $"RUN PAYOUT: 0 ₽  |  LOOT LOST: {lostLoot} ₽\n" +
                    $"QUOTA: {ContractCycleState.QuotaEarned} / {ContractCycleState.QuotaTarget} ₽\n" +
                    $"NEXT: RUN {ContractCycleState.RunInCycle}/3  ({ContractCycleState.FormatRunsRemainingLabel()})";
                pauseAndSummary?.ShowSummary(
                    title,
                    body,
                    isDetonation: true,
                    primaryBtnLabel: "RETURN TO LOBBY",
                    stampText: stamp,
                    primaryActionOverride: ReturnToLobbySynced);
            }
        }

        private static void ReturnToLobbySynced()
        {
            Klaxon.Acoustics.KlaxonAudioMixerHook.ResetDreadSilenceDuckImmediate();
            if (Klaxon.Networking.KlaxonNetworkBootstrap.Instance != null && Klaxon.Networking.KlaxonNetworkBootstrap.Instance.IsServerRunning)
            {
                Klaxon.Networking.KlaxonNetworkBootstrap.Instance.LoadGlobalScene("StagingLobby");
            }
            else
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene("StagingLobby");
            }
        }

        private bool CheckPlayerInExtractionZone()
        {
            if (extractionTriggerBounds == null || playerController == null) return false;
            return extractionTriggerBounds.bounds.Contains(playerController.transform.position + Vector3.up * 0.6f);
        }

        private void TriggerVictoryDebrief()
        {
            _phase = SectorPhase.Won;
            hudController?.SetEvacCountdown(false, 0f);
            emergencyKlaxon?.ResetEmergency();

            if (playerController != null)
            {
                playerController.SetExternalMovementLock(true);
            }

            int lootTotal = 0;
            var lootLines = new List<string>();
            var extractedKinds = new List<WorldItemKind>();
            var counted = new HashSet<WorldItemPickup>();

            // Count loot carried by player OR physically stowed/placed inside the truck extraction zone (skipping shattered vials!).
            if (playerInventory != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    WorldItemPickup item = playerInventory.GetSlot(i);
                    if (item != null && !item.IsShattered && item.ValueRub > 0 && counted.Add(item))
                    {
                        lootTotal += item.ValueRub;
                        extractedKinds.Add(item.Kind);
                        lootLines.Add($"  + {item.DisplayName}: {item.ValueRub}₽");
                    }
                }
            }

            WorldItemPickup[] allPickups = FindObjectsByType<WorldItemPickup>(FindObjectsInactive.Exclude);
            TruckCargoCrate[] allCrates = FindObjectsByType<TruckCargoCrate>(FindObjectsInactive.Exclude);
            for (int i = 0; i < allPickups.Length; i++)
            {
                WorldItemPickup p = allPickups[i];
                if (p == null || p.IsShattered || p.ValueRub <= 0 || !counted.Add(p)) continue;
                bool inTruck = extractionTriggerBounds != null && extractionTriggerBounds.bounds.Contains(p.transform.position);
                bool inSideCrate = p.GetComponentInParent<TruckCargoCrate>() != null;
                if (!inSideCrate)
                {
                    for (int c = 0; c < allCrates.Length; c++)
                    {
                        if (allCrates[c] != null && allCrates[c].ContainsItem(p))
                        {
                            inSideCrate = true;
                            break;
                        }
                    }
                }
                if (inTruck || inSideCrate)
                {
                    lootTotal += p.ValueRub;
                    extractedKinds.Add(p.Kind);
                    lootLines.Add($"  + {p.DisplayName} (Stowed): {p.ValueRub}₽");
                }
            }

            float integrityHp = bombDolly != null ? bombDolly.IntegrityHp : 100f;
            float peakHeat = bombDolly != null ? bombDolly.HeatPct : 0f;
            int prevCycle = ContractCycleState.CurrentCycle;
            int prevRun = ContractCycleState.RunInCycle;
            float lootMult = ContractCycleState.ComputeLootMultiplierForRun(prevRun);

            ContractOutcome outcome = ContractOutcome.RunExtracted;
            int earnedThisRun = baseContractPayRub + Mathf.RoundToInt(lootTotal * lootMult);
            int surplusBonus = 0;
            if (!_contractOutcomeRecorded)
            {
                _contractOutcomeRecorded = true;
                outcome = ContractCycleState.RecordRunExtracted(baseContractPayRub, lootTotal, out earnedThisRun, out surplusBonus);
            }

            var sb = new StringBuilder();
            sb.AppendLine($"BASE SEAL PAY (RUN {prevRun}/3): {baseContractPayRub}₽");
            if (lootLines.Count > 0)
            {
                sb.AppendLine($"EXTRACTED LOOT ({lootMult:0.00}x):");
                for (int i = 0; i < lootLines.Count; i++) sb.AppendLine(lootLines[i]);
            }
            else
            {
                sb.AppendLine("EXTRACTED LOOT: NONE (0₽)");
            }

            sb.AppendLine($"TOTAL RUN PAY: +{earnedThisRun}₽  |  INTEGRITY: {integrityHp:0}%  |  HEAT: {peakHeat:0.0}%");
            if (outcome == ContractOutcome.CycleCleared)
            {
                sb.AppendLine($"SURPLUS BONUS TO WALLET: +{surplusBonus}₽");
                sb.AppendLine($"NEXT CYCLE {ContractCycleState.CurrentCycle:00} QUOTA: {ContractCycleState.QuotaTarget}₽");
                pauseAndSummary?.ShowSummary(
                    $"CYCLE {prevCycle:00} CLEARED",
                    sb.ToString(),
                    isDetonation: false,
                    primaryBtnLabel: "GARAGE",
                    stampText: "APPROVED",
                    primaryActionOverride: ReturnToLobbySynced,
                    extractedKinds: extractedKinds);
            }
            else if (outcome == ContractOutcome.QuotaMissed)
            {
                int shortBy = Mathf.Max(0, ContractCycleState.QuotaTarget - ContractCycleState.QuotaEarned);
                sb.AppendLine($"QUOTA SHORT BY: {shortBy}₽  |  BOMBS LOST: {ContractCycleState.TotalBombsDetonated}");
                sb.AppendLine($"CREW LOST: {ContractCycleState.TotalCrewLost}  |  LOOT DESTROYED: {ContractCycleState.TotalLootDestroyedValue}₽");
                pauseAndSummary?.ShowSummary(
                    "CONTRACT TERMINATED",
                    sb.ToString(),
                    isDetonation: true,
                    primaryBtnLabel: "NEW CONTRACT",
                    stampText: "QUOTA MISSED",
                    primaryActionOverride: () =>
                    {
                        ContractCycleState.StartNewContract();
                        ReturnToLobbySynced();
                    },
                    playMissedSting: true,
                    extractedKinds: extractedKinds);
            }
            else
            {
                sb.AppendLine($"QUOTA PROGRESS: {ContractCycleState.QuotaEarned} / {ContractCycleState.QuotaTarget}₽");
                sb.AppendLine($"NEXT: RUN {ContractCycleState.RunInCycle}/3 [{ContractCycleState.FormatModifierLabel(ContractCycleState.ActiveModifier)}]");
                pauseAndSummary?.ShowSummary(
                    $"RUN {prevRun}/3 EXTRACTED",
                    sb.ToString(),
                    isDetonation: false,
                    primaryBtnLabel: "GARAGE",
                    primaryActionOverride: ReturnToLobbySynced,
                    extractedKinds: extractedKinds);
            }
        }

        public void ResetFullSectorState()
        {
            detonationController?.ResetSectorState();

            var manualDoors = FindObjectsByType<ManualDoorLeaf>();
            for (int i = 0; i < manualDoors.Length; i++) manualDoors[i]?.ResetClosed();

            var grates = FindObjectsByType<BreakableVentGrate>();
            for (int i = 0; i < grates.Length; i++) grates[i]?.ResetGrate();

            var containers = FindObjectsByType<LootContainer>();
            for (int i = 0; i < containers.Length; i++) containers[i]?.ResetContainer();

            if (cradleZone != null) cradleZone.ResetCradle();
            if (stations != null)
            {
                for (int i = 0; i < stations.Length; i++) stations[i]?.ResetStation();
            }

            ResetLocalVisuals();
            hudController?.SetEvacCountdown(false, 0f);
            hudController?.SetDamageFlash(0f);
        }

        private bool _contractOutcomeRecorded;
        private float _powerDipTimer = 8.0f;

        private void ResetLocalVisuals()
        {
            _phase = SectorPhase.EntryHaul;
            _sectorElapsedSec = 0f;
            evacCountdownSec = ContractCycleState.ComputeEvacSecondsForRun(ContractCycleState.RunInCycle);
            baseContractPayRub = ContractCycleState.ComputeBaseSealPayout(ContractCycleState.RunInCycle);
            _evacRemainingSec = evacCountdownSec;
            _completedStations = 0;
            _deathDelayTimer = 0f;
            _contractOutcomeRecorded = false;
            _powerDipTimer = 8.5f;

            // Apply LooseCasing modifier (+20% passive heat climb)
            if (bombDolly != null)
            {
                float mult = ContractCycleState.ActiveModifier == ContractModifier.LooseCasing ? 1.20f : 1.0f;
                bombDolly.ApplyHeatRateModifier(mult, 9999f);
            }

            SetCradleLamp(new Color(0.92f, 0.56f, 0.14f, 1f), 1.4f);
            UpdateWallBoard($"RUN {ContractCycleState.RunInCycle}/3 — DELIVER PAYLOAD\nQUOTA: {ContractCycleState.QuotaEarned}/{ContractCycleState.QuotaTarget}₽");
        }

        private void SetCradleLamp(Color c, float intensity)
        {
            if (cradleStatusLamp == null) return;
            if (_lampMpb == null) _lampMpb = new MaterialPropertyBlock();
            cradleStatusLamp.GetPropertyBlock(_lampMpb);
            _lampMpb.SetColor(BaseColorId, c);
            _lampMpb.SetColor(EmissionColorId, c * intensity);
            cradleStatusLamp.SetPropertyBlock(_lampMpb);
        }

        private void UpdateWallBoard(string text)
        {
            if (wallStatusBoardText != null) wallStatusBoardText.text = text;
        }
    }
}
