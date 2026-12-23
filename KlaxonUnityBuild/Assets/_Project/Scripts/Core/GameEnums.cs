namespace Klaxon.Core
{
    public enum MatchState
    {
        Lobby,
        GeneratingSector,
        Act1_Haul,
        Act2_Containment,
        Act3_Evacuation,
        SectorExtracted,
        StagingBay,
        DetonationSequence,
        ContractVictory,
        ContractFailed
    }

    public enum DollyState
    {
        Idle,
        Hauled,
        Dropped,
        Cradled,
        Disarmed,
        Runaway,
        Detonated
    }

    public enum IntegrityTier
    {
        Tier0_Nominal = 0,
        Tier1_Elevated = 1,
        Tier2_Critical = 2,
        Runaway = 3,
        Detonated = 4
    }

    public enum HandleId
    {
        FL = 0,
        FR = 1,
        RL = 2,
        RR = 3
    }

    public enum SectorModifierType
    {
        None,
        Blackout,
        HairTriggerCasing,
        BurstPipes,
        DoubleLeak
    }

    public enum BunkerDestination : byte
    {
        SaltDepot = 0,
        PumpHouse = 1,
        ReactorAnnex = 2
    }

    public enum CarryType
    {
        Pocket,
        OneHand,
        TwoHand
    }

    public enum CanteenState
    {
        Full,
        Dispensing,
        Empty
    }

    public enum LeakingPipeState
    {
        Active,
        Refilling
    }

    public enum WorldItemKind
    {
        None = 0,
        Canteen = 1,
        SignalFlare = 2,
        WindUpTimer = 3,
        WheelGrease = 4,
        CoolantPatch = 5,
        Co2Extinguisher = 6,
        FilmReel = 7,
        ClassifiedDossier = 8,
        IsotopeVial = 9,
        TelemetryCore = 10,
        RubberDoorWedge = 11,
        CartBell = 12,
        VodkaFlask = 13,
        SovietFlashlight = 14,
        DuctTape = 15,
        ThermiteFlare = 16,
        GramophoneRadio = 17,
        NagantRevolver = 18,
        JunkCinderblock = 19,
        JunkToolbox = 20,
        JunkOilDrum = 21,
        JunkWheelChock = 22,
        JunkAmmoCrate = 23,
        JunkWoodPallet = 24,
        JunkExtinguisherShell = 25
    }
}
