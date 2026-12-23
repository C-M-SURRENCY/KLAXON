using System;
using System.IO;
using UnityEngine;

namespace Klaxon.Core
{
    public enum ContractModifier : byte
    {
        None = 0,
        PowerDips = 1,
        ExtraLoot = 2,
        LooseCasing = 3
    }

    public enum ContractOutcome : byte
    {
        None = 0,
        RunExtracted = 1,
        RunFailed = 2,
        CycleCleared = 3,
        QuotaMissed = 4
    }

    /// <summary>
    /// Persistent 3-Run Quota Contract Cycle state saved atomically to klaxon_contract.json.
    /// Buying gear at the Quartermaster deducts from CrewWalletPersistence WITHOUT subtracting from QuotaEarned.
    /// </summary>
    public static class ContractCycleState
    {
        private const string FileName = "klaxon_contract.json";
        public const int RunsPerCycle = 3;

        [Serializable]
        private struct SaveDto
        {
            public int version;
            public int currentCycle;
            public int runInCycle;
            public int quotaTarget;
            public int quotaEarned;
            public int activeModifier;
            public int lastOutcome;
            public int bombsDetonated;
            public int crewLost;
            public int lootDestroyedValue;
            public int lastSurplusBonus;
            public string pendingQuartermasterBark;
            public int selectedDestination;
        }

        private static bool _loaded;
        private static SaveDto _data;

        public static event Action OnContractChanged;
        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static int CurrentCycle { get { EnsureLoaded(); return _data.currentCycle; } }
        public static int RunInCycle { get { EnsureLoaded(); return _data.runInCycle; } }
        public static int RunsRemaining { get { EnsureLoaded(); return Mathf.Clamp(RunsPerCycle - _data.runInCycle + 1, 0, RunsPerCycle); } }
        public static int QuotaTarget { get { EnsureLoaded(); return _data.quotaTarget; } }
        public static int QuotaEarned { get { EnsureLoaded(); return _data.quotaEarned; } }
        public static ContractModifier ActiveModifier { get { EnsureLoaded(); return (ContractModifier)_data.activeModifier; } }
        public static ContractOutcome LastOutcome { get { EnsureLoaded(); return (ContractOutcome)_data.lastOutcome; } }
        public static int TotalBombsDetonated { get { EnsureLoaded(); return _data.bombsDetonated; } }
        public static int TotalCrewLost { get { EnsureLoaded(); return _data.crewLost; } }
        public static int TotalLootDestroyedValue { get { EnsureLoaded(); return _data.lootDestroyedValue; } }
        public static int LastSurplusBonus { get { EnsureLoaded(); return _data.lastSurplusBonus; } }
        public static BunkerDestination SelectedDestination { get { EnsureLoaded(); return (BunkerDestination)Mathf.Clamp(_data.selectedDestination, 0, 2); } }
        public static bool IsFinalRun => RunInCycle >= RunsPerCycle;

        public static void SetSelectedDestination(BunkerDestination dest)
        {
            EnsureLoaded();
            _data.selectedDestination = Mathf.Clamp((int)dest, 0, 2);
            Save();
            OnContractChanged?.Invoke();
        }

        public static string FormatDestinationLabel(BunkerDestination dest) => dest switch
        {
            BunkerDestination.PumpHouse => "SECTOR 02 — PUMP HOUSE",
            BunkerDestination.ReactorAnnex => "SECTOR 03 — REACTOR ANNEX",
            _ => "SECTOR 01 — SALT DEPOT"
        };

        public static float ComputeDestinationMultiplier(BunkerDestination dest) => dest switch
        {
            BunkerDestination.PumpHouse => 1.15f,
            BunkerDestination.ReactorAnnex => 1.35f,
            _ => 1.00f
        };

        public static string FormatModifierLabel(ContractModifier mod) => mod switch
        {
            ContractModifier.PowerDips => "POWER DIPS",
            ContractModifier.ExtraLoot => "EXTRA LOOT",
            ContractModifier.LooseCasing => "LOOSE CASING",
            _ => "NONE"
        };

        public static string FormatRunsRemainingLabel()
        {
            int left = RunsRemaining;
            if (left <= 1) return "FINAL RUN";
            return $"{left} RUNS LEFT";
        }

        public static string ConsumePendingQuartermasterBark()
        {
            EnsureLoaded();
            string b = _data.pendingQuartermasterBark;
            if (!string.IsNullOrEmpty(b))
            {
                _data.pendingQuartermasterBark = string.Empty;
                Save();
                return b;
            }

            if (_data.runInCycle == RunsPerCycle) return "Final run. Don't miss.";
            if (_data.quotaEarned < _data.quotaTarget && _data.runInCycle > 1) return "You owe the depot.";
            return string.Empty;
        }

        public static int ComputeQuotaTarget(int cycle)
        {
            if (cycle <= 1) return 650;
            if (cycle == 2) return 1150;
            if (cycle == 3) return 1800;
            float q = 1800f;
            for (int c = 4; c <= cycle; c++)
            {
                q = Mathf.Round((q * 1.45f) / 50f) * 50f;
            }

            return Mathf.RoundToInt(q);
        }

        public static int ComputeBaseSealPayout(int runInCycle) => runInCycle switch
        {
            1 => 150,
            2 => 175,
            _ => 200
        };

        public static int ComputeSpineChunksForRun(int runInCycle) => runInCycle switch
        {
            1 => 5,
            2 => 6,
            _ => 7
        };

        public static float ComputeEvacSecondsForRun(int runInCycle) => runInCycle switch
        {
            1 => 60f,
            2 => 55f,
            _ => 50f
        };

        public static float ComputeLootMultiplierForRun(int runInCycle) =>
            (runInCycle >= 3 ? 1.25f : 1.00f) * ComputeDestinationMultiplier(SelectedDestination);

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(FilePath))
                {
                    ResetToFreshCycle1(resetWallet: false);
                    return;
                }

                string json = File.ReadAllText(FilePath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    ResetToFreshCycle1(resetWallet: false);
                    return;
                }

                SaveDto loaded = JsonUtility.FromJson<SaveDto>(json);
                if (loaded.currentCycle < 1 || loaded.runInCycle < 1 || loaded.runInCycle > RunsPerCycle || loaded.quotaTarget <= 0)
                {
                    ResetToFreshCycle1(resetWallet: false);
                    return;
                }

                _data = loaded;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Contract] Load failed, resetting to Cycle 1: {ex.Message}");
                ResetToFreshCycle1(resetWallet: false);
            }
        }

        public static void StartNewContract()
        {
            _loaded = true;
            ResetToFreshCycle1(resetWallet: true);
            OnContractChanged?.Invoke();
        }

        public static void ApplyNetworkSnapshot(int cycle, int runInCycle, int quotaTarget, int quotaEarned, int wallet, ContractModifier mod)
        {
            _loaded = true;
            _data.currentCycle = Mathf.Max(1, cycle);
            _data.runInCycle = Mathf.Clamp(runInCycle, 1, RunsPerCycle);
            _data.quotaTarget = Mathf.Max(50, quotaTarget);
            _data.quotaEarned = Mathf.Max(0, quotaEarned);
            _data.activeModifier = (int)mod;
            CrewWalletPersistence.SetBalance(wallet);
            OnContractChanged?.Invoke();
        }

        public static ContractOutcome RecordRunExtracted(int baseSealPayout, int rawLootTotal, out int totalEarnedThisRun, out int surplusBonus)
        {
            EnsureLoaded();
            float mult = ComputeLootMultiplierForRun(_data.runInCycle);
            int scaledLoot = Mathf.RoundToInt(rawLootTotal * mult);
            totalEarnedThisRun = Mathf.Max(0, baseSealPayout) + Mathf.Max(0, scaledLoot);
            surplusBonus = 0;

            _data.quotaEarned += totalEarnedThisRun;
            CrewWalletPersistence.Credit(totalEarnedThisRun);

            if (_data.runInCycle < RunsPerCycle)
            {
                _data.runInCycle++;
                _data.activeModifier = (int)RollModifierForRun(_data.runInCycle);
                _data.lastOutcome = (int)ContractOutcome.RunExtracted;
                _data.pendingQuartermasterBark = _data.runInCycle == RunsPerCycle
                    ? "Final run. Don't miss."
                    : "Acceptable. Next shift.";
                Save();
                OnContractChanged?.Invoke();
                return ContractOutcome.RunExtracted;
            }

            return EvaluateEndOfCycleQuota(out surplusBonus);
        }

        public static ContractOutcome RecordRunFailed(bool bombDetonated, bool crewLost, int lootDestroyedValue)
        {
            EnsureLoaded();
            if (bombDetonated) _data.bombsDetonated++;
            if (crewLost) _data.crewLost++;
            _data.lootDestroyedValue += Mathf.Max(0, lootDestroyedValue);
            _data.pendingQuartermasterBark = bombDetonated ? "Idiot crew." : "Back empty-handed?";

            if (_data.runInCycle < RunsPerCycle)
            {
                _data.runInCycle++;
                _data.activeModifier = (int)RollModifierForRun(_data.runInCycle);
                _data.lastOutcome = (int)ContractOutcome.RunFailed;
                Save();
                OnContractChanged?.Invoke();
                return ContractOutcome.RunFailed;
            }

            return EvaluateEndOfCycleQuota(out _);
        }

        private static ContractOutcome EvaluateEndOfCycleQuota(out int surplusBonus)
        {
            surplusBonus = 0;
            if (_data.quotaEarned >= _data.quotaTarget)
            {
                int surplus = _data.quotaEarned - _data.quotaTarget;
                surplusBonus = Mathf.RoundToInt(surplus * 0.25f);
                if (surplusBonus > 0) CrewWalletPersistence.Credit(surplusBonus);

                _data.lastSurplusBonus = surplusBonus;
                _data.currentCycle++;
                _data.runInCycle = 1;
                _data.quotaEarned = 0;
                _data.quotaTarget = ComputeQuotaTarget(_data.currentCycle);
                _data.activeModifier = (int)ContractModifier.None;
                _data.lastOutcome = (int)ContractOutcome.CycleCleared;
                _data.pendingQuartermasterBark = "Quota met. Somehow.";
                Save();
                OnContractChanged?.Invoke();
                return ContractOutcome.CycleCleared;
            }

            _data.lastOutcome = (int)ContractOutcome.QuotaMissed;
            _data.pendingQuartermasterBark = "You owe the depot.";
            Save();
            OnContractChanged?.Invoke();
            return ContractOutcome.QuotaMissed;
        }

        public static void ForceSetStateForTest(int cycle, int runInCycle, int quotaEarned, int quotaTarget, ContractModifier mod = ContractModifier.None)
        {
            _loaded = true;
            _data.currentCycle = Mathf.Max(1, cycle);
            _data.runInCycle = Mathf.Clamp(runInCycle, 1, RunsPerCycle);
            _data.quotaEarned = Mathf.Max(0, quotaEarned);
            _data.quotaTarget = Mathf.Max(50, quotaTarget);
            _data.activeModifier = (int)mod;
            _data.lastOutcome = (int)ContractOutcome.None;
            Save();
            OnContractChanged?.Invoke();
        }

        private static ContractModifier RollModifierForRun(int runInCycle)
        {
            if (runInCycle <= 1) return ContractModifier.None;
            int seed = (Environment.TickCount ^ (_data.currentCycle * 7919) ^ (runInCycle * 1301)) & 0x7FFFFFFF;
            var rng = new System.Random(seed);
            ContractModifier[] pool = { ContractModifier.PowerDips, ContractModifier.ExtraLoot, ContractModifier.LooseCasing };
            return pool[rng.Next(pool.Length)];
        }

        private static void ResetToFreshCycle1(bool resetWallet)
        {
            _data = new SaveDto
            {
                version = 1,
                currentCycle = 1,
                runInCycle = 1,
                quotaTarget = ComputeQuotaTarget(1),
                quotaEarned = 0,
                activeModifier = (int)ContractModifier.None,
                lastOutcome = (int)ContractOutcome.None,
                bombsDetonated = 0,
                crewLost = 0,
                lootDestroyedValue = 0,
                lastSurplusBonus = 0,
                pendingQuartermasterBark = string.Empty
            };
            if (resetWallet) CrewWalletPersistence.SetBalance(CrewWalletPersistence.DefaultStartingRubles);
            Save();
        }

        private static void Save()
        {
            try
            {
                string path = FilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string json = JsonUtility.ToJson(_data, true);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KLAXON Contract] Save failed: {ex.Message}");
            }
        }
    }
}
