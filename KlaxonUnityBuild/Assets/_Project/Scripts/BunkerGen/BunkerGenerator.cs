using System;
using System.Collections.Generic;
using Klaxon.Core;
using Klaxon.Data;
using UnityEngine;

namespace Klaxon.BunkerGen
{
    public enum ChunkKind
    {
        StartAirlock,
        SpineStraight,
        SpineCornerTurnBay,
        SideLootOrPipeRoom,
        ContainmentRoom,
        CornerBendLeft,
        CornerBendRight,
        ShelvingSlalom,
        JunctionBay,
        LowPipeGallery,
        DoubleDoorThreshold,
        SideElectricalCloset,
        SideSupplyCage,
        SideAuxMonitoring,
        BypassCorridor,
        SlopedRampHall,
        OctagonalTurbineChamber,
        FloodedPipeTrench,
        CatwalkOverlookBay
    }

    public enum VignetteKind
    {
        None = 0,
        TippedStretcher = 1,
        SpilledBarrel = 2,
        DeadRadioDesk = 3,
        WarningPlacards = 4,
        SwingingCables = 5
    }

    public enum CardinalDir
    {
        North = 0, // +Z
        East = 1,  // +X
        South = 2, // -Z
        West = 3   // -X
    }

    public enum SectorPropPalette : byte
    {
        SaltDepot = 0,
        PumpHouse = 1,
        ReactorAnnex = 2
    }

    public enum ExclusionVolumeKind : byte
    {
        DollySpineCorridor = 0,
        PivotBay = 1,
        DoorSwingArc = 2,
        KickLightForward = 3,
        StagingVestibule = 4
    }

    /// <summary>
    /// Sector-specific physical width targets, environmental identity, ambient readability, and prop palette
    /// driven strictly by the Ural Truck Driver's selected BunkerDestination.
    /// </summary>
    [Serializable]
    public struct SectorProfile
    {
        public BunkerDestination Destination;
        public string DisplayName;
        public float DifficultyScale;
        public float CorridorWidthMinM;
        public float CorridorWidthMaxM;
        public float PivotBaySizeM;
        public float CeilingHeightM;
        public int MinSideRooms;
        public int MaxSideRooms;
        public int TargetSpineBonus;
        public float HazardDensity;
        public SectorPropPalette Palette;
        public Color InteriorAmbientColor;
        public float InteriorAmbientIntensity;
        public Color InteriorFogColor;
        public float InteriorFogDensity;
        public Color SpotlightTint;
        public Color PrimaryKickColor;
        public Color SecondaryKickColor;
    }

    [Serializable]
    public struct ExclusionVolume
    {
        public ExclusionVolumeKind Kind;
        public Bounds WorldBounds;
        public string Label;

        public ExclusionVolume(ExclusionVolumeKind kind, Bounds worldBounds, string label)
        {
            Kind = kind;
            WorldBounds = worldBounds;
            Label = label;
        }
    }

    [Serializable]
    public struct VentSpec
    {
        public int VentId;
        public Vector2Int GridCell;
        public CardinalDir WallSide; // outward side from cell center where grate sits
        public bool IsStartingBreakableGrate;
        public bool IsCeilingVent;
        public float SpineDepthPct; // 0.0 (entry) -> 1.0 (containment)
        public Vector3 WorldPosition;
        public float EuclideanDistFromEntryM;
        public float PathDistFromEntryM;
        public List<int> NeighborVentIds;
    }

    [Serializable]
    public struct SideDoorLink
    {
        public Vector2Int FromCell;
        public Vector2Int ToSideCell;
        public CardinalDir Dir;
        public ChunkKind SideRoomKind;
    }

    [Serializable]
    public struct BypassDoorLink
    {
        public Vector2Int FromCell;
        public Vector2Int ToCell;
        public CardinalDir Dir;
        public bool PlaceDoorHere;
    }

    [Serializable]
    public struct ChunkPlacement
    {
        public ChunkKind Kind;
        public BunkerDepartment Department;
        public string BayStencilCode;
        public Vector2Int GridCell;
        public CardinalDir EntryDir;   // direction of travel entering this cell (previous cell -> this cell)
        public CardinalDir Facing;     // direction of travel exiting this cell (this cell -> next cell)
        public float ClearWidthM;      // straight corridor clear width (1.85-2.20m) or flank width (1.15-1.35m)
        public float ClearHeightM;     // 2.25-2.45m corridors; 2.40-2.65m side rooms; 3.60-4.20m ContainmentRoom
        public float OverheadDuctClearM; // 1.95-2.10m clear under overhead ducts/beams in corridors
        public bool IsPivotBay;        // true on L-bends, T-junctions, 4-ways, door vestibules -> 2.90-3.20m (>= 2.46m pocket!)
        public float PivotBaySizeM;    // 2.90-3.20m when IsPivotBay == true
        public float SpineDepthPct;    // 0.0 -> 1.0 along Critical Dolly Spine (-1 for non-spine)
        public bool HasBump;
        public bool HasPuddle;
        public bool HasLeakingPipe;
        public VignetteKind Vignette;
        public int SpineOrderIndex;    // >= 0 for start/spine/containment; -1 for side rooms; -2 for foot-only flank
        public Bounds NavMeshBounds;
    }

    [Serializable]
    public sealed class LayoutManifest
    {
        public int Seed;
        public int EffectiveSeed;
        public int SectorIndex;
        public bool FallbackUsed;
        public SectorProfile Profile;
        public SectorModifierType Modifier;
        public List<ChunkPlacement> Placements = new List<ChunkPlacement>();
        public List<SideDoorLink> SideLinks = new List<SideDoorLink>();
        public List<BypassDoorLink> BypassLinks = new List<BypassDoorLink>();
        public List<VentSpec> Vents = new List<VentSpec>();
        public List<Vector3> SpineWaypoints = new List<Vector3>();
        public List<ExclusionVolume> ExclusionVolumes = new List<ExclusionVolume>();
        public List<string> ValidationIssues = new List<string>();
        public bool HasValidSpinePath;
        public float MinDoorwayWidthM;
        public float TotalSpineLengthM;
        public int SpineChunkCount;
        public int SideRoomCount;
        public int BypassCellCount;
        public int DoubleDoorCount;
        public int PivotBayCount;
        public int CycleCount;
        public bool AllDepartmentsPresent;
        public bool PlayerBfsReachable;
        public bool DollyBfsReachable;
        public int StartingVentId = -1;
        public float StartingVentEuclideanDistM;
        public float StartingVentPathDistM;
        public float AwakenDepthFraction = BunkerGenerator.HunterAwakenPathDepthFrac;
        public Vector3 AwakenDepth35WorldPos;
        public bool VentGraphConnected;
        public bool HasValidReemergePair;
        public bool HasGuaranteedCanteen;
        public bool HasGuaranteedCoolantPatch;
        public bool HasGuaranteedLeakingPipe;
    }

    /// <summary>
    /// Deterministic, mathematically verified, claustrophobic Soviet bunker generator for KLAXON.
    /// 6-Stage Pipeline:
    /// - Stage 1: Deterministic Graph Topology (Anchor Entry z=-4.5 + Staging Vestibule >= 3.0x3.2m,
    ///            tight 1.85-2.20m Critical Dolly Spine, mandatory 2.90-3.20m Pivot Bays,
    ///            1.15-1.35m foot-only flanking loops, ManualDoubleDoor choke points).
    /// - Stage 2: Structural dimension &amp; seam-overlap data (2.80-3.10m ceiling heights forcing Hunter hunch,
    ///            0.04m seam backing overlap, 0.012m decal offset).
    /// - Stage 3: Connected Geiger Hunter VentNode graph (Giant Breakable Vent Grate >= 22.0m Euclidean AND path
    ///            distance from Entry z=-4.5, baked 35% spine progress milestone, >= 14.0m re-emergence pairs).
    /// - Stage 4: Precomputed No-Prop Exclusion Volumes (swept dolly corridors, pivot bays, door swing arcs,
    ///            plus >= 1.15m forward kick-light clearance enforced at runtime).
    /// - Stage 5: Sector-driven lighting &amp; atmosphere profile (readable dim smoky URP, never #000000 crush).
    /// - Stage 6: Automated ValidateBunker() gate with derived-seed retries before linear fallback.
    ///
    /// INVARIANTS:
    /// - Uses System.Random ONLY (deterministic across FishNet host &amp; clients).
    /// - Geiger Hunter ONLY (single monster roster).
    /// </summary>
    public sealed class BunkerGenerator
    {
        // Grid & Anchor
        public const float CellSizeM = 6.0f;
        public const float AnchorStartCellCenterZ = -1.5f; // cell (0,0) spans z = -4.5 .. +1.5
        public const float EntryBlastDoorZ = -4.5f;

        // Bomb Dolly & EOD-7 Physical Envelope (Phase 1 calibrated!)
        public const float DollyWidthM = 1.10f;
        public const float DollyLengthM = 2.20f;
        public const float DollyHeightM = 1.25f;
        public const float DollyDiagonalM = 2.46f; // sqrt(1.10^2 + 2.20^2) = 2.4597m
        public const float PlayerHeightM = 1.60f;
        public const float PlayerRadiusM = 0.43f;
        public const float PlayerDiameterM = 0.86f;

        // Exact Swept-Turn, Ceiling Compression & Clearance Invariants
        public const float TheoreticalSweptLTurnMinM = 1.56f;
        public const float MinStraightCorridorWidthM = 1.85f;
        public const float MaxStraightCorridorWidthM = 2.20f;
        public const float MinTurningPocketM = 2.46f;
        public const float MinPivotBaySizeM = 2.90f; // >= 2.46m diagonal + >= 0.22m radial margin each side
        public const float MaxPivotBaySizeM = 3.20f;
        public const float MinStagingVestibuleWidthM = 3.00f;
        public const float MinStagingVestibuleLengthM = 3.20f;
        public const float MinFlankShortcutWidthM = 1.15f;
        public const float MaxFlankShortcutWidthM = 1.35f;
        public const float MinFlankShortcutHeightM = 1.95f; // clears 1.60m EOD-7 cleanly!
        public const float MaxFlankShortcutHeightM = 2.20f;

        // Phase 1/2 Vertical Compression: oppressive 2.25-2.45m corridors, 1.95-2.10m ducts, 2.40-2.65m side rooms, 3.60-4.20m vaulted ContainmentRoom!
        public const float MinCorridorCeilingHeightM = 2.25f;
        public const float DefaultCorridorCeilingHeightM = 2.35f;
        public const float MaxCorridorCeilingHeightM = 2.45f;
        public const float OverheadDuctClearMinM = 1.95f;
        public const float OverheadDuctClearMaxM = 2.10f;
        public const float MinSideRoomCeilingHeightM = 2.40f;
        public const float MaxSideRoomCeilingHeightM = 2.65f;
        public const float MinContainmentCeilingHeightM = 3.60f;
        public const float DefaultContainmentCeilingHeightM = 3.90f;
        public const float MaxContainmentCeilingHeightM = 4.20f;

        // Public compatibility constants (aligned strictly with swept-turn math)
        public const float MinSpineWidthM = MinStraightCorridorWidthM;
        public const float MinCurveClearanceM = MinStraightCorridorWidthM;
        public const float DoubleDoorFrameWidthM = 2.00f;
        public const float DoubleDoorClearWidthM = 1.90f;
        public const float DoubleDoorClearHeightM = 2.10f; // 2.05-2.15m clear door frame
        public const float MinShelfLaneClearanceM = MinStraightCorridorWidthM;
        public const float KickLightKeepOutM = 1.15f;

        // Structural Hygiene & Geiger Hunter Anti-Spawn-Camp Invariants
        public const float SeamOverlapM = 0.04f;       // 0.02-0.05m seam backing overlap (zero void cracks)
        public const float DecalNormalOffsetM = 0.012f; // 0.008-0.015m normal offset (zero z-fighting)
        public const float MinStartingGrateDistM = 22.0f;
        public const float HunterAwakenPathDepthFrac = 0.35f;
        public const float HunterMinReemergeDistM = 14.0f;

        public static Vector3 EntryBlastDoorWorldPos => new Vector3(0f, 0f, EntryBlastDoorZ);

        public static SectorProfile GetSectorProfile(BunkerDestination destination)
        {
            switch (destination)
            {
                case BunkerDestination.PumpHouse:
                    return new SectorProfile
                    {
                        Destination = BunkerDestination.PumpHouse,
                        DisplayName = "SECTOR 02 — PUMP HOUSE",
                        DifficultyScale = 1.15f,
                        CorridorWidthMinM = 1.95f,
                        CorridorWidthMaxM = 2.15f,
                        PivotBaySizeM = 3.05f,
                        CeilingHeightM = 2.35f,
                        MinSideRooms = 3,
                        MaxSideRooms = 4,
                        TargetSpineBonus = 1,
                        HazardDensity = 0.65f,
                        Palette = SectorPropPalette.PumpHouse,
                        InteriorAmbientColor = new Color(0.12f, 0.165f, 0.175f, 1f),
                        InteriorAmbientIntensity = 0.88f,
                        InteriorFogColor = new Color(0.063f, 0.098f, 0.110f, 1f), // #10191C crisp damp blue-green
                        InteriorFogDensity = 0.009f,
                        SpotlightTint = new Color(0.80f, 0.92f, 0.90f, 1f),
                        PrimaryKickColor = new Color(0.29f, 1.00f, 0.60f, 1f),
                        SecondaryKickColor = new Color(0.36f, 0.64f, 0.77f, 1f)
                    };

                case BunkerDestination.ReactorAnnex:
                    return new SectorProfile
                    {
                        Destination = BunkerDestination.ReactorAnnex,
                        DisplayName = "SECTOR 03 — REACTOR ANNEX",
                        DifficultyScale = 1.35f,
                        CorridorWidthMinM = 1.85f,
                        CorridorWidthMaxM = 2.00f,
                        PivotBaySizeM = 2.90f,
                        CeilingHeightM = 2.30f,
                        MinSideRooms = 2,
                        MaxSideRooms = 3,
                        TargetSpineBonus = 2,
                        HazardDensity = 0.78f,
                        Palette = SectorPropPalette.ReactorAnnex,
                        InteriorAmbientColor = new Color(0.155f, 0.140f, 0.125f, 1f),
                        InteriorAmbientIntensity = 0.88f,
                        InteriorFogColor = new Color(0.098f, 0.082f, 0.071f, 1f), // #191512 crisp reactor slate
                        InteriorFogDensity = 0.009f,
                        SpotlightTint = new Color(1.00f, 0.84f, 0.58f, 1f),       // high-contrast amber/sodium industrial
                        PrimaryKickColor = new Color(1.00f, 0.66f, 0.17f, 1f),
                        SecondaryKickColor = new Color(0.95f, 0.36f, 0.22f, 1f)
                    };

                default:
                    return new SectorProfile
                    {
                        Destination = BunkerDestination.SaltDepot,
                        DisplayName = "SECTOR 01 — SALT DEPOT",
                        DifficultyScale = 1.00f,
                        CorridorWidthMinM = 2.05f,
                        CorridorWidthMaxM = 2.20f,
                        PivotBaySizeM = 3.20f,
                        CeilingHeightM = 2.38f,
                        MinSideRooms = 2,
                        MaxSideRooms = 3,
                        TargetSpineBonus = 0,
                        HazardDensity = 0.45f,
                        Palette = SectorPropPalette.SaltDepot,
                        InteriorAmbientColor = new Color(0.14f, 0.16f, 0.18f, 1f),
                        InteriorAmbientIntensity = 0.90f,
                        InteriorFogColor = new Color(0.071f, 0.090f, 0.114f, 1f), // #12171D crisp dry slate
                        InteriorFogDensity = 0.009f,
                        SpotlightTint = new Color(0.90f, 0.94f, 0.92f, 1f),       // sterile cool white #E6F0EA
                        PrimaryKickColor = new Color(0.36f, 0.64f, 0.77f, 1f),
                        SecondaryKickColor = new Color(1.00f, 0.66f, 0.17f, 1f)
                    };
            }
        }

        public static Vector3 CellToWorldCenter(Vector2Int cell)
        {
            return new Vector3(cell.x * CellSizeM, 0f, AnchorStartCellCenterZ + cell.y * CellSizeM);
        }

        public static Vector3 DirToWorld(CardinalDir d) => d switch
        {
            CardinalDir.North => Vector3.forward,
            CardinalDir.East => Vector3.right,
            CardinalDir.South => Vector3.back,
            _ => Vector3.left
        };

        public static float DirToYawDeg(CardinalDir d) => d switch
        {
            CardinalDir.North => 0f,
            CardinalDir.East => 90f,
            CardinalDir.South => 180f,
            _ => 270f
        };

        public static int ComputeUtcDailySeed(int sectorIndex = 1)
        {
            string key = $"KLAXON_{DateTime.UtcNow:yyyyMMdd}_S{sectorIndex}";
            uint hash = 2166136261u;
            for (int i = 0; i < key.Length; i++)
            {
                hash ^= key[i];
                hash *= 16777619u;
            }

            return (int)(hash & 0x7FFFFFFFu);
        }

        public static SectorModifierType PickSectorModifier(int sectorIndex, int seed)
        {
            if (sectorIndex <= 1) return SectorModifierType.None;
            var rng = new System.Random(seed ^ (sectorIndex * 7919));
            SectorModifierType[] pool =
            {
                SectorModifierType.Blackout,
                SectorModifierType.HairTriggerCasing,
                SectorModifierType.BurstPipes,
                SectorModifierType.DoubleLeak
            };
            return pool[rng.Next(pool.Length)];
        }

        public LayoutManifest Generate(
            int sectorIndex,
            int spineChunkCount,
            int sideRoomMin,
            int sideRoomMax,
            int baseSeed,
            BunkerDestination destination = BunkerDestination.SaltDepot)
        {
            SectorProfile profile = GetSectorProfile(destination);
            // Scale spine length cleanly by sector complexity (min 5 cells so >= 22m vent grate is ALWAYS achievable!)
            int scaledSpine = Math.Max(5, Math.Min(9, spineChunkCount + profile.TargetSpineBonus));
            int minSide = Math.Max(2, Math.Max(sideRoomMin, profile.MinSideRooms));
            int maxSide = Math.Max(minSide, Math.Min(4, Math.Max(sideRoomMax, profile.MaxSideRooms)));

            int maxAttempts = Math.Max(24, GameConstants.MAX_GEN_RETRIES * 3);
            List<string> lastIssues = null;

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                int attemptSeed = attempt == 0
                    ? baseSeed
                    : (baseSeed ^ (attempt * unchecked((int)0x9E3779B9u))) & 0x7FFFFFFF;
                if (attemptSeed == 0) attemptSeed = 198601 + attempt;

                LayoutManifest candidate = TryGenerateOnce(
                    sectorIndex, scaledSpine, minSide, maxSide, attemptSeed, baseSeed, profile);

                if (ValidateBunker(candidate, out List<string> issues))
                {
                    return candidate;
                }

                lastIssues = issues;
            }

            Debug.LogWarning(
                $"[BunkerGenerator] All {maxAttempts} deterministic attempts failed validation for seed={baseSeed} " +
                $"({profile.DisplayName}); using verified fallback layout. Last issues: " +
                (lastIssues != null ? string.Join(" | ", lastIssues) : "none"));

            LayoutManifest fallback = BuildFallbackLinearLayout(sectorIndex, scaledSpine, baseSeed, profile);
            ValidateBunker(fallback, out _);
            return fallback;
        }

        // =====================================================================
        // STAGE 1 + 2 + 3 + 4: DETERMINISTIC GRAPH, DIMENSIONS, VENTS & VOLUMES
        // =====================================================================
        private static LayoutManifest TryGenerateOnce(
            int sectorIndex,
            int spineCount,
            int sideMin,
            int sideMax,
            int attemptSeed,
            int reportedSeed,
            SectorProfile profile)
        {
            var rng = new System.Random(attemptSeed);
            var occupied = new HashSet<Vector2Int>();
            var manifest = new LayoutManifest
            {
                Seed = reportedSeed,
                EffectiveSeed = attemptSeed,
                SectorIndex = sectorIndex,
                FallbackUsed = false,
                Profile = profile,
                Modifier = PickSectorModifier(sectorIndex, reportedSeed),
                MinDoorwayWidthM = DoubleDoorClearWidthM,
                AwakenDepthFraction = HunterAwakenPathDepthFrac,
                HasGuaranteedCanteen = true,
                HasGuaranteedCoolantPatch = true
            };

            // Stage 1.1 — Anchor Entry at cell (0,0) behind Entry BlastDoorBulkhead (z = -4.5)
            // Staging vestibule >= 3.0m x 3.2m so dolly rolls smoothly off Ural tailgate without scrape trap.
            Vector2Int current = Vector2Int.zero;
            CardinalDir dir = CardinalDir.North;
            occupied.Add(current);

            float vestibuleWidth = Math.Max(MinStagingVestibuleWidthM, 3.40f);
            float vestibuleHeight = ClampHeight(profile.CeilingHeightM);
            ChunkPlacement startPlacement = MakePlacement(
                ChunkKind.StartAirlock, current, dir, dir,
                vestibuleWidth, vestibuleHeight,
                isPivotBay: true, pivotBaySizeM: Math.Max(MinStagingVestibuleLengthM, 3.40f),
                spineOrder: 0, bump: false, puddle: false, pipe: false);
            manifest.Placements.Add(startPlacement);

            // Stage 1.2 — Critical Dolly Spine (tight 1.85-2.20m corridors, 90-deg L-turns, mandatory 2.90-3.20m pivot bays)
            ChunkKind[] planned = BuildVariedSpinePlan(spineCount, rng, profile);
            var spineIndices = new List<int>(spineCount);
            int doubleDoorCount = 0;
            bool leakingPipePlaced = false;

            for (int i = 0; i < planned.Length; i++)
            {
                ChunkKind kind = planned[i];
                CardinalDir nextDir = dir;
                if (kind == ChunkKind.CornerBendLeft) nextDir = TurnLeft(dir);
                else if (kind == ChunkKind.CornerBendRight) nextDir = TurnRight(dir);

                Vector2Int stepCell = current + DirToStep(dir);
                if (occupied.Contains(stepCell) || stepCell.y < 1)
                {
                    return manifest; // triggers deterministic derived-seed retry
                }

                // Prevent curling back south into exterior pad or colliding with already placed cells
                Vector2Int peekNext = stepCell + DirToStep(nextDir);
                if ((peekNext.y < 1 && i < planned.Length - 1) || occupied.Contains(peekNext))
                {
                    if (kind == ChunkKind.CornerBendLeft || kind == ChunkKind.CornerBendRight)
                    {
                        CardinalDir alt = kind == ChunkKind.CornerBendLeft ? TurnRight(dir) : TurnLeft(dir);
                        Vector2Int altPeek = stepCell + DirToStep(alt);
                        if (altPeek.y >= 1 && !occupied.Contains(altPeek))
                        {
                            nextDir = alt;
                            kind = alt == TurnLeft(dir) ? ChunkKind.CornerBendLeft : ChunkKind.CornerBendRight;
                        }
                        else
                        {
                            nextDir = dir;
                            kind = ChunkKind.SpineStraight;
                        }
                    }
                    else
                    {
                        return manifest;
                    }
                }

                // Exact corridor width within SectorProfile's claustrophobic band [1.85m, 2.20m]
                float tW = (float)rng.NextDouble();
                float corridorW = ClampCorridorWidth(profile.CorridorWidthMinM + tW * (profile.CorridorWidthMaxM - profile.CorridorWidthMinM));
                // DoubleDoorThreshold always fits the 2.00m ManualDoubleDoor frame cleanly while staying <= 2.20m!
                if (kind == ChunkKind.DoubleDoorThreshold)
                {
                    corridorW = Math.Max(DoubleDoorFrameWidthM, Math.Min(MaxStraightCorridorWidthM, Math.Max(corridorW, 2.06f)));
                }

                bool isPivot = IsNaturallyPivotBay(kind);
                float pivotSize = isPivot ? ClampPivotSize(profile.PivotBaySizeM) : 0f;
                float clearH = ComputeCeilingHeight(kind, profile, rng);

                bool hasBump = (kind == ChunkKind.SpineStraight || kind == ChunkKind.DoubleDoorThreshold) && rng.NextDouble() < (0.45 + profile.HazardDensity * 0.35);
                bool hasPuddle = kind == ChunkKind.FloodedPipeTrench ||
                                 ((kind == ChunkKind.LowPipeGallery || kind == ChunkKind.JunctionBay || kind == ChunkKind.SpineStraight) &&
                                  rng.NextDouble() < profile.HazardDensity);
                bool putPipe = !leakingPipePlaced &&
                               (kind == ChunkKind.JunctionBay || kind == ChunkKind.LowPipeGallery || kind == ChunkKind.FloodedPipeTrench || i == planned.Length / 2);
                if (putPipe) leakingPipePlaced = true;
                if (kind == ChunkKind.DoubleDoorThreshold) doubleDoorCount++;

                occupied.Add(stepCell);
                int idx = manifest.Placements.Count;
                ChunkPlacement cp = MakePlacement(
                    kind, stepCell, dir, nextDir,
                    corridorW, clearH,
                    isPivotBay: isPivot, pivotBaySizeM: pivotSize,
                    spineOrder: i + 1, bump: hasBump, puddle: hasPuddle, pipe: putPipe);
                cp.Vignette = (VignetteKind)(1 + rng.Next(5));
                manifest.Placements.Add(cp);
                spineIndices.Add(idx);

                current = stepCell;
                dir = nextDir;
            }

            if (!leakingPipePlaced && spineIndices.Count > 0)
            {
                int mid = spineIndices[spineIndices.Count / 2];
                ChunkPlacement mp = manifest.Placements[mid];
                mp.HasLeakingPipe = true;
                manifest.Placements[mid] = mp;
                leakingPipePlaced = true;
            }

            // Stage 1.3 — Reserve 3x2 footprint for the 10m x 10m ContainmentRoom (final BlastDoorBulkhead)
            Vector2Int containmentCell = current + DirToStep(dir);
            CardinalDir leftOfC = TurnLeft(dir);
            CardinalDir rightOfC = TurnRight(dir);
            Vector2Int[] containmentFootprint =
            {
                containmentCell,
                containmentCell + DirToStep(leftOfC),
                containmentCell + DirToStep(rightOfC),
                containmentCell + DirToStep(dir),
                containmentCell + DirToStep(dir) + DirToStep(leftOfC),
                containmentCell + DirToStep(dir) + DirToStep(rightOfC)
            };

            for (int f = 0; f < containmentFootprint.Length; f++)
            {
                if (occupied.Contains(containmentFootprint[f]) || containmentFootprint[f].y < 0)
                {
                    return manifest;
                }
            }

            for (int f = 0; f < containmentFootprint.Length; f++)
            {
                occupied.Add(containmentFootprint[f]);
            }

            // ContainmentRoom retains the ONLY tall vaulted gantry ceiling (3.60-4.20m -> 3.90m)!
            manifest.Placements.Add(MakePlacement(
                ChunkKind.ContainmentRoom, containmentCell, dir, dir,
                10.0f, DefaultContainmentCeilingHeightM,
                isPivotBay: true, pivotBaySizeM: 10.0f,
                spineOrder: planned.Length + 1, bump: false, puddle: false, pipe: false));

            manifest.HasValidSpinePath = true;
            manifest.HasGuaranteedLeakingPipe = leakingPipePlaced;
            manifest.SpineChunkCount = planned.Length;
            manifest.DoubleDoorCount = doubleDoorCount;

            // Compute exact polyline & SpineDepthPct (0.0 -> 1.0) + 35% Hunter awakening milestone
            RebuildSpineWaypointsAndDepths(manifest);

            // Stage 1.4 — Attach 3-4 departmental side rooms (2.40-2.65m ceiling); promote any hosting T-junction into a Pivot Bay!
            AttachSideRooms(manifest, spineIndices, occupied, Math.Max(3, sideMin), Math.Max(4, sideMax), profile, rng);

            // Stage 1.5 — Carve >= 2 independent cyclic flanking loops (1 primary return cycle + 1+ secondary flank shortcut!)
            TryBuildFlankingLoops(manifest, spineIndices, occupied, profile, rng);

            // Stage 1.6 — Assign all 7 Cold-War Soviet Departments & stamped bay stencil codes (CEKTOR/OTCEK)
            AssignDepartmentsAndStencils(manifest, rng);

            // Count final verified Pivot Bays
            int pivotBays = 0;
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                if (manifest.Placements[i].SpineOrderIndex > 0 &&
                    manifest.Placements[i].Kind != ChunkKind.ContainmentRoom &&
                    manifest.Placements[i].IsPivotBay)
                {
                    pivotBays++;
                }
            }
            manifest.PivotBayCount = pivotBays;

            // Stage 3 — Connected Geiger Hunter VentNode Graph + Giant Breakable Vent Grate (>= 22.0m Euclidean & Path!)
            PopulateVentNetwork(manifest, occupied, rng);

            // Stage 4 — Register No-Prop Exclusion Volumes (swept dolly corridors, pivot bays, door swing arcs, vestibule)
            BuildExclusionVolumes(manifest);

            return manifest;
        }

        private static void AttachSideRooms(
            LayoutManifest manifest,
            List<int> spineIndices,
            HashSet<Vector2Int> occupied,
            int sideMin,
            int sideMax,
            SectorProfile profile,
            System.Random rng)
        {
            int targetSideRooms = rng.Next(sideMin, sideMax + 1);
            ChunkKind[] sidePool = { ChunkKind.SideElectricalCloset, ChunkKind.SideSupplyCage, ChunkKind.SideAuxMonitoring };
            for (int k = sidePool.Length - 1; k > 0; k--)
            {
                int swap = rng.Next(k + 1);
                (sidePool[k], sidePool[swap]) = (sidePool[swap], sidePool[k]);
            }

            // Prefer Pivot Bays & JunctionBays first so side rooms branch cleanly from turnaround hubs!
            var sideCandidates = new List<int>(spineIndices);
            sideCandidates.Sort((a, b) =>
            {
                int pa = manifest.Placements[a].IsPivotBay ? 0 : 1;
                int pb = manifest.Placements[b].IsPivotBay ? 0 : 1;
                if (pa != pb) return pa.CompareTo(pb);
                return a.CompareTo(b);
            });
            // Deterministic Fisher-Yates shuffle within non-pivot tail
            int tailStart = 0;
            while (tailStart < sideCandidates.Count && manifest.Placements[sideCandidates[tailStart]].IsPivotBay) tailStart++;
            for (int k = sideCandidates.Count - 1; k > tailStart; k--)
            {
                int j = rng.Next(tailStart, k + 1);
                (sideCandidates[k], sideCandidates[j]) = (sideCandidates[j], sideCandidates[k]);
            }

            int placedSide = 0;
            for (int i = 0; i < sideCandidates.Count && placedSide < targetSideRooms; i++)
            {
                int pIdx = sideCandidates[i];
                ChunkPlacement sp = manifest.Placements[pIdx];
                if (IsCorner(sp.Kind) || sp.Kind == ChunkKind.DoubleDoorThreshold) continue;

                CardinalDir[] sideDirs = rng.Next(2) == 0
                    ? new[] { TurnLeft(sp.Facing), TurnRight(sp.Facing) }
                    : new[] { TurnRight(sp.Facing), TurnLeft(sp.Facing) };

                for (int s = 0; s < sideDirs.Length && placedSide < targetSideRooms; s++)
                {
                    Vector2Int sideCell = sp.GridCell + DirToStep(sideDirs[s]);
                    if (occupied.Contains(sideCell) || sideCell.y < 0) continue;

                    // Promote hosting T-junction spine cell to a mandatory 2.90-3.20m Pivot Bay!
                    if (!sp.IsPivotBay)
                    {
                        sp.IsPivotBay = true;
                        sp.PivotBaySizeM = ClampPivotSize(profile.PivotBaySizeM);
                        manifest.Placements[pIdx] = sp;
                    }

                    ChunkKind srKind = sidePool[placedSide % sidePool.Length];
                    occupied.Add(sideCell);

                    // Side/departmental room has >= 2.90m floor & ceiling strictly in 2.40-2.65m band!
                    float sideRoomSize = ClampPivotSize(profile.PivotBaySizeM);
                    float sideH = ClampSideRoomHeight(2.44f + (float)rng.NextDouble() * 0.18f);
                    ChunkPlacement sideP = MakePlacement(
                        srKind, sideCell, sideDirs[s], sideDirs[s],
                        sideRoomSize, sideH,
                        isPivotBay: true, pivotBaySizeM: sideRoomSize,
                        spineOrder: -1, bump: false,
                        puddle: profile.Destination == BunkerDestination.PumpHouse && rng.NextDouble() < 0.45,
                        pipe: false);
                    sideP.SpineDepthPct = sp.SpineDepthPct;
                    manifest.Placements.Add(sideP);

                    manifest.SideLinks.Add(new SideDoorLink
                    {
                        FromCell = sp.GridCell,
                        ToSideCell = sideCell,
                        Dir = sideDirs[s],
                        SideRoomKind = srKind
                    });
                    placedSide++;
                }
            }

            manifest.SideRoomCount = placedSide;
        }

        private static void TryBuildFlankingLoops(
            LayoutManifest manifest,
            List<int> spineIndices,
            HashSet<Vector2Int> occupied,
            SectorProfile profile,
            System.Random rng)
        {
            manifest.BypassLinks.Clear();
            manifest.BypassCellCount = 0;
            if (spineIndices == null || spineIndices.Count < 3) return;

            var usedOpenings = new HashSet<(Vector2Int, CardinalDir)>();
            for (int i = 0; i < manifest.SideLinks.Count; i++)
            {
                usedOpenings.Add((manifest.SideLinks[i].FromCell, manifest.SideLinks[i].Dir));
            }

            // Target >= 2 independent cyclic loops on EVERY seed (1 primary bypass + 1 secondary flank cycle!)
            int desiredLoops = 2;
            int builtLoops = 0;

            var pairs = new List<(int si, int ei)>();
            for (int a = 0; a < spineIndices.Count - 1; a++)
            {
                for (int b = spineIndices.Count - 1; b >= a + 1; b--)
                {
                    pairs.Add((a, b));
                }
            }

            pairs.Sort((x, y) => (y.ei - y.si).CompareTo(x.ei - x.si));
            CardinalDir[] allDirs = { CardinalDir.North, CardinalDir.East, CardinalDir.South, CardinalDir.West };

            for (int pIdx = 0; pIdx < pairs.Count && builtLoops < desiredLoops; pIdx++)
            {
                int startPlacementIdx = spineIndices[pairs[pIdx].si];
                int endPlacementIdx = spineIndices[pairs[pIdx].ei];
                ChunkPlacement startP = manifest.Placements[startPlacementIdx];
                ChunkPlacement endP = manifest.Placements[endPlacementIdx];
                if (startP.Kind == ChunkKind.DoubleDoorThreshold || endP.Kind == ChunkKind.DoubleDoorThreshold) continue;
                if (pairs[pIdx].ei - pairs[pIdx].si < 2 && builtLoops == 0) continue; // Primary loop spans >= 2 spine chunks!

                var starts = new List<(Vector2Int cell, CardinalDir outDir)>();
                var goals = new Dictionary<Vector2Int, CardinalDir>();
                for (int d = 0; d < 4; d++)
                {
                    CardinalDir dir = allDirs[d];
                    if (dir != startP.Facing && dir != Opposite(startP.EntryDir) && !usedOpenings.Contains((startP.GridCell, dir)))
                    {
                        Vector2Int sc = startP.GridCell + DirToStep(dir);
                        if (sc.y >= 1 && !occupied.Contains(sc)) starts.Add((sc, dir));
                    }

                    if (dir != endP.Facing && dir != Opposite(endP.EntryDir) && !usedOpenings.Contains((endP.GridCell, dir)))
                    {
                        Vector2Int gc = endP.GridCell + DirToStep(dir);
                        if (gc.y >= 1 && !occupied.Contains(gc) && !goals.ContainsKey(gc)) goals[gc] = Opposite(dir);
                    }
                }

                if (starts.Count == 0 || goals.Count == 0) continue;

                bool carved = false;
                for (int s = 0; s < starts.Count && !carved; s++)
                {
                    var (sCell, sDir) = starts[s];
                    var q = new Queue<Vector2Int>();
                    var prev = new Dictionary<Vector2Int, Vector2Int>();
                    var depth = new Dictionary<Vector2Int, int>();
                    q.Enqueue(sCell);
                    prev[sCell] = startP.GridCell;
                    depth[sCell] = 1;

                    Vector2Int foundGoal = new Vector2Int(int.MinValue, 0);
                    while (q.Count > 0)
                    {
                        Vector2Int cur = q.Dequeue();
                        if (goals.ContainsKey(cur) && cur != sCell)
                        {
                            foundGoal = cur;
                            break;
                        }

                        int curD = depth[cur];
                        if (curD >= 9) continue;

                        for (int d = 0; d < 4; d++)
                        {
                            Vector2Int nxt = cur + DirToStep(allDirs[d]);
                            if (nxt.y < 1 || Math.Abs(nxt.x) > 10 || nxt.y > 15) continue;
                            if (occupied.Contains(nxt) || prev.ContainsKey(nxt)) continue;
                            prev[nxt] = cur;
                            depth[nxt] = curD + 1;
                            q.Enqueue(nxt);
                        }
                    }

                    if (foundGoal.x == int.MinValue) continue;

                    var chain = new List<Vector2Int>();
                    Vector2Int step = foundGoal;
                    while (step != startP.GridCell)
                    {
                        chain.Add(step);
                        step = prev[step];
                    }
                    chain.Reverse();

                    // Foot-only maintenance flanking corridor: 1.15-1.35m wide x 1.85-2.20m tall (dolly blocked!)
                    float flankW = MinFlankShortcutWidthM + (float)rng.NextDouble() * (MaxFlankShortcutWidthM - MinFlankShortcutWidthM);
                    float flankH = MinFlankShortcutHeightM + (float)rng.NextDouble() * (MaxFlankShortcutHeightM - MinFlankShortcutHeightM);

                    for (int c = 0; c < chain.Count; c++)
                    {
                        Vector2Int cell = chain[c];
                        occupied.Add(cell);
                        CardinalDir inDir = c == 0 ? sDir : StepToDir(cell - chain[c - 1]);
                        CardinalDir outDir = c == chain.Count - 1 ? goals[foundGoal] : StepToDir(chain[c + 1] - cell);
                        bool hasPuddle = rng.NextDouble() < profile.HazardDensity * 0.7f;
                        ChunkPlacement bp = MakePlacement(
                            ChunkKind.BypassCorridor, cell, inDir, outDir,
                            flankW, flankH,
                            isPivotBay: false, pivotBaySizeM: 0f,
                            spineOrder: -2, bump: false, puddle: hasPuddle, pipe: false);
                        bp.SpineDepthPct = Mathf.Lerp(startP.SpineDepthPct, endP.SpineDepthPct, (c + 0.5f) / chain.Count);
                        manifest.Placements.Add(bp);
                    }

                    // Promote connected spine endpoints to Pivot Bays so T-junctions stay 2.90-3.20m clear!
                    if (!startP.IsPivotBay)
                    {
                        startP.IsPivotBay = true;
                        startP.PivotBaySizeM = ClampPivotSize(profile.PivotBaySizeM);
                        manifest.Placements[startPlacementIdx] = startP;
                    }
                    if (!endP.IsPivotBay)
                    {
                        endP.IsPivotBay = true;
                        endP.PivotBaySizeM = ClampPivotSize(profile.PivotBaySizeM);
                        manifest.Placements[endPlacementIdx] = endP;
                    }

                    usedOpenings.Add((startP.GridCell, sDir));
                    usedOpenings.Add((endP.GridCell, Opposite(goals[foundGoal])));

                    manifest.BypassLinks.Add(new BypassDoorLink
                    {
                        FromCell = startP.GridCell,
                        ToCell = chain[0],
                        Dir = sDir,
                        PlaceDoorHere = true
                    });
                    for (int c = 0; c < chain.Count - 1; c++)
                    {
                        manifest.BypassLinks.Add(new BypassDoorLink
                        {
                            FromCell = chain[c],
                            ToCell = chain[c + 1],
                            Dir = StepToDir(chain[c + 1] - chain[c]),
                            PlaceDoorHere = false
                        });
                    }
                    manifest.BypassLinks.Add(new BypassDoorLink
                    {
                        FromCell = chain[chain.Count - 1],
                        ToCell = endP.GridCell,
                        Dir = goals[foundGoal],
                        PlaceDoorHere = true
                    });

                    manifest.BypassCellCount += chain.Count;
                    builtLoops++;
                    carved = true;
                }
            }

            // Secondary side-room -> spine maintenance return cycle if pure spine-to-spine only carved 1 loop!
            if (builtLoops < desiredLoops && manifest.SideLinks.Count > 0)
            {
                for (int slIdx = 0; slIdx < manifest.SideLinks.Count && builtLoops < desiredLoops; slIdx++)
                {
                    SideDoorLink sl = manifest.SideLinks[slIdx];
                    Vector2Int sideCell = sl.ToSideCell;
                    Vector2Int hostSpineCell = sl.FromCell;

                    for (int spIdx = spineIndices.Count - 1; spIdx >= 0 && builtLoops < desiredLoops; spIdx--)
                    {
                        ChunkPlacement endP = manifest.Placements[spineIndices[spIdx]];
                        if (endP.GridCell == hostSpineCell || endP.Kind == ChunkKind.DoubleDoorThreshold) continue;

                        var sStarts = new List<(Vector2Int cell, CardinalDir outDir)>();
                        var sGoals = new Dictionary<Vector2Int, CardinalDir>();
                        for (int d = 0; d < 4; d++)
                        {
                            CardinalDir dir = allDirs[d];
                            if (dir != Opposite(sl.Dir) && !usedOpenings.Contains((sideCell, dir)))
                            {
                                Vector2Int sc = sideCell + DirToStep(dir);
                                if (sc.y >= 1 && !occupied.Contains(sc)) sStarts.Add((sc, dir));
                            }
                            if (dir != endP.Facing && dir != Opposite(endP.EntryDir) && !usedOpenings.Contains((endP.GridCell, dir)))
                            {
                                Vector2Int gc = endP.GridCell + DirToStep(dir);
                                if (gc.y >= 1 && !occupied.Contains(gc) && !sGoals.ContainsKey(gc)) sGoals[gc] = Opposite(dir);
                            }
                        }

                        if (sStarts.Count == 0 || sGoals.Count == 0) continue;

                        bool carved = false;
                        for (int s = 0; s < sStarts.Count && !carved; s++)
                        {
                            var (sCell, sDir) = sStarts[s];
                            var q = new Queue<Vector2Int>();
                            var prev = new Dictionary<Vector2Int, Vector2Int>();
                            var depth = new Dictionary<Vector2Int, int>();
                            q.Enqueue(sCell);
                            prev[sCell] = sideCell;
                            depth[sCell] = 1;

                            Vector2Int foundGoal = new Vector2Int(int.MinValue, 0);
                            while (q.Count > 0)
                            {
                                Vector2Int cur = q.Dequeue();
                                if (sGoals.ContainsKey(cur))
                                {
                                    foundGoal = cur;
                                    break;
                                }

                                int curD = depth[cur];
                                if (curD >= 8) continue;
                                for (int d = 0; d < 4; d++)
                                {
                                    Vector2Int nxt = cur + DirToStep(allDirs[d]);
                                    if (nxt.y < 1 || Math.Abs(nxt.x) > 10 || nxt.y > 15) continue;
                                    if (occupied.Contains(nxt) || prev.ContainsKey(nxt)) continue;
                                    prev[nxt] = cur;
                                    depth[nxt] = curD + 1;
                                    q.Enqueue(nxt);
                                }
                            }

                            if (foundGoal.x == int.MinValue) continue;

                            var chain = new List<Vector2Int>();
                            Vector2Int step = foundGoal;
                            while (step != sideCell)
                            {
                                chain.Add(step);
                                step = prev[step];
                            }
                            chain.Reverse();

                            float flankW = MinFlankShortcutWidthM + (float)rng.NextDouble() * (MaxFlankShortcutWidthM - MinFlankShortcutWidthM);
                            float flankH = MinFlankShortcutHeightM + (float)rng.NextDouble() * (MaxFlankShortcutHeightM - MinFlankShortcutHeightM);
                            for (int c = 0; c < chain.Count; c++)
                            {
                                Vector2Int cell = chain[c];
                                occupied.Add(cell);
                                CardinalDir inDir = c == 0 ? sDir : StepToDir(cell - chain[c - 1]);
                                CardinalDir outDir = c == chain.Count - 1 ? sGoals[foundGoal] : StepToDir(chain[c + 1] - cell);
                                ChunkPlacement bp = MakePlacement(
                                    ChunkKind.BypassCorridor, cell, inDir, outDir,
                                    flankW, flankH,
                                    isPivotBay: false, pivotBaySizeM: 0f,
                                    spineOrder: -2, bump: false, puddle: rng.NextDouble() < profile.HazardDensity * 0.6f, pipe: false);
                                bp.SpineDepthPct = endP.SpineDepthPct;
                                manifest.Placements.Add(bp);
                            }

                            if (!endP.IsPivotBay)
                            {
                                endP.IsPivotBay = true;
                                endP.PivotBaySizeM = ClampPivotSize(profile.PivotBaySizeM);
                                manifest.Placements[spineIndices[spIdx]] = endP;
                            }

                            usedOpenings.Add((sideCell, sDir));
                            usedOpenings.Add((endP.GridCell, Opposite(sGoals[foundGoal])));
                            manifest.BypassLinks.Add(new BypassDoorLink { FromCell = sideCell, ToCell = chain[0], Dir = sDir, PlaceDoorHere = true });
                            for (int c = 0; c < chain.Count - 1; c++)
                            {
                                manifest.BypassLinks.Add(new BypassDoorLink { FromCell = chain[c], ToCell = chain[c + 1], Dir = StepToDir(chain[c + 1] - chain[c]), PlaceDoorHere = false });
                            }
                            manifest.BypassLinks.Add(new BypassDoorLink { FromCell = chain[chain.Count - 1], ToCell = endP.GridCell, Dir = sGoals[foundGoal], PlaceDoorHere = true });
                            manifest.BypassCellCount += chain.Count;
                            builtLoops++;
                            carved = true;
                        }
                    }
                }
            }
        }

        private static ChunkKind[] BuildVariedSpinePlan(int spineCount, System.Random rng, SectorProfile profile)
        {
            List<ChunkKind> required;
            if (profile.Destination == BunkerDestination.PumpHouse)
            {
                required = new List<ChunkKind>
                {
                    ChunkKind.DoubleDoorThreshold,
                    ChunkKind.FloodedPipeTrench,
                    ChunkKind.JunctionBay,
                    rng.Next(2) == 0 ? ChunkKind.CornerBendLeft : ChunkKind.CornerBendRight,
                    ChunkKind.SlopedRampHall,
                    ChunkKind.FloodedPipeTrench,
                    ChunkKind.LowPipeGallery,
                    ChunkKind.DoubleDoorThreshold,
                    ChunkKind.JunctionBay
                };
            }
            else if (profile.Destination == BunkerDestination.ReactorAnnex)
            {
                required = new List<ChunkKind>
                {
                    ChunkKind.DoubleDoorThreshold,
                    ChunkKind.CornerBendRight,
                    ChunkKind.OctagonalTurbineChamber,
                    ChunkKind.LowPipeGallery,
                    ChunkKind.CornerBendLeft,
                    ChunkKind.JunctionBay,
                    ChunkKind.CatwalkOverlookBay,
                    ChunkKind.DoubleDoorThreshold,
                    ChunkKind.ShelvingSlalom
                };
            }
            else
            {
                required = new List<ChunkKind>
                {
                    ChunkKind.DoubleDoorThreshold,
                    ChunkKind.ShelvingSlalom,
                    rng.Next(2) == 0 ? ChunkKind.CornerBendLeft : ChunkKind.CornerBendRight,
                    ChunkKind.JunctionBay,
                    ChunkKind.LowPipeGallery,
                    ChunkKind.SlopedRampHall,
                    ChunkKind.DoubleDoorThreshold,
                    rng.Next(2) == 0 ? ChunkKind.CornerBendRight : ChunkKind.CornerBendLeft,
                    ChunkKind.SpineStraight
                };
            }

            while (required.Count > spineCount)
            {
                required.RemoveAt(required.Count - 1);
            }

            for (int attempt = 0; attempt < 28; attempt++)
            {
                var arr = new ChunkKind[spineCount];
                var bag = new List<ChunkKind>(required);
                for (int i = bag.Count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (bag[i], bag[j]) = (bag[j], bag[i]);
                }

                // Slot 0 must be a clean straight or ManualDoubleDoor threshold immediately off the staging vestibule
                int firstSafe = bag.FindIndex(k => k == ChunkKind.DoubleDoorThreshold || k == ChunkKind.SpineStraight || k == ChunkKind.JunctionBay);
                if (firstSafe > 0) (bag[0], bag[firstSafe]) = (bag[firstSafe], bag[0]);

                bool ok = true;
                for (int i = 0; i < spineCount; i++)
                {
                    arr[i] = bag[i];
                    if (i > 0 && arr[i] == arr[i - 1])
                    {
                        ok = false;
                        break;
                    }
                    if (i > 0 && IsCorner(arr[i]) && IsCorner(arr[i - 1]))
                    {
                        ok = false;
                        break;
                    }
                }

                if (ok) return arr;
            }

            var safe = new ChunkKind[spineCount];
            ChunkKind[] fallbackSeq =
            {
                ChunkKind.DoubleDoorThreshold,
                ChunkKind.ShelvingSlalom,
                ChunkKind.CornerBendRight,
                ChunkKind.JunctionBay,
                ChunkKind.LowPipeGallery,
                ChunkKind.DoubleDoorThreshold,
                ChunkKind.CornerBendLeft,
                ChunkKind.OctagonalTurbineChamber,
                ChunkKind.SpineStraight
            };
            for (int i = 0; i < spineCount; i++) safe[i] = fallbackSeq[i % fallbackSeq.Length];
            return safe;
        }

        // =====================================================================
        // STAGE 3: GEIGER HUNTER VENTNODE GRAPH & ANTI-SPAWN-CAMP INVARIANTS
        // =====================================================================
        private static void PopulateVentNetwork(LayoutManifest manifest, HashSet<Vector2Int> occupied, System.Random rng)
        {
            manifest.Vents.Clear();
            manifest.StartingVentId = -1;
            manifest.StartingVentEuclideanDistM = 0f;
            manifest.StartingVentPathDistM = 0f;

            var doorOpenings = new HashSet<(Vector2Int, CardinalDir)>();
            for (int i = 0; i < manifest.SideLinks.Count; i++)
            {
                doorOpenings.Add((manifest.SideLinks[i].FromCell, manifest.SideLinks[i].Dir));
                doorOpenings.Add((manifest.SideLinks[i].ToSideCell, Opposite(manifest.SideLinks[i].Dir)));
            }
            for (int i = 0; i < manifest.BypassLinks.Count; i++)
            {
                doorOpenings.Add((manifest.BypassLinks[i].FromCell, manifest.BypassLinks[i].Dir));
                doorOpenings.Add((manifest.BypassLinks[i].ToCell, Opposite(manifest.BypassLinks[i].Dir)));
            }

            // Compute cumulative path distance along spine for every spine cell
            var cellPathDist = new Dictionary<Vector2Int, float>();
            var spineOrdered = new List<ChunkPlacement>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                if (manifest.Placements[i].SpineOrderIndex >= 0) spineOrdered.Add(manifest.Placements[i]);
            }
            spineOrdered.Sort((a, b) => a.SpineOrderIndex.CompareTo(b.SpineOrderIndex));

            float accum = 3.0f; // from Entry Blast Door z=-4.5 to StartAirlock center z=-1.5
            for (int i = 0; i < spineOrdered.Count; i++)
            {
                if (i > 0)
                {
                    accum += Vector3.Distance(
                        CellToWorldCenter(spineOrdered[i - 1].GridCell),
                        CellToWorldCenter(spineOrdered[i].GridCell));
                }
                cellPathDist[spineOrdered[i].GridCell] = accum;
            }

            Vector3 entryPos = EntryBlastDoorWorldPos;
            var candidates = new List<(ChunkPlacement p, CardinalDir wallSide, bool startEligible, float euclidDist, float pathDist)>();

            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                if (p.Kind == ChunkKind.StartAirlock || p.Kind == ChunkKind.DoubleDoorThreshold) continue;

                // Include spine hubs, side rooms, flanking loops, AND ContainmentRoom in the connected VentNode graph!
                CardinalDir[] checks = p.Kind == ChunkKind.ContainmentRoom
                    ? new[] { TurnLeft(p.Facing), TurnRight(p.Facing) }
                    : new[] { TurnRight(p.Facing), TurnLeft(p.Facing), Opposite(p.Facing) };

                CardinalDir chosen = TurnRight(p.Facing);
                bool foundWall = false;
                for (int c = 0; c < checks.Length; c++)
                {
                    CardinalDir d = checks[c];
                    if (d == Opposite(p.EntryDir) || d == p.Facing) continue;
                    if (doorOpenings.Contains((p.GridCell, d))) continue;
                    if (!occupied.Contains(p.GridCell + DirToStep(d)) || p.Kind == ChunkKind.ContainmentRoom)
                    {
                        chosen = d;
                        foundWall = true;
                        break;
                    }
                }

                Vector3 worldPos = CellToWorldCenter(p.GridCell);
                if (p.Kind == ChunkKind.ContainmentRoom)
                {
                    worldPos += DirToWorld(p.Facing) * 2.0f;
                }

                float euclid = Vector3.Distance(new Vector3(worldPos.x, 0f, worldPos.z), entryPos);
                float pathD = cellPathDist.TryGetValue(p.GridCell, out float pd) ? pd : euclid + 4.0f;

                // Giant Breakable Starting Vent Grate MUST be >= 22.0m Euclidean AND >= 22.0m path distance from Entry!
                bool startEligible = foundWall &&
                                     p.SpineOrderIndex >= 3 &&
                                     p.Kind != ChunkKind.ContainmentRoom &&
                                     euclid >= MinStartingGrateDistM &&
                                     pathD >= MinStartingGrateDistM;

                candidates.Add((p, chosen, startEligible, euclid, pathD));
            }

            // Target 6-9 vents (higher density in Reactor Annex) covering spine, side rooms, flanks & containment
            int maxVents = manifest.Profile.Destination == BunkerDestination.ReactorAnnex ? 9 : 7;
            int startingVentId = -1;
            float bestStartDelta = float.MaxValue;
            int farthestEligibleId = -1;
            float farthestEuclid = -1f;

            // Prioritize: (1) start-eligible spine cells, (2) junctions/side rooms/flanks, (3) containment
            candidates.Sort((a, b) =>
            {
                int pa = a.startEligible ? 0 : (a.p.IsPivotBay || a.p.SpineOrderIndex < 0 ? 1 : 2);
                int pb = b.startEligible ? 0 : (b.p.IsPivotBay || b.p.SpineOrderIndex < 0 ? 1 : 2);
                if (pa != pb) return pa.CompareTo(pb);
                return b.euclidDist.CompareTo(a.euclidDist);
            });

            var placedCells = new HashSet<Vector2Int>();
            for (int i = 0; i < candidates.Count && manifest.Vents.Count < maxVents; i++)
            {
                var c = candidates[i];
                if (!placedCells.Add(c.p.GridCell)) continue;
                // Keep all non-flank vents safely outside the <18m Entry Safe Zone whenever enough deep cells exist
                if (c.euclidDist < 18.0f && candidates.Count > 5 && c.p.SpineOrderIndex >= 0) continue;

                int vid = manifest.Vents.Count;
                Vector3 wp = CellToWorldCenter(c.p.GridCell);
                if (c.p.Kind == ChunkKind.ContainmentRoom) wp += DirToWorld(c.p.Facing) * 2.0f;
                bool isCeiling = c.p.Kind == ChunkKind.ContainmentRoom ||
                                 c.p.SpineOrderIndex < 0 ||
                                 occupied.Contains(c.p.GridCell + DirToStep(c.wallSide));

                manifest.Vents.Add(new VentSpec
                {
                    VentId = vid,
                    GridCell = c.p.GridCell,
                    WallSide = c.wallSide,
                    IsStartingBreakableGrate = false,
                    IsCeilingVent = isCeiling && !c.startEligible,
                    SpineDepthPct = Mathf.Clamp01(c.p.SpineDepthPct >= 0f ? c.p.SpineDepthPct : c.pathDist / Math.Max(1f, manifest.TotalSpineLengthM)),
                    WorldPosition = wp + Vector3.up * (isCeiling ? c.p.ClearHeightM - 0.08f : 0f),
                    EuclideanDistFromEntryM = c.euclidDist,
                    PathDistFromEntryM = c.pathDist,
                    NeighborVentIds = new List<int>()
                });

                if (c.startEligible)
                {
                    float delta = Math.Abs(c.euclidDist - 26.0f);
                    if (delta < bestStartDelta)
                    {
                        bestStartDelta = delta;
                        startingVentId = vid;
                    }
                    if (c.euclidDist > farthestEuclid)
                    {
                        farthestEuclid = c.euclidDist;
                        farthestEligibleId = vid;
                    }
                }
            }

            if (startingVentId < 0) startingVentId = farthestEligibleId;

            if (startingVentId >= 0)
            {
                VentSpec sv = manifest.Vents[startingVentId];
                sv.IsStartingBreakableGrate = true;
                sv.IsCeilingVent = false;
                manifest.Vents[startingVentId] = sv;
                manifest.StartingVentId = startingVentId;
                manifest.StartingVentEuclideanDistM = sv.EuclideanDistFromEntryM;
                manifest.StartingVentPathDistM = sv.PathDistFromEntryM;
            }

            // Build guaranteed 100% connected adjacency graph (chain sorted by depth + nearest cross-links!)
            int vc = manifest.Vents.Count;
            if (vc >= 2)
            {
                // 1) Order indices by SpineDepthPct and connect consecutive nodes so graph is GUARANTEED 1 connected component!
                var depthOrder = new List<int>(vc);
                for (int i = 0; i < vc; i++) depthOrder.Add(i);
                depthOrder.Sort((a, b) => manifest.Vents[a].SpineDepthPct.CompareTo(manifest.Vents[b].SpineDepthPct));
                for (int i = 0; i < vc - 1; i++)
                {
                    LinkVentsUndirected(manifest.Vents, depthOrder[i], depthOrder[i + 1]);
                }

                // 2) Add nearest geometric neighbors (up to degree 3) for rich flanking vent loops
                for (int i = 0; i < vc; i++)
                {
                    var dists = new List<(int id, float d)>(vc - 1);
                    for (int j = 0; j < vc; j++)
                    {
                        if (i == j) continue;
                        Vector2 delta = manifest.Vents[j].GridCell - manifest.Vents[i].GridCell;
                        dists.Add((j, delta.sqrMagnitude));
                    }

                    dists.Sort((a, b) => a.d.CompareTo(b.d));
                    int addCount = Math.Min(2, dists.Count);
                    for (int k = 0; k < addCount; k++)
                    {
                        LinkVentsUndirected(manifest.Vents, i, dists[k].id);
                    }
                }
            }

            manifest.VentGraphConnected = CheckVentGraphConnected(manifest.Vents);
            manifest.HasValidReemergePair = CheckHasValidReemergePair(manifest.Vents, HunterMinReemergeDistM);
            _ = rng; // kept for future deterministic vent quirk hooks without breaking signature
        }

        private static void LinkVentsUndirected(List<VentSpec> vents, int a, int b)
        {
            if (a == b || a < 0 || b < 0 || a >= vents.Count || b >= vents.Count) return;
            if (!vents[a].NeighborVentIds.Contains(b)) vents[a].NeighborVentIds.Add(b);
            if (!vents[b].NeighborVentIds.Contains(a)) vents[b].NeighborVentIds.Add(a);
        }

        // =====================================================================
        // STAGE 4: NO-PROP EXCLUSION VOLUMES (DOLLY SWEEP, PIVOTS, DOORS)
        // =====================================================================
        private static void BuildExclusionVolumes(LayoutManifest manifest)
        {
            manifest.ExclusionVolumes.Clear();

            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                Vector3 wc = CellToWorldCenter(p.GridCell);
                float h = p.ClearHeightM;

                if (p.Kind == ChunkKind.StartAirlock)
                {
                    manifest.ExclusionVolumes.Add(new ExclusionVolume(
                        ExclusionVolumeKind.StagingVestibule,
                        new Bounds(wc + Vector3.up * (h * 0.5f), new Vector3(p.ClearWidthM, h, p.PivotBaySizeM)),
                        "StartAirlock_Vestibule"));
                    // Entry Blast Door swing/slide clearance at z = -4.5
                    manifest.ExclusionVolumes.Add(new ExclusionVolume(
                        ExclusionVolumeKind.DoorSwingArc,
                        new Bounds(new Vector3(0f, 1.5f, EntryBlastDoorZ), new Vector3(4.4f, 3.0f, 2.2f)),
                        "EntryBlastDoor_Clearance"));
                    continue;
                }

                if (p.Kind == ChunkKind.ContainmentRoom)
                {
                    Vector3 rc = wc + DirToWorld(p.Facing) * 2.0f;
                    Vector3 doorPos = rc - DirToWorld(p.Facing) * 5.0f;
                    manifest.ExclusionVolumes.Add(new ExclusionVolume(
                        ExclusionVolumeKind.DoorSwingArc,
                        new Bounds(doorPos + Vector3.up * 1.5f, new Vector3(4.4f, 3.0f, 2.4f)),
                        "ContainmentBlastDoor_Clearance"));
                    manifest.ExclusionVolumes.Add(new ExclusionVolume(
                        ExclusionVolumeKind.PivotBay,
                        new Bounds(rc + Vector3.up * (h * 0.5f), new Vector3(4.2f, h, 4.6f)),
                        "ContainmentCradle_Clearance"));
                    continue;
                }

                if (p.SpineOrderIndex < 0) continue; // side rooms & foot-only flanks reserve doorways below

                // 1. Pivot Bay clear floor box (2.90-3.20m square)
                if (p.IsPivotBay && p.PivotBaySizeM >= MinPivotBaySizeM)
                {
                    manifest.ExclusionVolumes.Add(new ExclusionVolume(
                        ExclusionVolumeKind.PivotBay,
                        new Bounds(wc + Vector3.up * (h * 0.5f), new Vector3(p.PivotBaySizeM, h, p.PivotBaySizeM)),
                        $"PivotBay_{p.SpineOrderIndex}_{p.GridCell.x}_{p.GridCell.y}"));
                }

                // 2. Full swept corridor arms (incoming half + outgoing half -> covers straight AND 90-deg L-turn sweeps!)
                Vector3 inArmDir = -DirToWorld(p.EntryDir);
                Vector3 outArmDir = DirToWorld(p.Facing);
                AddCorridorArmExclusion(manifest.ExclusionVolumes, wc, inArmDir, p.ClearWidthM, h, $"SpineIn_{p.SpineOrderIndex}");
                AddCorridorArmExclusion(manifest.ExclusionVolumes, wc, outArmDir, p.ClearWidthM, h, $"SpineOut_{p.SpineOrderIndex}");

                // 3. ManualDoubleDoor swing arc volume on threshold cells
                if (p.Kind == ChunkKind.DoubleDoorThreshold)
                {
                    manifest.ExclusionVolumes.Add(new ExclusionVolume(
                        ExclusionVolumeKind.DoorSwingArc,
                        new Bounds(wc + Vector3.up * 1.3f, new Vector3(2.2f, 2.6f, 2.2f)),
                        $"ManualDoubleDoor_Arc_{p.SpineOrderIndex}"));
                }
            }

            // Side room & flanking loop door swing arcs
            for (int i = 0; i < manifest.SideLinks.Count; i++)
            {
                SideDoorLink sl = manifest.SideLinks[i];
                Vector3 doorPos = CellToWorldCenter(sl.FromCell) + DirToWorld(sl.Dir) * (CellSizeM * 0.5f);
                manifest.ExclusionVolumes.Add(new ExclusionVolume(
                    ExclusionVolumeKind.DoorSwingArc,
                    new Bounds(doorPos + Vector3.up * 1.3f, new Vector3(1.8f, 2.6f, 1.8f)),
                    $"SideDoor_Arc_{i}"));
            }

            for (int i = 0; i < manifest.BypassLinks.Count; i++)
            {
                BypassDoorLink bl = manifest.BypassLinks[i];
                if (!bl.PlaceDoorHere) continue;
                Vector3 doorPos = CellToWorldCenter(bl.FromCell) + DirToWorld(bl.Dir) * (CellSizeM * 0.5f);
                manifest.ExclusionVolumes.Add(new ExclusionVolume(
                    ExclusionVolumeKind.DoorSwingArc,
                    new Bounds(doorPos + Vector3.up * 1.1f, new Vector3(1.6f, 2.2f, 1.6f)),
                    $"FlankDoor_Arc_{i}"));
            }
        }

        private static void AddCorridorArmExclusion(
            List<ExclusionVolume> list, Vector3 cellCenter, Vector3 armDir, float clearWidthM, float heightM, string label)
        {
            // Spans from cell center (plus half-width behind center for full corner sweep) out to cell boundary (3.0m)
            float halfW = clearWidthM * 0.5f;
            float armLen = (CellSizeM * 0.5f) + halfW;
            Vector3 center = cellCenter + armDir * ((CellSizeM * 0.5f - halfW) * 0.5f) + Vector3.up * (heightM * 0.5f);
            bool alongZ = Math.Abs(armDir.z) > 0.5f;
            Vector3 size = alongZ ? new Vector3(clearWidthM, heightM, armLen) : new Vector3(armLen, heightM, clearWidthM);
            list.Add(new ExclusionVolume(ExclusionVolumeKind.DollySpineCorridor, new Bounds(center, size), label));
        }

        private static void RebuildSpineWaypointsAndDepths(LayoutManifest manifest)
        {
            var ordered = new List<(int idx, ChunkPlacement p)>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                if (manifest.Placements[i].SpineOrderIndex >= 0) ordered.Add((i, manifest.Placements[i]));
            }

            ordered.Sort((a, b) => a.p.SpineOrderIndex.CompareTo(b.p.SpineOrderIndex));
            manifest.SpineWaypoints.Clear();

            var cumulative = new List<float>(ordered.Count);
            float totalLen = 0f;
            for (int i = 0; i < ordered.Count; i++)
            {
                Vector3 wp = CellToWorldCenter(ordered[i].p.GridCell);
                if (ordered[i].p.Kind == ChunkKind.ContainmentRoom)
                {
                    wp += DirToWorld(ordered[i].p.Facing) * 2.0f;
                }

                manifest.SpineWaypoints.Add(wp);
                if (i > 0) totalLen += Vector3.Distance(manifest.SpineWaypoints[i - 1], wp);
                cumulative.Add(totalLen);
            }

            float safeTotal = Math.Max(1f, totalLen);
            manifest.TotalSpineLengthM = totalLen + 8.0f; // includes entry blast door approach + containment interior

            // Bake SpineDepthPct (0.0 -> 1.0) onto every spine ChunkPlacement
            for (int i = 0; i < ordered.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[ordered[i].idx];
                p.SpineDepthPct = Mathf.Clamp01(cumulative[i] / safeTotal);
                manifest.Placements[ordered[i].idx] = p;
            }

            // Compute exact 35% spine progress world marker for Geiger Hunter awakening invariant
            float targetDist = safeTotal * HunterAwakenPathDepthFrac;
            Vector3 marker = manifest.SpineWaypoints.Count > 0 ? manifest.SpineWaypoints[0] : Vector3.zero;
            for (int i = 1; i < manifest.SpineWaypoints.Count; i++)
            {
                if (cumulative[i] >= targetDist)
                {
                    float seg = Math.Max(0.01f, cumulative[i] - cumulative[i - 1]);
                    float frac = Mathf.Clamp01((targetDist - cumulative[i - 1]) / seg);
                    marker = Vector3.Lerp(manifest.SpineWaypoints[i - 1], manifest.SpineWaypoints[i], frac);
                    break;
                }
            }
            manifest.AwakenDepth35WorldPos = marker;
        }

        private static LayoutManifest BuildFallbackLinearLayout(int sectorIndex, int spineCount, int seed, SectorProfile profile)
        {
            spineCount = Math.Max(5, spineCount);
            var manifest = new LayoutManifest
            {
                Seed = seed,
                EffectiveSeed = seed,
                SectorIndex = sectorIndex,
                FallbackUsed = true,
                Profile = profile,
                Modifier = PickSectorModifier(sectorIndex, seed),
                HasValidSpinePath = true,
                MinDoorwayWidthM = DoubleDoorClearWidthM,
                AwakenDepthFraction = HunterAwakenPathDepthFrac,
                HasGuaranteedCanteen = true,
                HasGuaranteedCoolantPatch = true,
                HasGuaranteedLeakingPipe = true
            };

            float corridorW = ClampCorridorWidth((profile.CorridorWidthMinM + profile.CorridorWidthMaxM) * 0.5f);
            float ceilingH = ClampHeight(profile.CeilingHeightM);
            float pivotSize = ClampPivotSize(profile.PivotBaySizeM);

            Vector2Int c = Vector2Int.zero;
            manifest.Placements.Add(MakePlacement(
                ChunkKind.StartAirlock, c, CardinalDir.North, CardinalDir.North,
                3.40f, ceilingH, isPivotBay: true, pivotBaySizeM: 3.40f, spineOrder: 0, bump: false, puddle: false, pipe: false));

            ChunkKind[] linear =
            {
                ChunkKind.DoubleDoorThreshold,
                ChunkKind.ShelvingSlalom,
                ChunkKind.JunctionBay,
                ChunkKind.LowPipeGallery,
                ChunkKind.DoubleDoorThreshold,
                ChunkKind.FloodedPipeTrench,
                ChunkKind.SpineStraight
            };

            int dd = 0;
            var spineIndices = new List<int>(spineCount);
            var occ = new HashSet<Vector2Int> { c };

            for (int i = 0; i < spineCount; i++)
            {
                c += Vector2Int.up;
                ChunkKind k = linear[i % linear.Length];
                if (k == ChunkKind.DoubleDoorThreshold) dd++;
                bool isPivot = IsNaturallyPivotBay(k);
                float w = k == ChunkKind.DoubleDoorThreshold ? Math.Max(DoubleDoorFrameWidthM, corridorW) : corridorW;
                float h = k == ChunkKind.LowPipeGallery ? 2.28f : ceilingH;
                occ.Add(c);
                spineIndices.Add(manifest.Placements.Count);
                manifest.Placements.Add(MakePlacement(
                    k, c, CardinalDir.North, CardinalDir.North,
                    w, h, isPivotBay: isPivot, pivotBaySizeM: isPivot ? pivotSize : 0f,
                    spineOrder: i + 1, bump: i == 1, puddle: i == 2, pipe: i == 3));
            }

            c += Vector2Int.up;
            occ.Add(c);
            occ.Add(c + Vector2Int.left);
            occ.Add(c + Vector2Int.right);
            occ.Add(c + Vector2Int.up);
            occ.Add(c + Vector2Int.up + Vector2Int.left);
            occ.Add(c + Vector2Int.up + Vector2Int.right);
            manifest.Placements.Add(MakePlacement(
                ChunkKind.ContainmentRoom, c, CardinalDir.North, CardinalDir.North,
                10.0f, DefaultContainmentCeilingHeightM, isPivotBay: true, pivotBaySizeM: 10.0f, spineOrder: spineCount + 1, bump: false, puddle: false, pipe: false));

            manifest.SpineChunkCount = spineCount;
            manifest.DoubleDoorCount = dd;
            RebuildSpineWaypointsAndDepths(manifest);

            var rng = new System.Random(seed == 0 ? 198601 : seed);
            AttachSideRooms(manifest, spineIndices, occ, Math.Max(3, profile.MinSideRooms), Math.Max(4, profile.MaxSideRooms), profile, rng);
            TryBuildFlankingLoops(manifest, spineIndices, occ, profile, rng);
            AssignDepartmentsAndStencils(manifest, rng);
            PopulateVentNetwork(manifest, occ, rng);
            BuildExclusionVolumes(manifest);

            int pbCount = 0;
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                if (manifest.Placements[i].SpineOrderIndex > 0 && manifest.Placements[i].Kind != ChunkKind.ContainmentRoom && manifest.Placements[i].IsPivotBay) pbCount++;
            }
            manifest.PivotBayCount = pbCount;
            return manifest;
        }

        // =====================================================================
        // STAGE 6: AUTOMATED POST-GENERATION VERIFICATION PASS (ValidateBunker)
        // =====================================================================
        public static bool Validate(LayoutManifest manifest) => ValidateBunker(manifest, out _);

        public static bool ValidateBunker(LayoutManifest manifest, out List<string> issues)
        {
            issues = new List<string>();
            if (manifest == null)
            {
                issues.Add("Manifest is null.");
                return false;
            }

            manifest.ValidationIssues.Clear();

            if (!manifest.HasValidSpinePath || manifest.Placements.Count < 4)
            {
                issues.Add("Invalid spine path or insufficient placements.");
            }

            if (manifest.MinDoorwayWidthM < DoubleDoorClearWidthM - 0.005f)
            {
                issues.Add($"MinDoorwayWidthM {manifest.MinDoorwayWidthM:0.00}m < {DoubleDoorClearWidthM:0.00}m.");
            }

            if (manifest.DoubleDoorCount < 1)
            {
                issues.Add("Critical spine has 0 ManualDoubleDoor thresholds.");
            }

            if (manifest.SideRoomCount < 2)
            {
                issues.Add($"SideRoomCount {manifest.SideRoomCount} < 2.");
            }

            if (!manifest.HasGuaranteedLeakingPipe || !manifest.HasGuaranteedCanteen || !manifest.HasGuaranteedCoolantPatch)
            {
                issues.Add("Missing guaranteed survival item/pipe.");
            }

            // 1. Check unique cells, corridor widths, pivot bays, flanking shortcuts, and ceiling heights!
            var uniqueCells = new HashSet<Vector2Int>();
            var spineCells = new List<ChunkPlacement>();
            bool foundStart = false;
            bool foundContainment = false;

            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                if (!uniqueCells.Add(p.GridCell))
                {
                    issues.Add($"Duplicate overlapping cell {p.GridCell}.");
                }

                if (p.Kind == ChunkKind.StartAirlock)
                {
                    foundStart = true;
                    if (p.ClearWidthM < MinStagingVestibuleWidthM - 0.01f || p.PivotBaySizeM < MinStagingVestibuleLengthM - 0.01f)
                        issues.Add($"Staging vestibule too small: {p.ClearWidthM:0.00}x{p.PivotBaySizeM:0.00}m.");
                    if (p.ClearHeightM < MinCorridorCeilingHeightM - 0.01f || p.ClearHeightM > MaxCorridorCeilingHeightM + 0.01f)
                        issues.Add($"StartAirlock ceiling {p.ClearHeightM:0.00}m outside [2.25, 2.45]m.");
                }
                else if (p.Kind == ChunkKind.ContainmentRoom)
                {
                    foundContainment = true;
                    if (p.ClearHeightM < MinContainmentCeilingHeightM - 0.01f || p.ClearHeightM > MaxContainmentCeilingHeightM + 0.01f)
                        issues.Add($"ContainmentRoom ceiling {p.ClearHeightM:0.00}m outside [3.60, 4.20]m.");
                }
                else if (p.Kind == ChunkKind.BypassCorridor)
                {
                    // Foot-only flanking shortcut: passes 0.86m EOD-7 (1.60m tall), physically blocks 1.10m x 2.20m dolly!
                    if (p.ClearWidthM < MinFlankShortcutWidthM - 0.01f || p.ClearWidthM > MaxFlankShortcutWidthM + 0.01f)
                        issues.Add($"Flank shortcut width {p.ClearWidthM:0.00}m outside [1.15, 1.35]m.");
                    if (p.ClearHeightM < MinFlankShortcutHeightM - 0.01f || p.ClearHeightM > MaxFlankShortcutHeightM + 0.01f)
                        issues.Add($"Flank shortcut height {p.ClearHeightM:0.00}m outside [1.95, 2.20]m.");
                }
                else if (p.SpineOrderIndex < 0)
                {
                    // Side / departmental room: 2.40-2.65m ceiling
                    if (p.ClearHeightM < MinSideRoomCeilingHeightM - 0.01f || p.ClearHeightM > MaxSideRoomCeilingHeightM + 0.01f)
                        issues.Add($"Side room {p.Kind} ceiling {p.ClearHeightM:0.00}m outside [2.40, 2.65]m.");
                }
                else
                {
                    // Critical Dolly Spine chunk: 1.85-2.20m width, 2.25-2.45m structural ceiling, >= 1.95m duct clearance
                    if (p.ClearWidthM < MinStraightCorridorWidthM - 0.01f || p.ClearWidthM > MaxStraightCorridorWidthM + 0.01f)
                        issues.Add($"Spine {p.Kind} width {p.ClearWidthM:0.00}m outside [1.85, 2.20]m.");
                    if (p.ClearHeightM < MinCorridorCeilingHeightM - 0.01f || p.ClearHeightM > MaxCorridorCeilingHeightM + 0.01f)
                        issues.Add($"Spine {p.Kind} ceiling {p.ClearHeightM:0.00}m outside [2.25, 2.45]m.");
                    if (p.OverheadDuctClearM > 0.01f && p.OverheadDuctClearM < OverheadDuctClearMinM - 0.01f)
                        issues.Add($"Spine {p.Kind} duct clearance {p.OverheadDuctClearM:0.00}m < 1.95m.");
                    if (p.IsPivotBay && (p.PivotBaySizeM < MinTurningPocketM - 0.01f || p.PivotBaySizeM > MaxPivotBaySizeM + 0.01f))
                        issues.Add($"Pivot bay {p.Kind} size {p.PivotBaySizeM:0.00}m outside [2.46, 3.20]m.");
                }

                if (p.SpineOrderIndex >= 0) spineCells.Add(p);
            }

            if (!foundStart || !foundContainment)
            {
                issues.Add("Missing StartAirlock or ContainmentRoom.");
            }

            // 2. Verify Critical Spine contiguity (every consecutive spine cell is grid-adjacent!)
            spineCells.Sort((a, b) => a.SpineOrderIndex.CompareTo(b.SpineOrderIndex));
            for (int i = 1; i < spineCells.Count; i++)
            {
                Vector2Int diff = spineCells[i].GridCell - spineCells[i - 1].GridCell;
                if (Math.Abs(diff.x) + Math.Abs(diff.y) != 1)
                {
                    issues.Add($"Spine discontinuity between {spineCells[i - 1].GridCell} and {spineCells[i].GridCell}.");
                }
            }

            // 3. Verify Geiger Hunter VentNode Graph & Anti-Spawn-Camp Invariants
            if (manifest.Vents.Count < 4)
            {
                issues.Add($"VentNode count {manifest.Vents.Count} < 4.");
            }

            if (manifest.StartingVentId < 0 || manifest.StartingVentId >= manifest.Vents.Count)
            {
                issues.Add("No starting Giant Breakable Vent Grate assigned.");
            }
            else
            {
                VentSpec sv = manifest.Vents[manifest.StartingVentId];
                if (sv.EuclideanDistFromEntryM < MinStartingGrateDistM - 0.05f || sv.PathDistFromEntryM < MinStartingGrateDistM - 0.05f)
                {
                    issues.Add($"Starting vent grate too close to Entry: euclid={sv.EuclideanDistFromEntryM:0.0}m, path={sv.PathDistFromEntryM:0.0}m (< 22.0m).");
                }
            }

            if (!CheckVentGraphConnected(manifest.Vents))
            {
                issues.Add("VentNode graph is disconnected.");
            }

            if (!CheckHasValidReemergePair(manifest.Vents, HunterMinReemergeDistM))
            {
                issues.Add("VentNode graph lacks any pair separated by >= 14.0m.");
            }

            // 4. Phase 2 Hybrid Bunker Invariants: 7/7 Departments, >= 2 Cycles, Dual-Footprint BFS (Player + Dolly)!
            EvaluateGraphCyclesAndDepartments(manifest, out int cycleCount, out bool allDepts, out bool playerBfsOk, out bool dollyBfsOk);
            manifest.CycleCount = cycleCount;
            manifest.AllDepartmentsPresent = allDepts;
            manifest.PlayerBfsReachable = playerBfsOk;
            manifest.DollyBfsReachable = dollyBfsOk;

            if (!allDepts) issues.Add("Missing one or more of the 7 mandatory Soviet departments.");
            if (cycleCount < 2) issues.Add($"CycleCount {cycleCount} < 2 (requires >= 1 primary loop + >= 1 flank cycle).");
            if (!playerBfsOk) issues.Add("Player footprint (r=0.43m) BFS reachability failed.");
            if (!dollyBfsOk) issues.Add("Dolly footprint (r=0.95m + 2.46m pockets) BFS reachability failed.");

            manifest.ValidationIssues.AddRange(issues);
            return issues.Count == 0;
        }

        private static void AssignDepartmentsAndStencils(LayoutManifest manifest, System.Random rng)
        {
            BunkerDepartment[] mandatoryOps =
            {
                BunkerDepartment.SecurityCheckpoint,
                BunkerDepartment.FilterVentPlant,
                BunkerDepartment.PowerDieselBay,
                BunkerDepartment.CommsControl,
                BunkerDepartment.StorageWorkshop
            };

            // Assign fixed endpoints & flank crawlways first
            var deptSlotIndices = new List<int>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                if (p.Kind == ChunkKind.StartAirlock)
                {
                    p.Department = BunkerDepartment.AirlockEntry;
                    p.BayStencilCode = "СЕКТОР-01 // ШЛЮЗ";
                }
                else if (p.Kind == ChunkKind.ContainmentRoom)
                {
                    p.Department = BunkerDepartment.ContainmentRoom;
                    p.BayStencilCode = "ОТСЕК-99 // РЕАКТОР";
                }
                else if (p.Kind == ChunkKind.BypassCorridor)
                {
                    p.Department = BunkerDepartment.FlankMaintenance;
                    p.BayStencilCode = "ТЕХ-ХОД";
                }
                else
                {
                    p.Department = BunkerDepartment.CorridorSpine;
                    p.BayStencilCode = $"ОТСЕК-{Mathf.Max(1, p.SpineOrderIndex):00}";
                    deptSlotIndices.Add(i);
                }

                manifest.Placements[i] = p;
            }

            // Guarantee SecurityCheckpoint is near Entry (slot 0), then distribute remaining 4 operational departments
            // across side rooms & spine hubs so 100% of seeds contain all 7 mandatory departments!
            deptSlotIndices.Sort((a, b) =>
            {
                ChunkPlacement pa = manifest.Placements[a];
                ChunkPlacement pb = manifest.Placements[b];
                // Put side rooms & pivot bays first after the first spine cell
                int sa = pa.SpineOrderIndex == 1 ? 0 : (pa.SpineOrderIndex < 0 ? 1 : (pa.IsPivotBay ? 2 : 3));
                int sb = pb.SpineOrderIndex == 1 ? 0 : (pb.SpineOrderIndex < 0 ? 1 : (pb.IsPivotBay ? 2 : 3));
                if (sa != sb) return sa.CompareTo(sb);
                return pa.SpineOrderIndex.CompareTo(pb.SpineOrderIndex);
            });

            for (int d = 0; d < mandatoryOps.Length && d < deptSlotIndices.Count; d++)
            {
                int idx = deptSlotIndices[d];
                ChunkPlacement p = manifest.Placements[idx];
                p.Department = mandatoryOps[d];
                p.BayStencilCode = FormatDepartmentStencil(mandatoryOps[d], d + 1);
                manifest.Placements[idx] = p;
            }
            _ = rng;
        }

        private static string FormatDepartmentStencil(BunkerDepartment dept, int num) => dept switch
        {
            BunkerDepartment.SecurityCheckpoint => $"ОТСЕК-0{num} // КПП",
            BunkerDepartment.FilterVentPlant => $"ОТСЕК-0{num} // ФВУ",
            BunkerDepartment.PowerDieselBay => $"ОТСЕК-0{num} // ДЭС",
            BunkerDepartment.CommsControl => $"ОТСЕК-0{num} // СВЯЗЬ",
            BunkerDepartment.StorageWorkshop => $"ОТСЕК-0{num} // СКЛАД",
            _ => $"ОТСЕК-0{num}"
        };

        private static void EvaluateGraphCyclesAndDepartments(
            LayoutManifest manifest,
            out int cycleCount,
            out bool allDeptsPresent,
            out bool playerBfsOk,
            out bool dollyBfsOk)
        {
            var depts = new HashSet<BunkerDepartment>();
            var cellToPlacement = new Dictionary<Vector2Int, ChunkPlacement>();
            var playerAdj = new Dictionary<Vector2Int, HashSet<Vector2Int>>();
            var dollyAdj = new Dictionary<Vector2Int, HashSet<Vector2Int>>();
            Vector2Int startCell = Vector2Int.zero;
            Vector2Int containmentCell = Vector2Int.zero;
            bool hasContainment = false;

            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                depts.Add(p.Department);
                cellToPlacement[p.GridCell] = p;
                playerAdj[p.GridCell] = new HashSet<Vector2Int>();
                dollyAdj[p.GridCell] = new HashSet<Vector2Int>();
                if (p.Kind == ChunkKind.StartAirlock) startCell = p.GridCell;
                if (p.Kind == ChunkKind.ContainmentRoom) { containmentCell = p.GridCell; hasContainment = true; }
            }

            allDeptsPresent =
                depts.Contains(BunkerDepartment.AirlockEntry) &&
                depts.Contains(BunkerDepartment.SecurityCheckpoint) &&
                depts.Contains(BunkerDepartment.FilterVentPlant) &&
                depts.Contains(BunkerDepartment.PowerDieselBay) &&
                depts.Contains(BunkerDepartment.CommsControl) &&
                depts.Contains(BunkerDepartment.StorageWorkshop) &&
                depts.Contains(BunkerDepartment.ContainmentRoom);

            // Build undirected edges for Player (all connected cells) and Dolly (spine cells with >=1.85m width & >=2.46m turn pockets)
            var spine = new List<ChunkPlacement>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                if (manifest.Placements[i].SpineOrderIndex >= 0) spine.Add(manifest.Placements[i]);
            }
            spine.Sort((a, b) => a.SpineOrderIndex.CompareTo(b.SpineOrderIndex));

            for (int i = 0; i < spine.Count - 1; i++)
            {
                Vector2Int a = spine[i].GridCell;
                Vector2Int b = spine[i + 1].GridCell;
                AddEdge(playerAdj, a, b);
                bool aPass = spine[i].ClearWidthM >= MinStraightCorridorWidthM - 0.01f &&
                             (!IsCorner(spine[i].Kind) || (spine[i].IsPivotBay && spine[i].PivotBaySizeM >= MinTurningPocketM - 0.01f));
                bool bPass = spine[i + 1].ClearWidthM >= MinStraightCorridorWidthM - 0.01f &&
                             (!IsCorner(spine[i + 1].Kind) || (spine[i + 1].IsPivotBay && spine[i + 1].PivotBaySizeM >= MinTurningPocketM - 0.01f));
                if (aPass && bPass) AddEdge(dollyAdj, a, b);
            }

            for (int i = 0; i < manifest.SideLinks.Count; i++)
            {
                AddEdge(playerAdj, manifest.SideLinks[i].FromCell, manifest.SideLinks[i].ToSideCell);
            }

            for (int i = 0; i < manifest.BypassLinks.Count; i++)
            {
                AddEdge(playerAdj, manifest.BypassLinks[i].FromCell, manifest.BypassLinks[i].ToCell);
            }

            // Compute cyclomatic number (independent cycle count = E - V + C) on the unified player graph!
            int totalVertices = playerAdj.Count;
            int doubledEdges = 0;
            foreach (var kv in playerAdj) doubledEdges += kv.Value.Count;
            int totalEdges = doubledEdges / 2;

            // Player BFS from AirlockEntry -> verify 100% of placements reachable & ContainmentRoom reached
            var visitedPlayer = RunBfs(playerAdj, startCell);
            playerBfsOk = hasContainment && visitedPlayer.Count == totalVertices && visitedPlayer.Contains(containmentCell);
            int components = playerBfsOk ? 1 : 2;
            cycleCount = Math.Max(0, totalEdges - totalVertices + components);

            // Dolly BFS from AirlockEntry -> ContainmentRoom (and return is identical on undirected graph)
            var visitedDolly = RunBfs(dollyAdj, startCell);
            dollyBfsOk = hasContainment && visitedDolly.Contains(containmentCell);
        }

        private static void AddEdge(Dictionary<Vector2Int, HashSet<Vector2Int>> adj, Vector2Int a, Vector2Int b)
        {
            if (adj.ContainsKey(a) && adj.ContainsKey(b))
            {
                adj[a].Add(b);
                adj[b].Add(a);
            }
        }

        private static HashSet<Vector2Int> RunBfs(Dictionary<Vector2Int, HashSet<Vector2Int>> adj, Vector2Int start)
        {
            var visited = new HashSet<Vector2Int>();
            if (!adj.ContainsKey(start)) return visited;
            var q = new Queue<Vector2Int>();
            visited.Add(start);
            q.Enqueue(start);
            while (q.Count > 0)
            {
                Vector2Int cur = q.Dequeue();
                foreach (Vector2Int nb in adj[cur])
                {
                    if (visited.Add(nb)) q.Enqueue(nb);
                }
            }
            return visited;
        }

        public static bool CheckVentGraphConnected(List<VentSpec> vents)
        {
            if (vents == null || vents.Count == 0) return false;
            var visited = new HashSet<int>();
            var q = new Queue<int>();
            visited.Add(0);
            q.Enqueue(0);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                List<int> nbs = vents[cur].NeighborVentIds;
                if (nbs == null) continue;
                for (int i = 0; i < nbs.Count; i++)
                {
                    int nb = nbs[i];
                    if (nb >= 0 && nb < vents.Count && visited.Add(nb)) q.Enqueue(nb);
                }
            }
            return visited.Count == vents.Count;
        }

        public static bool CheckHasValidReemergePair(List<VentSpec> vents, float minDistM)
        {
            if (vents == null || vents.Count < 2) return false;
            for (int i = 0; i < vents.Count; i++)
            {
                for (int j = i + 1; j < vents.Count; j++)
                {
                    if (Vector3.Distance(vents[i].WorldPosition, vents[j].WorldPosition) >= minDistM)
                        return true;
                }
            }
            return false;
        }

        private static bool IsNaturallyPivotBay(ChunkKind kind) =>
            kind == ChunkKind.JunctionBay ||
            kind == ChunkKind.OctagonalTurbineChamber ||
            kind == ChunkKind.CatwalkOverlookBay ||
            kind == ChunkKind.CornerBendLeft ||
            kind == ChunkKind.CornerBendRight ||
            kind == ChunkKind.SpineCornerTurnBay ||
            kind == ChunkKind.DoubleDoorThreshold;

        private static bool IsCorner(ChunkKind k) =>
            k == ChunkKind.CornerBendLeft ||
            k == ChunkKind.CornerBendRight ||
            k == ChunkKind.SpineCornerTurnBay;

        private static float ClampCorridorWidth(float w) =>
            Math.Max(MinStraightCorridorWidthM, Math.Min(MaxStraightCorridorWidthM, w));

        private static float ClampPivotSize(float s) =>
            Math.Max(MinPivotBaySizeM, Math.Min(MaxPivotBaySizeM, s));

        private static float ClampHeight(float h) =>
            Math.Max(MinCorridorCeilingHeightM, Math.Min(MaxCorridorCeilingHeightM, h));

        private static float ClampSideRoomHeight(float h) =>
            Math.Max(MinSideRoomCeilingHeightM, Math.Min(MaxSideRoomCeilingHeightM, h));

        private static float ComputeCeilingHeight(ChunkKind kind, SectorProfile profile, System.Random rng)
        {
            if (kind == ChunkKind.LowPipeGallery) return 2.28f;
            if (kind == ChunkKind.OctagonalTurbineChamber || kind == ChunkKind.CatwalkOverlookBay) return 2.44f;
            float jitter = ((float)rng.NextDouble() - 0.5f) * 0.12f;
            return ClampHeight(profile.CeilingHeightM + jitter);
        }

        private static ChunkPlacement MakePlacement(
            ChunkKind kind, Vector2Int cell, CardinalDir entryDir, CardinalDir facing,
            float clearWidthM, float clearHeightM, bool isPivotBay, float pivotBaySizeM,
            int spineOrder, bool bump, bool puddle, bool pipe)
        {
            Vector3 wc = CellToWorldCenter(cell);
            float navW = isPivotBay ? Math.Max(clearWidthM, pivotBaySizeM) : clearWidthM;
            float ductClear = (spineOrder > 0 && kind != ChunkKind.ContainmentRoom && kind != ChunkKind.DoubleDoorThreshold)
                ? Mathf.Clamp(clearHeightM - 0.30f, OverheadDuctClearMinM, OverheadDuctClearMaxM)
                : 0f;
            return new ChunkPlacement
            {
                Kind = kind,
                Department = BunkerDepartment.CorridorSpine,
                BayStencilCode = string.Empty,
                GridCell = cell,
                EntryDir = entryDir,
                Facing = facing,
                ClearWidthM = clearWidthM,
                ClearHeightM = clearHeightM,
                OverheadDuctClearM = ductClear,
                IsPivotBay = isPivotBay,
                PivotBaySizeM = pivotBaySizeM,
                SpineDepthPct = -1f,
                HasBump = bump,
                HasPuddle = puddle,
                HasLeakingPipe = pipe,
                SpineOrderIndex = spineOrder,
                NavMeshBounds = new Bounds(wc + Vector3.up * (clearHeightM * 0.5f), new Vector3(navW, clearHeightM, CellSizeM))
            };
        }

        private static CardinalDir StepToDir(Vector2Int step)
        {
            if (step.y > 0) return CardinalDir.North;
            if (step.x > 0) return CardinalDir.East;
            if (step.y < 0) return CardinalDir.South;
            return CardinalDir.West;
        }

        public static Vector2Int DirToStep(CardinalDir d) => d switch
        {
            CardinalDir.North => Vector2Int.up,
            CardinalDir.East => Vector2Int.right,
            CardinalDir.South => Vector2Int.down,
            _ => Vector2Int.left
        };

        public static CardinalDir Opposite(CardinalDir d) => (CardinalDir)(((int)d + 2) % 4);
        public static CardinalDir TurnLeft(CardinalDir d) => (CardinalDir)(((int)d + 3) % 4);
        public static CardinalDir TurnRight(CardinalDir d) => (CardinalDir)(((int)d + 1) % 4);
    }
}
