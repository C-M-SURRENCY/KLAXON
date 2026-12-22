using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Data
{
    [CreateAssetMenu(fileName = "SectorConfig", menuName = "Klaxon/Sector Config")]
    public sealed class SectorConfigSO : ScriptableObject
    {
        [SerializeField] private int sectorIndex = 1;
        [SerializeField] private int spineChunkCount = 4;
        [SerializeField] private int sideRoomMin = 1;
        [SerializeField] private int sideRoomMax = 2;
        [SerializeField] private float evacDurationSec = 60.0f;
        [SerializeField] private float passiveHeatScale = 0.85f;
        [SerializeField] private float payoutMultiplier = 1.0f;
        [SerializeField] private int baseDisarmPayout = GameConstants.BASE_CLEAN_DISARM_PAYOUT;
        [SerializeField] private SectorModifierType[] allowedModifiers = { SectorModifierType.None };

        public int SectorIndex => sectorIndex;
        public int SpineChunkCount => spineChunkCount;
        public int SideRoomMin => sideRoomMin;
        public int SideRoomMax => sideRoomMax;
        public float EvacDurationSec => evacDurationSec;
        public float PassiveHeatScale => passiveHeatScale;
        public float PayoutMultiplier => payoutMultiplier;
        public int BaseDisarmPayout => baseDisarmPayout;
        public SectorModifierType[] AllowedModifiers => allowedModifiers;
    }
}
