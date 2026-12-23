using UnityEngine;

namespace Klaxon.Data
{
    /// <summary>
    /// Tunable ScriptableObject for KLAXON's 3-Run Quota Contract Cycle (Lethal Company style).
    /// Cycle 1: 650₽ | Cycle 2: 1150₽ | Cycle 3: 1800₽ | Cycle 4+: RoundTo50(prev * 1.45f).
    /// </summary>
    [CreateAssetMenu(fileName = "ContractQuotaConfig", menuName = "Klaxon/Contract Quota Config")]
    public sealed class ContractQuotaConfigSO : ScriptableObject
    {
        [Header("Wallet & Cycle Quota Curve")]
        public int startingWalletRubles = 250;
        public int runsPerCycle = 3;
        public int cycle1Quota = 650;
        public int cycle2Quota = 1150;
        public int cycle3Quota = 1800;
        public float cycle4PlusGrowthMult = 1.45f;
        public int quotaRoundStep = 50;
        public float surplusWalletBonusFraction = 0.25f;

        [Header("Run Escalation (Base Seal Pay, Spine Length, Evac Time, Loot Mult)")]
        public int run1BasePayout = 150;
        public int run2BasePayout = 175;
        public int run3BasePayout = 200;

        public int run1SpineChunks = 5;
        public int run2SpineChunks = 6;
        public int run3SpineChunks = 7;

        public float run1EvacSec = 60f;
        public float run2EvacSec = 55f;
        public float run3EvacSec = 50f;

        public float run1LootMult = 1.00f;
        public float run2LootMult = 1.00f;
        public float run3LootMult = 1.25f;

        public int GetQuotaTargetForCycle(int cycle)
        {
            if (cycle <= 1) return cycle1Quota;
            if (cycle == 2) return cycle2Quota;
            if (cycle == 3) return cycle3Quota;

            float q = cycle3Quota;
            for (int c = 4; c <= cycle; c++)
            {
                q = Mathf.Round((q * cycle4PlusGrowthMult) / Mathf.Max(1f, quotaRoundStep)) * quotaRoundStep;
            }

            return Mathf.RoundToInt(q);
        }

        public int GetBasePayoutForRun(int runInCycle) => runInCycle switch
        {
            1 => run1BasePayout,
            2 => run2BasePayout,
            _ => run3BasePayout
        };

        public int GetSpineChunksForRun(int runInCycle) => runInCycle switch
        {
            1 => run1SpineChunks,
            2 => run2SpineChunks,
            _ => run3SpineChunks
        };

        public float GetEvacSecondsForRun(int runInCycle) => runInCycle switch
        {
            1 => run1EvacSec,
            2 => run2EvacSec,
            _ => run3EvacSec
        };

        public float GetLootMultiplierForRun(int runInCycle) => runInCycle switch
        {
            1 => run1LootMult,
            2 => run2LootMult,
            _ => run3LootMult
        };
    }
}
