using System;
using System.Collections.Generic;
using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Economy
{
    public sealed class ShopListing
    {
        public readonly string ItemId;
        public readonly int CostRub;
        public readonly int MaxStock;
        public int RemainingStock;

        public ShopListing(string itemId, int costRub, int maxStock)
        {
            ItemId = itemId;
            CostRub = costRub;
            MaxStock = maxStock;
            RemainingStock = maxStock;
        }
    }

    public readonly struct SectorScheduleEntry
    {
        public readonly int SectorIndex;
        public readonly int SpineChunks;
        public readonly int SideMin;
        public readonly int SideMax;
        public readonly float EvacSec;
        public readonly float PassiveHeatScale;
        public readonly float PayoutMult;
        public readonly float StagingBaySec;

        public SectorScheduleEntry(int idx, int spine, int sMin, int sMax, float evac, float heatScale, float payoutMult, float baySec)
        {
            SectorIndex = idx;
            SpineChunks = spine;
            SideMin = sMin;
            SideMax = sMax;
            EvacSec = evac;
            PassiveHeatScale = heatScale;
            PayoutMult = payoutMult;
            StagingBaySec = baySec;
        }
    }

    /// <summary>
    /// Canonical 3-sector contract schedule, ruble payout formula (Section 3.6),
    /// and Staging Bay gear vending catalog.
    /// </summary>
    public sealed class StagingBayEconomy
    {
        public static readonly SectorScheduleEntry[] ContractSchedule =
        {
            new SectorScheduleEntry(1, 4, 1, 2, 60f, 0.85f, 1.00f, 60f),
            new SectorScheduleEntry(2, 5, 2, 3, 50f, 1.00f, 1.35f, 60f),
            new SectorScheduleEntry(3, 6, 2, 4, 40f, 1.20f, 1.75f, 0f)
        };

        public int SquadRubles { get; private set; }
        public int CurrentSectorIndex { get; private set; } = 1;
        public List<ShopListing> ShopListings { get; } = new List<ShopListing>();

        public StagingBayEconomy(int startingRubles = 0)
        {
            SquadRubles = startingRubles;
            RestockShop();
        }

        public void RestockShop()
        {
            ShopListings.Clear();
            ShopListings.Add(new ShopListing("canteen", 120, 2));
            ShopListings.Add(new ShopListing("signal_flare", 140, 3));
            ShopListings.Add(new ShopListing("wheel_grease", 160, 2));
            ShopListings.Add(new ShopListing("windup_timer", 180, 2));
            ShopListings.Add(new ShopListing("coolant_patch", 220, 2));
            ShopListings.Add(new ShopListing("co2_extinguisher", 240, 1));
        }

        public bool TryPurchase(string itemId)
        {
            for (int i = 0; i < ShopListings.Count; i++)
            {
                ShopListing item = ShopListings[i];
                if (!string.Equals(item.ItemId, itemId, StringComparison.OrdinalIgnoreCase)) continue;
                if (item.RemainingStock <= 0 || SquadRubles < item.CostRub) return false;
                SquadRubles -= item.CostRub;
                item.RemainingStock--;
                return true;
            }

            return false;
        }

        public static int ComputeSectorPayout(
            int sectorIndex,
            int lootTotalRub,
            bool cleanDisarmNoDrop,
            int extractedAlivePlayers,
            int totalStartingPlayers)
        {
            int idx = Mathf.Clamp(sectorIndex - 1, 0, ContractSchedule.Length - 1);
            float mult = ContractSchedule[idx].PayoutMult;
            int cleanBonus = cleanDisarmNoDrop ? (int)GameConstants.CLEAN_DISARM_NO_DROP_BONUS : 0;
            bool allExtracted = totalStartingPlayers > 0 && extractedAlivePlayers >= totalStartingPlayers;
            float rawTotal = (GameConstants.BASE_CLEAN_DISARM_PAYOUT + lootTotalRub + cleanBonus) * mult;
            return Mathf.RoundToInt(rawTotal * (allExtracted ? GameConstants.SQUAD_ALL_EXTRACTED_BONUS_MULT : 1.00f));
        }

        public void CreditSectorExtraction(int payoutRub)
        {
            SquadRubles += Mathf.Max(0, payoutRub);
        }

        public bool AdvanceSector()
        {
            if (CurrentSectorIndex >= GameConstants.TOTAL_SECTORS)
            {
                return false;
            }

            CurrentSectorIndex++;
            RestockShop();
            return true;
        }
    }
}
