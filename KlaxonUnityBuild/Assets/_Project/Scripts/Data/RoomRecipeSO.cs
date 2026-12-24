using Klaxon.Core;
using UnityEngine;

namespace Klaxon.Data
{
    public enum BunkerDepartment : byte
    {
        CorridorSpine = 0,
        AirlockEntry = 1,
        SecurityCheckpoint = 2,
        FilterVentPlant = 3,
        PowerDieselBay = 4,
        CommsControl = 5,
        StorageWorkshop = 6,
        ContainmentRoom = 7,
        FlankMaintenance = 8
    }

    public enum FurnitureAssemblyKind : byte
    {
        ShelvingRack = 0,
        IndustrialWorkbench = 1,
        SovietFilingCabinet = 2,
        GreenSteelLocker = 3,
        WoodenShippingPallet = 4,
        CableSpool = 5,
        OilDrumPair = 6,
        CommandDesk = 7,
        RadioSwitchboardRack = 8,
        CarbonFilterDrum = 9,
        DieselGeneratorBlock = 10,
        GuardGlassBooth = 11
    }

    /// <summary>
    /// Semantic departmental furniture &amp; clutter budget recipe for KLAXON's Hybrid Soviet Bunker Generator.
    /// Enforces wall-hugging footprints: central 1.40m walk lane / 2.00m dolly lane and 1.60m ManualDoubleDoor
    /// swing radii remain 100% clear of furniture.
    /// </summary>
    [CreateAssetMenu(fileName = "RoomRecipe", menuName = "Klaxon/Room Recipe")]
    public sealed class RoomRecipeSO : ScriptableObject
    {
        [Header("Department Archetype")]
        public BunkerDepartment department = BunkerDepartment.StorageWorkshop;
        public string stencilCodePrefix = "ОТСЕК";
        [Range(2.40f, 2.65f)] public float targetCeilingHeightM = 2.52f;

        [Header("Wall-Hugging Clearance Invariants")]
        public float minCentralWalkLaneM = 1.40f;
        public float minDollyLaneClearM = 2.00f;
        public float doorSwingKeepOutRadiusM = 1.60f;

        [Header("Furniture Assemblies & Clutter Budget")]
        public FurnitureAssemblyKind[] allowedFurniture =
        {
            FurnitureAssemblyKind.ShelvingRack,
            FurnitureAssemblyKind.IndustrialWorkbench,
            FurnitureAssemblyKind.WoodenShippingPallet
        };

        [Range(1, 6)] public int clutterBudgetMin = 2;
        [Range(2, 8)] public int clutterBudgetMax = 4;

        public WorldItemKind[] preferredLootKinds =
        {
            WorldItemKind.Canteen,
            WorldItemKind.SovietFlashlight,
            WorldItemKind.WheelGrease,
            WorldItemKind.DuctTape
        };
    }
}
