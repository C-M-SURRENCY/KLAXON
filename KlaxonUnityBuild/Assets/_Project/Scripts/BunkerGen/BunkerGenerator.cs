using System;
using System.Collections.Generic;
using Klaxon.Core;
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

    [Serializable]
    public struct VentSpec
    {
        public int VentId;
        public Vector2Int GridCell;
        public CardinalDir WallSide; // outward side from cell center where grate sits
        public bool IsStartingBreakableGrate;
        public bool IsCeilingVent;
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
        public Vector2Int GridCell;
        public CardinalDir EntryDir;  // direction of travel entering this cell (from previous cell -> this cell)
        public CardinalDir Facing;    // direction of travel exiting this cell (this cell -> next cell)
        public float ClearWidthM;
        public float ClearHeightM;
        public bool HasBump;
        public bool HasPuddle;
        public bool HasLeakingPipe;
        public VignetteKind Vignette;
        public int SpineOrderIndex;   // >= 0 for spine/start/containment; -1 for side rooms; -2 for bypass
        public Bounds NavMeshBounds;
    }

    [Serializable]
    public sealed class LayoutManifest
    {
        public int Seed;
        public int SectorIndex;
        public bool FallbackUsed;
        public SectorModifierType Modifier;
        public List<ChunkPlacement> Placements = new List<ChunkPlacement>();
        public List<SideDoorLink> SideLinks = new List<SideDoorLink>();
        public List<BypassDoorLink> BypassLinks = new List<BypassDoorLink>();
        public List<VentSpec> Vents = new List<VentSpec>();
        public List<Vector3> SpineWaypoints = new List<Vector3>();
        public bool HasValidSpinePath;
        public float MinDoorwayWidthM;
        public float TotalSpineLengthM;
        public int SpineChunkCount;
        public int SideRoomCount;
        public int BypassCellCount;
        public int DoubleDoorCount;
        public int StartingVentId = -1;
        public bool HasGuaranteedCanteen;
        public bool HasGuaranteedCoolantPatch;
        public bool HasGuaranteedLeakingPipe;
    }

    /// <summary>
    /// Deterministic Spine + Side Rooms + Vent Network procedural bunker generator.
    /// Uses System.Random exclusively (zero UnityEngine.Random anywhere in Klaxon.BunkerGen!).
    /// Grid unit = 6.0m x 6.0m cell anchored flush behind Entry Blast Door at world z = -4.5.
    /// </summary>
    public sealed class BunkerGenerator
    {
        public const float CellSizeM = 6.0f;
        public const float AnchorStartCellCenterZ = -1.5f; // cell (0,0) spans z = -4.5 .. +1.5!
        public const float MinSpineWidthM = 3.4f;
        public const float MinCurveClearanceM = 4.6f;
        public const float DoubleDoorClearWidthM = 1.90f;
        public const float DoubleDoorClearHeightM = 2.58f;
        public const float MinShelfLaneClearanceM = 1.65f; // dolly 1.10m + 0.55m
        public const float KickLightKeepOutM = 1.15f;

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
            spineChunkCount = Math.Max(5, Math.Min(7, spineChunkCount));
            if (destination == BunkerDestination.PumpHouse) sideRoomMax = Math.Max(sideRoomMax + 1, 4);
            sideRoomMin = Math.Max(2, sideRoomMin);
            sideRoomMax = Math.Max(sideRoomMin, Math.Min(4, sideRoomMax));

            for (int attempt = 0; attempt < GameConstants.MAX_GEN_RETRIES * 3; attempt++)
            {
                int seed = attempt == 0 ? baseSeed : (baseSeed ^ (attempt * unchecked((int)0x9E3779B9u))) & 0x7FFFFFFF;
                LayoutManifest candidate = TryGenerateOnce(sectorIndex, spineChunkCount, sideRoomMin, sideRoomMax, seed, baseSeed, destination);
                if (Validate(candidate))
                {
                    return candidate;
                }
            }

            return BuildFallbackLinearLayout(sectorIndex, spineChunkCount, baseSeed);
        }

        private static LayoutManifest TryGenerateOnce(
            int sectorIndex,
            int spineCount,
            int sideMin,
            int sideMax,
            int attemptSeed,
            int reportedSeed,
            BunkerDestination destination)
        {
            var rng = new System.Random(attemptSeed);
            var occupied = new HashSet<Vector2Int>();
            var manifest = new LayoutManifest
            {
                Seed = reportedSeed,
                SectorIndex = sectorIndex,
                FallbackUsed = false,
                Modifier = PickSectorModifier(sectorIndex, reportedSeed),
                MinDoorwayWidthM = DoubleDoorClearWidthM,
                HasGuaranteedCanteen = true,
                HasGuaranteedCoolantPatch = true
            };

            // 1. StartAirlock at (0,0) facing North (+Z), flush behind BlastDoor_ENTRY_BLAST_DOOR at z = -4.5.
            Vector2Int current = Vector2Int.zero;
            CardinalDir dir = CardinalDir.North;
            occupied.Add(current);
            manifest.Placements.Add(MakePlacement(ChunkKind.StartAirlock, current, dir, dir, 4.4f, 3.5f, 0, false, false, false));

            var spineIndices = new List<int>();
            var turnOptions = new List<ChunkKind>
            {
                ChunkKind.CornerBendLeft,
                ChunkKind.CornerBendRight,
                ChunkKind.ShelvingSlalom,
                ChunkKind.JunctionBay,
                ChunkKind.LowPipeGallery,
                ChunkKind.DoubleDoorThreshold,
                ChunkKind.SpineStraight
            };

            // Build balanced anti-repetition sequence of spineChunkCount modules biased by chosen BunkerDestination!
            ChunkKind[] planned = BuildVariedSpinePlan(spineCount, rng, turnOptions, destination);
            int doubleDoorCount = 0;
            bool leakingPipePlaced = false;

            for (int i = 0; i < planned.Length; i++)
            {
                ChunkKind kind = planned[i];
                CardinalDir nextDir = dir;
                if (kind == ChunkKind.CornerBendLeft) nextDir = TurnLeft(dir);
                else if (kind == ChunkKind.CornerBendRight) nextDir = TurnRight(dir);

                Vector2Int stepCell = current + DirToStep(dir);
                if (occupied.Contains(stepCell))
                {
                    return manifest; // triggers retry
                }

                // Avoid curling straight back toward South into the exterior pad (keep y >= 1 past start!).
                Vector2Int peekNext = stepCell + DirToStep(nextDir);
                if (stepCell.y < 1 || (peekNext.y < 1 && i < planned.Length - 1) || occupied.Contains(peekNext))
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

                float clearW = kind switch
                {
                    ChunkKind.CornerBendLeft => 5.2f,
                    ChunkKind.CornerBendRight => 5.2f,
                    ChunkKind.ShelvingSlalom => 5.4f,
                    ChunkKind.JunctionBay => 5.2f,
                    ChunkKind.OctagonalTurbineChamber => 5.8f,
                    ChunkKind.CatwalkOverlookBay => 5.4f,
                    ChunkKind.FloodedPipeTrench => 4.6f,
                    ChunkKind.SlopedRampHall => 4.6f,
                    ChunkKind.DoubleDoorThreshold => 4.4f,
                    ChunkKind.LowPipeGallery => 4.0f,
                    _ => 4.2f
                };
                float clearH = kind == ChunkKind.LowPipeGallery ? 2.85f : (kind == ChunkKind.OctagonalTurbineChamber ? 5.8f : (kind == ChunkKind.CatwalkOverlookBay ? 4.8f : 3.5f));
                bool hasBump = (kind == ChunkKind.SpineStraight || kind == ChunkKind.DoubleDoorThreshold) && rng.NextDouble() < 0.72;
                bool hasPuddle = kind == ChunkKind.FloodedPipeTrench || ((kind == ChunkKind.LowPipeGallery || kind == ChunkKind.JunctionBay || kind == ChunkKind.SpineStraight) && rng.NextDouble() < 0.55);
                bool putPipe = !leakingPipePlaced && (kind == ChunkKind.JunctionBay || kind == ChunkKind.LowPipeGallery || kind == ChunkKind.FloodedPipeTrench || i == planned.Length / 2);
                if (putPipe) leakingPipePlaced = true;
                if (kind == ChunkKind.DoubleDoorThreshold) doubleDoorCount++;

                occupied.Add(stepCell);
                int idx = manifest.Placements.Count;
                var cp = MakePlacement(kind, stepCell, dir, nextDir, clearW, clearH, i + 1, hasBump, hasPuddle, putPipe);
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

            // 3. Reserve 3x2 footprint for the 10m x 10m ContainmentRoom so zero side rooms ever overlap it!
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
                    return manifest; // retry
                }
            }

            for (int f = 0; f < containmentFootprint.Length; f++)
            {
                occupied.Add(containmentFootprint[f]);
            }

            manifest.Placements.Add(MakePlacement(ChunkKind.ContainmentRoom, containmentCell, dir, dir, 10.0f, 4.6f, planned.Length + 1, false, false, false));
            manifest.HasValidSpinePath = true;
            manifest.HasGuaranteedLeakingPipe = leakingPipePlaced;
            manifest.SpineChunkCount = planned.Length;
            manifest.DoubleDoorCount = doubleDoorCount;

            // 4. Build Spine Waypoints (World Space polyline through StartAirlock -> Spine -> ContainmentRoom)
            RebuildSpineWaypoints(manifest);

            // 5. Attach 2–3 intentional branching dead-end loot side rooms off non-turn spine cells!
            int targetSideRooms = rng.Next(sideMin, sideMax + 1);
            ChunkKind[] sidePool = { ChunkKind.SideElectricalCloset, ChunkKind.SideSupplyCage, ChunkKind.SideAuxMonitoring };
            // Shuffle side room types deterministically
            for (int k = sidePool.Length - 1; k > 0; k--)
            {
                int swap = rng.Next(k + 1);
                (sidePool[k], sidePool[swap]) = (sidePool[swap], sidePool[k]);
            }

            // Order spine candidate cells preferring JunctionBay first, then straight/slalom/low-pipe cells
            var sideCandidates = new List<int>(spineIndices);
            sideCandidates.Sort((a, b) =>
            {
                int pa = manifest.Placements[a].Kind == ChunkKind.JunctionBay ? 0 : 1;
                int pb = manifest.Placements[b].Kind == ChunkKind.JunctionBay ? 0 : 1;
                return pa != pb ? pa.CompareTo(pb) : rng.Next(-1, 2);
            });

            int placedSide = 0;
            for (int i = 0; i < sideCandidates.Count && placedSide < targetSideRooms; i++)
            {
                ChunkPlacement sp = manifest.Placements[sideCandidates[i]];
                if (sp.Kind == ChunkKind.CornerBendLeft || sp.Kind == ChunkKind.CornerBendRight || sp.Kind == ChunkKind.DoubleDoorThreshold)
                {
                    continue;
                }

                CardinalDir[] sideDirs = rng.Next(2) == 0
                    ? new[] { TurnLeft(sp.Facing), TurnRight(sp.Facing) }
                    : new[] { TurnRight(sp.Facing), TurnLeft(sp.Facing) };

                for (int s = 0; s < sideDirs.Length && placedSide < targetSideRooms; s++)
                {
                    Vector2Int sideCell = sp.GridCell + DirToStep(sideDirs[s]);
                    if (occupied.Contains(sideCell) || sideCell.y < 0) continue;

                    ChunkKind srKind = sidePool[placedSide % sidePool.Length];
                    occupied.Add(sideCell);
                    manifest.Placements.Add(MakePlacement(srKind, sideCell, sideDirs[s], sideDirs[s], 4.8f, 3.3f, -1, false, false, false));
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

            // 5B. Carve >= 1 looped BypassCorridor maintenance shortcut linking mid-spine toward late-spine for flanking & Act 3 escape!
            TryBuildBypassLoop(manifest, spineIndices, occupied, rng);

            // 6. Embed 5–7 VentNodes across spine & junctions (1 mid-early giant breakable starting grate >= 18m in!).
            PopulateVentNetwork(manifest, occupied, rng);
            return manifest;
        }

        private static void TryBuildBypassLoop(LayoutManifest manifest, List<int> spineIndices, HashSet<Vector2Int> occupied, System.Random rng)
        {
            manifest.BypassLinks.Clear();
            manifest.BypassCellCount = 0;
            if (spineIndices == null || spineIndices.Count < 3) return;

            var sideDoorKeys = new HashSet<(Vector2Int, CardinalDir)>();
            for (int i = 0; i < manifest.SideLinks.Count; i++)
            {
                sideDoorKeys.Add((manifest.SideLinks[i].FromCell, manifest.SideLinks[i].Dir));
            }

            // Pick candidate start/end spine indices separated by at least 2 chunks along the spine.
            var pairs = new List<(int si, int ei)>();
            for (int a = 0; a < spineIndices.Count - 2; a++)
            {
                for (int b = spineIndices.Count - 1; b >= a + 2; b--)
                {
                    pairs.Add((a, b));
                }
            }

            // Prefer longer bypass shortcuts first (better flanking/evac loop!).
            pairs.Sort((x, y) => (y.ei - y.si).CompareTo(x.ei - x.si));

            CardinalDir[] allDirs = { CardinalDir.North, CardinalDir.East, CardinalDir.South, CardinalDir.West };

            for (int pIdx = 0; pIdx < pairs.Count; pIdx++)
            {
                ChunkPlacement startP = manifest.Placements[spineIndices[pairs[pIdx].si]];
                ChunkPlacement endP = manifest.Placements[spineIndices[pairs[pIdx].ei]];
                if (startP.Kind == ChunkKind.DoubleDoorThreshold || endP.Kind == ChunkKind.DoubleDoorThreshold) continue;

                // Collect valid adjacent unoccupied start cells & goal cells off perpendicular/free sides.
                var starts = new List<(Vector2Int cell, CardinalDir outDir)>();
                var goals = new Dictionary<Vector2Int, CardinalDir>();
                for (int d = 0; d < 4; d++)
                {
                    CardinalDir dir = allDirs[d];
                    if (!sideDoorKeys.Contains((startP.GridCell, dir)))
                    {
                        Vector2Int sc = startP.GridCell + DirToStep(dir);
                        if (sc.y >= 1 && !occupied.Contains(sc)) starts.Add((sc, dir));
                    }

                    if (!sideDoorKeys.Contains((endP.GridCell, dir)))
                    {
                        Vector2Int gc = endP.GridCell + DirToStep(dir);
                        if (gc.y >= 1 && !occupied.Contains(gc) && !goals.ContainsKey(gc)) goals[gc] = Opposite(dir);
                    }
                }

                if (starts.Count == 0 || goals.Count == 0) continue;

                // Shortest BFS path (1..7 bypass cells) through unoccupied grid cells!
                for (int s = 0; s < starts.Count; s++)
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
                        if (curD >= 7) continue;

                        for (int d = 0; d < 4; d++)
                        {
                            Vector2Int nxt = cur + DirToStep(allDirs[d]);
                            if (nxt.y < 1 || Mathf.Abs(nxt.x) > 8 || nxt.y > 12) continue;
                            if (occupied.Contains(nxt) || prev.ContainsKey(nxt)) continue;
                            prev[nxt] = cur;
                            depth[nxt] = curD + 1;
                            q.Enqueue(nxt);
                        }
                    }

                    if (foundGoal.x == int.MinValue) continue;

                    // Reconstruct cell chain sCell -> ... -> foundGoal
                    var chain = new List<Vector2Int>();
                    Vector2Int step = foundGoal;
                    while (step != startP.GridCell)
                    {
                        chain.Add(step);
                        step = prev[step];
                    }
                    chain.Reverse();

                    for (int c = 0; c < chain.Count; c++)
                    {
                        Vector2Int cell = chain[c];
                        occupied.Add(cell);
                        CardinalDir inDir = c == 0 ? sDir : StepToDir(cell - chain[c - 1]);
                        CardinalDir outDir = c == chain.Count - 1 ? goals[foundGoal] : StepToDir(chain[c + 1] - cell);
                        bool hasPuddle = rng.NextDouble() < 0.42;
                        manifest.Placements.Add(MakePlacement(ChunkKind.BypassCorridor, cell, inDir, outDir, 3.0f, 3.0f, -2, false, hasPuddle, false));
                    }

                    // Link Start -> Chain[0] (door here!), Chain[k] -> Chain[k+1] (open!), Chain[last] -> End (door here!)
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

                    manifest.BypassCellCount = chain.Count;
                    return;
                }
            }
        }

        private static CardinalDir StepToDir(Vector2Int step)
        {
            if (step.y > 0) return CardinalDir.North;
            if (step.x > 0) return CardinalDir.East;
            if (step.y < 0) return CardinalDir.South;
            return CardinalDir.West;
        }

        private static ChunkKind[] BuildVariedSpinePlan(
            int spineCount,
            System.Random rng,
            List<ChunkKind> unusedPool,
            BunkerDestination destination = BunkerDestination.SaltDepot)
        {
            // Required variety mix inside 5–7 chunks (anti-repetition: never two identical kinds back-to-back!)
            // Biased cleanly by selected Truck Driver destination:
            // - SaltDepot: balanced baseline
            // - PumpHouse: guaranteed FloodedPipeTrench + extra side-room loot
            // - ReactorAnnex: denser LowPipeGallery + OctagonalTurbineChamber + CatwalkOverlookBay!
            List<ChunkKind> required;
            if (destination == BunkerDestination.PumpHouse)
            {
                required = new List<ChunkKind>
                {
                    ChunkKind.DoubleDoorThreshold,
                    ChunkKind.FloodedPipeTrench,
                    ChunkKind.SlopedRampHall,
                    ChunkKind.JunctionBay,
                    rng.Next(2) == 0 ? ChunkKind.CornerBendLeft : ChunkKind.CornerBendRight,
                    ChunkKind.FloodedPipeTrench,
                    ChunkKind.LowPipeGallery
                };
            }
            else if (destination == BunkerDestination.ReactorAnnex)
            {
                required = new List<ChunkKind>
                {
                    ChunkKind.DoubleDoorThreshold,
                    ChunkKind.OctagonalTurbineChamber,
                    ChunkKind.LowPipeGallery,
                    ChunkKind.CatwalkOverlookBay,
                    rng.Next(2) == 0 ? ChunkKind.CornerBendLeft : ChunkKind.CornerBendRight,
                    ChunkKind.ShelvingSlalom,
                    ChunkKind.LowPipeGallery
                };
            }
            else
            {
                required = new List<ChunkKind>
                {
                    ChunkKind.DoubleDoorThreshold,
                    rng.Next(2) == 0 ? ChunkKind.OctagonalTurbineChamber : ChunkKind.CatwalkOverlookBay,
                    rng.Next(2) == 0 ? ChunkKind.FloodedPipeTrench : ChunkKind.SlopedRampHall,
                    ChunkKind.LowPipeGallery,
                    rng.Next(2) == 0 ? ChunkKind.CornerBendLeft : ChunkKind.CornerBendRight,
                    ChunkKind.ShelvingSlalom,
                    ChunkKind.JunctionBay
                };
            }

            if (spineCount >= 7)
            {
                required.Add(rng.Next(2) == 0 ? ChunkKind.CornerBendRight : ChunkKind.SpineStraight);
            }

            while (required.Count > spineCount)
            {
                required.RemoveAt(required.Count - 1);
            }

            // Shuffle interior elements deterministically while guaranteeing slot 0 isn't a blind corner and no duplicates touch.
            for (int attempt = 0; attempt < 24; attempt++)
            {
                var arr = new ChunkKind[spineCount];
                var bag = new List<ChunkKind>(required);
                for (int i = bag.Count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (bag[i], bag[j]) = (bag[j], bag[i]);
                }

                // Force a non-turn doorway/straight opening chunk at index 0.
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

            // Deterministic safe varied sequence
            return spineCount switch
            {
                5 => new[] { ChunkKind.DoubleDoorThreshold, ChunkKind.ShelvingSlalom, rng.Next(2) == 0 ? ChunkKind.CornerBendLeft : ChunkKind.CornerBendRight, ChunkKind.LowPipeGallery, ChunkKind.JunctionBay },
                6 => new[] { ChunkKind.DoubleDoorThreshold, ChunkKind.ShelvingSlalom, rng.Next(2) == 0 ? ChunkKind.CornerBendRight : ChunkKind.CornerBendLeft, ChunkKind.LowPipeGallery, ChunkKind.DoubleDoorThreshold, ChunkKind.JunctionBay },
                _ => new[] { ChunkKind.DoubleDoorThreshold, ChunkKind.ShelvingSlalom, ChunkKind.CornerBendRight, ChunkKind.LowPipeGallery, ChunkKind.DoubleDoorThreshold, ChunkKind.JunctionBay, ChunkKind.CornerBendLeft }
            };
        }

        private static bool IsCorner(ChunkKind k) => k == ChunkKind.CornerBendLeft || k == ChunkKind.CornerBendRight || k == ChunkKind.SpineCornerTurnBay;

        private static void PopulateVentNetwork(LayoutManifest manifest, HashSet<Vector2Int> occupied, System.Random rng)
        {
            manifest.Vents.Clear();
            var sideRoomDoors = new HashSet<(Vector2Int, CardinalDir)>();
            for (int i = 0; i < manifest.SideLinks.Count; i++)
            {
                sideRoomDoors.Add((manifest.SideLinks[i].FromCell, manifest.SideLinks[i].Dir));
            }
            for (int i = 0; i < manifest.BypassLinks.Count; i++)
            {
                sideRoomDoors.Add((manifest.BypassLinks[i].FromCell, manifest.BypassLinks[i].Dir));
                sideRoomDoors.Add((manifest.BypassLinks[i].ToCell, Opposite(manifest.BypassLinks[i].Dir)));
            }

            var ventCandidates = new List<(ChunkPlacement p, CardinalDir side, bool isStartEligible)>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                if (p.SpineOrderIndex <= 0) continue; // skip StartAirlock & side rooms for main vent network!
                if (p.Kind == ChunkKind.DoubleDoorThreshold) continue;

                // Pick any unconnected side wall for wall vent (else ceiling vent!)
                CardinalDir[] checks = p.Kind == ChunkKind.ContainmentRoom
                    ? new[] { TurnLeft(p.Facing), TurnRight(p.Facing) }
                    : new[] { TurnRight(p.Facing), TurnLeft(p.Facing), Opposite(p.Facing) };

                CardinalDir chosen = TurnRight(p.Facing);
                bool foundWall = false;
                for (int c = 0; c < checks.Length; c++)
                {
                    CardinalDir d = checks[c];
                    if (d == Opposite(p.EntryDir) || d == p.Facing) continue;
                    if (sideRoomDoors.Contains((p.GridCell, d))) continue;
                    if (!occupied.Contains(p.GridCell + DirToStep(d)) || p.Kind == ChunkKind.ContainmentRoom)
                    {
                        chosen = d;
                        foundWall = true;
                        break;
                    }
                }

                // Giant starting breakable grate placed >= 18m (spine order >= 3, i.e., ~18–24m inside!)
                bool startEligible = foundWall && p.SpineOrderIndex >= 3 && p.Kind != ChunkKind.ContainmentRoom;
                ventCandidates.Add((p, chosen, startEligible));
            }

            int targetVents = Math.Min(7, Math.Max(5, ventCandidates.Count));
            int startingVentId = -1;
            float bestStartDist = float.MaxValue;

            for (int i = 0; i < ventCandidates.Count && manifest.Vents.Count < targetVents; i++)
            {
                var (p, wallSide, startElig) = ventCandidates[i];
                int vid = manifest.Vents.Count;
                float distFromBlast = Vector3.Distance(CellToWorldCenter(p.GridCell), new Vector3(0f, 0f, -4.5f));
                bool isCeiling = p.Kind == ChunkKind.ContainmentRoom || (occupied.Contains(p.GridCell + DirToStep(wallSide)) && p.Kind != ChunkKind.ContainmentRoom);

                manifest.Vents.Add(new VentSpec
                {
                    VentId = vid,
                    GridCell = p.GridCell,
                    WallSide = wallSide,
                    IsStartingBreakableGrate = false,
                    IsCeilingVent = isCeiling && !startElig,
                    NeighborVentIds = new List<int>()
                });

                if (startElig && distFromBlast >= 16.5f && Math.Abs(distFromBlast - 21f) < bestStartDist)
                {
                    bestStartDist = Math.Abs(distFromBlast - 21f);
                    startingVentId = vid;
                }
            }

            // Guarantee ONE giant breakable starting grate even on compact curves
            if (startingVentId < 0 && manifest.Vents.Count > 1)
            {
                startingVentId = Math.Min(manifest.Vents.Count - 2, Math.Max(1, manifest.Vents.Count / 2));
            }

            if (startingVentId >= 0)
            {
                VentSpec sv = manifest.Vents[startingVentId];
                sv.IsStartingBreakableGrate = true;
                sv.IsCeilingVent = false;
                manifest.Vents[startingVentId] = sv;
                manifest.StartingVentId = startingVentId;
            }

            // Connect adjacency graph sorted by grid cell distance (always connected chain + cross links!)
            for (int i = 0; i < manifest.Vents.Count; i++)
            {
                var dists = new List<(int id, float d)>();
                for (int j = 0; j < manifest.Vents.Count; j++)
                {
                    if (i == j) continue;
                    Vector2 delta = manifest.Vents[j].GridCell - manifest.Vents[i].GridCell;
                    dists.Add((j, delta.sqrMagnitude));
                }

                dists.Sort((a, b) => a.d.CompareTo(b.d));
                int maxDeg = Math.Min(3, dists.Count);
                for (int k = 0; k < maxDeg; k++)
                {
                    int nb = dists[k].id;
                    if (!manifest.Vents[i].NeighborVentIds.Contains(nb)) manifest.Vents[i].NeighborVentIds.Add(nb);
                    if (!manifest.Vents[nb].NeighborVentIds.Contains(i)) manifest.Vents[nb].NeighborVentIds.Add(i);
                }
            }
        }

        private static void RebuildSpineWaypoints(LayoutManifest manifest)
        {
            var ordered = new List<ChunkPlacement>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                if (manifest.Placements[i].SpineOrderIndex >= 0) ordered.Add(manifest.Placements[i]);
            }

            ordered.Sort((a, b) => a.SpineOrderIndex.CompareTo(b.SpineOrderIndex));
            manifest.SpineWaypoints.Clear();
            float totalLen = 0f;
            for (int i = 0; i < ordered.Count; i++)
            {
                Vector3 wp = CellToWorldCenter(ordered[i].GridCell);
                if (ordered[i].Kind == ChunkKind.ContainmentRoom)
                {
                    wp += DirToWorld(ordered[i].Facing) * 1.5f;
                }

                manifest.SpineWaypoints.Add(wp);
                if (i > 0) totalLen += Vector3.Distance(manifest.SpineWaypoints[i - 1], wp);
            }

            manifest.TotalSpineLengthM = totalLen + 11.5f; // includes entry pad approach + containment interior depth
        }

        private static LayoutManifest BuildFallbackLinearLayout(int sectorIndex, int spineCount, int seed)
        {
            var manifest = new LayoutManifest
            {
                Seed = seed,
                SectorIndex = sectorIndex,
                FallbackUsed = true,
                Modifier = PickSectorModifier(sectorIndex, seed),
                HasValidSpinePath = true,
                MinDoorwayWidthM = DoubleDoorClearWidthM,
                HasGuaranteedCanteen = true,
                HasGuaranteedCoolantPatch = true,
                HasGuaranteedLeakingPipe = true
            };

            Vector2Int c = Vector2Int.zero;
            manifest.Placements.Add(MakePlacement(ChunkKind.StartAirlock, c, CardinalDir.North, CardinalDir.North, 4.4f, 3.5f, 0, false, false, false));

            ChunkKind[] linear =
            {
                ChunkKind.DoubleDoorThreshold,
                ChunkKind.ShelvingSlalom,
                ChunkKind.LowPipeGallery,
                ChunkKind.JunctionBay,
                ChunkKind.DoubleDoorThreshold,
                ChunkKind.SpineStraight
            };

            int dd = 0;
            for (int i = 0; i < spineCount; i++)
            {
                c += Vector2Int.up;
                ChunkKind k = linear[i % linear.Length];
                if (k == ChunkKind.DoubleDoorThreshold) dd++;
                manifest.Placements.Add(MakePlacement(k, c, CardinalDir.North, CardinalDir.North, k == ChunkKind.LowPipeGallery ? 4.0f : 5.0f, k == ChunkKind.LowPipeGallery ? 2.85f : 3.5f, i + 1, i == 1, i == 2, i == 3));
            }

            c += Vector2Int.up;
            manifest.Placements.Add(MakePlacement(ChunkKind.ContainmentRoom, c, CardinalDir.North, CardinalDir.North, 10.0f, 4.6f, spineCount + 1, false, false, false));
            manifest.SpineChunkCount = spineCount;
            manifest.DoubleDoorCount = dd;
            RebuildSpineWaypoints(manifest);

            var occ = new HashSet<Vector2Int>();
            for (int i = 0; i < manifest.Placements.Count; i++) occ.Add(manifest.Placements[i].GridCell);
            var fbSpine = new List<int>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                if (manifest.Placements[i].SpineOrderIndex > 0 && manifest.Placements[i].Kind != ChunkKind.ContainmentRoom) fbSpine.Add(i);
            }
            TryBuildBypassLoop(manifest, fbSpine, occ, new System.Random(seed));
            PopulateVentNetwork(manifest, occ, new System.Random(seed));
            return manifest;
        }

        public static bool Validate(LayoutManifest manifest)
        {
            if (manifest == null || !manifest.HasValidSpinePath || manifest.Placements.Count < 4) return false;
            if (manifest.MinDoorwayWidthM < DoubleDoorClearWidthM - 0.01f) return false;
            if (manifest.SideRoomCount < 2) return false;
            if (manifest.Vents.Count < 4 || manifest.StartingVentId < 0) return false;
            if (!manifest.HasGuaranteedLeakingPipe || !manifest.HasGuaranteedCanteen || !manifest.HasGuaranteedCoolantPatch) return false;

            var uniqueCells = new HashSet<Vector2Int>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                if (!uniqueCells.Add(p.GridCell)) return false;
                if (p.ClearHeightM < 2.80f) return false;
                if (IsCorner(p.Kind) && p.ClearWidthM < MinCurveClearanceM) return false;
                if (p.SpineOrderIndex >= 0 && p.ClearWidthM < MinSpineWidthM) return false;
            }

            return true;
        }

        private static ChunkPlacement MakePlacement(
            ChunkKind kind, Vector2Int cell, CardinalDir entryDir, CardinalDir facing,
            float clearWidthM, float clearHeightM, int spineOrder, bool bump, bool puddle, bool pipe)
        {
            Vector3 wc = CellToWorldCenter(cell);
            return new ChunkPlacement
            {
                Kind = kind,
                GridCell = cell,
                EntryDir = entryDir,
                Facing = facing,
                ClearWidthM = clearWidthM,
                ClearHeightM = clearHeightM,
                HasBump = bump,
                HasPuddle = puddle,
                HasLeakingPipe = pipe,
                SpineOrderIndex = spineOrder,
                NavMeshBounds = new Bounds(wc + Vector3.up * (clearHeightM * 0.5f), new Vector3(clearWidthM, clearHeightM, CellSizeM))
            };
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
