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
        SpineCornerTurnBay, // 2x2 swept clearance >= 5.4m
        SideLootOrPipeRoom,
        ContainmentRoom
    }

    public enum CardinalDir
    {
        North = 0, // +Z
        East = 1,  // +X
        South = 2, // -Z
        West = 3   // -X
    }

    [Serializable]
    public struct ChunkPlacement
    {
        public ChunkKind Kind;
        public Vector2Int GridCell;
        public CardinalDir Facing;
        public float ClearWidthM;
        public float ClearHeightM;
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
        public bool HasValidSpinePath;
        public float MinDoorwayWidthM;
    }

    /// <summary>
    /// Deterministic Spine + Side Rooms procedural bunker generator.
    /// Uses System.Random exclusively (zero UnityEngine.Random).
    /// Guarantees dolly clearance, optional dead-end side rooms off unused spine doors,
    /// pre-validated per-chunk NavMesh bounds, and a zero-softlock FallbackLinearLayout.
    /// </summary>
    public sealed class BunkerGenerator
    {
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
            if (sectorIndex <= 1)
            {
                return SectorModifierType.None;
            }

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

        public LayoutManifest Generate(int sectorIndex, int spineChunkCount, int sideRoomMin, int sideRoomMax, int baseSeed)
        {
            for (int attempt = 0; attempt < GameConstants.MAX_GEN_RETRIES; attempt++)
            {
                int seed = baseSeed ^ (attempt * unchecked((int)0x9E3779B9u));
                LayoutManifest candidate = TryGenerateOnce(sectorIndex, spineChunkCount, sideRoomMin, sideRoomMax, seed);
                if (Validate(candidate))
                {
                    return candidate;
                }
            }

            // Guaranteed zero-softlock fallback linear layout.
            return BuildFallbackLinearLayout(sectorIndex, spineChunkCount, baseSeed);
        }

        private static LayoutManifest TryGenerateOnce(int sectorIndex, int spineCount, int sideMin, int sideMax, int seed)
        {
            var rng = new System.Random(seed);
            var occupied = new HashSet<Vector2Int>();
            var manifest = new LayoutManifest
            {
                Seed = seed,
                SectorIndex = sectorIndex,
                FallbackUsed = false,
                Modifier = PickSectorModifier(sectorIndex, seed),
                MinDoorwayWidthM = GameConstants.MIN_CORRIDOR_WIDTH_M
            };

            // 1. StartAirlock at (0,0) facing North (+Z).
            Vector2Int current = Vector2Int.zero;
            CardinalDir dir = CardinalDir.North;
            occupied.Add(current);
            manifest.Placements.Add(MakePlacement(ChunkKind.StartAirlock, current, dir, GameConstants.MIN_CORRIDOR_WIDTH_M));

            var spineCells = new List<(Vector2Int cell, CardinalDir dir)>();

            // 2. Main Spine FIRST.
            for (int i = 0; i < spineCount; i++)
            {
                bool tryTurn = i > 0 && i < spineCount - 1 && rng.NextDouble() < 0.35;
                CardinalDir nextDir = dir;
                if (tryTurn)
                {
                    nextDir = rng.Next(2) == 0 ? TurnLeft(dir) : TurnRight(dir);
                }

                Vector2Int stepCell = current + DirToStep(nextDir);
                if (occupied.Contains(stepCell))
                {
                    nextDir = dir;
                    stepCell = current + DirToStep(nextDir);
                }

                if (occupied.Contains(stepCell))
                {
                    return manifest; // triggers retry
                }

                ChunkKind kind = nextDir != dir ? ChunkKind.SpineCornerTurnBay : ChunkKind.SpineStraight;
                float clearWidth = kind == ChunkKind.SpineCornerTurnBay
                    ? GameConstants.GRID_UNIT_M * 2.0f // 8m swept turning bay >= 5.4m
                    : GameConstants.MIN_CORRIDOR_WIDTH_M;

                occupied.Add(stepCell);
                manifest.Placements.Add(MakePlacement(kind, stepCell, nextDir, clearWidth));
                spineCells.Add((stepCell, nextDir));
                current = stepCell;
                dir = nextDir;
            }

            // 3. Attach ContainmentRoom to final spine socket.
            Vector2Int containmentCell = current + DirToStep(dir);
            if (occupied.Contains(containmentCell))
            {
                return manifest;
            }

            occupied.Add(containmentCell);
            manifest.Placements.Add(MakePlacement(ChunkKind.ContainmentRoom, containmentCell, dir, GameConstants.GRID_UNIT_M * 2.0f));
            manifest.HasValidSpinePath = true;

            // 4. Optional dead-end Side Rooms hung off unused spine doors.
            int targetSideRooms = rng.Next(sideMin, Math.Max(sideMin, sideMax) + 1);
            int placedSide = 0;
            for (int i = 0; i < spineCells.Count && placedSide < targetSideRooms; i++)
            {
                var (spineCell, spineDir) = spineCells[i];
                CardinalDir[] sideDirs = { TurnLeft(spineDir), TurnRight(spineDir) };
                for (int s = 0; s < sideDirs.Length && placedSide < targetSideRooms; s++)
                {
                    Vector2Int sideCell = spineCell + DirToStep(sideDirs[s]);
                    if (!occupied.Contains(sideCell))
                    {
                        occupied.Add(sideCell);
                        manifest.Placements.Add(MakePlacement(ChunkKind.SideLootOrPipeRoom, sideCell, sideDirs[s], GameConstants.MIN_CORRIDOR_WIDTH_M));
                        placedSide++;
                    }
                }
            }

            return manifest;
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
                MinDoorwayWidthM = GameConstants.MIN_CORRIDOR_WIDTH_M
            };

            Vector2Int c = Vector2Int.zero;
            manifest.Placements.Add(MakePlacement(ChunkKind.StartAirlock, c, CardinalDir.North, GameConstants.MIN_CORRIDOR_WIDTH_M));
            for (int i = 0; i < spineCount; i++)
            {
                c += Vector2Int.up;
                manifest.Placements.Add(MakePlacement(ChunkKind.SpineStraight, c, CardinalDir.North, GameConstants.MIN_CORRIDOR_WIDTH_M));
            }

            manifest.Placements.Add(MakePlacement(ChunkKind.ContainmentRoom, c + Vector2Int.up, CardinalDir.North, GameConstants.GRID_UNIT_M * 2f));
            return manifest;
        }

        public static bool Validate(LayoutManifest manifest)
        {
            if (manifest == null || !manifest.HasValidSpinePath || manifest.Placements.Count < 3)
            {
                return false;
            }

            if (manifest.MinDoorwayWidthM < 3.20f)
            {
                return false;
            }

            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                if (p.ClearHeightM < GameConstants.MIN_CORRIDOR_HEIGHT_M) return false;
                if (p.Kind == ChunkKind.SpineCornerTurnBay && p.ClearWidthM < GameConstants.MIN_TURN_CLEARANCE_M) return false;
                if (p.ClearWidthM < GameConstants.MIN_CORRIDOR_WIDTH_M) return false;
            }

            return true;
        }

        private static ChunkPlacement MakePlacement(ChunkKind kind, Vector2Int cell, CardinalDir facing, float clearWidthM)
        {
            Vector3 worldCenter = new Vector3(cell.x * GameConstants.GRID_UNIT_M, GameConstants.MIN_CORRIDOR_HEIGHT_M * 0.5f, cell.y * GameConstants.GRID_UNIT_M);
            return new ChunkPlacement
            {
                Kind = kind,
                GridCell = cell,
                Facing = facing,
                ClearWidthM = clearWidthM,
                ClearHeightM = GameConstants.MIN_CORRIDOR_HEIGHT_M + 0.3f,
                NavMeshBounds = new Bounds(worldCenter, new Vector3(clearWidthM, GameConstants.MIN_CORRIDOR_HEIGHT_M, GameConstants.GRID_UNIT_M))
            };
        }

        private static Vector2Int DirToStep(CardinalDir d) => d switch
        {
            CardinalDir.North => Vector2Int.up,
            CardinalDir.East => Vector2Int.right,
            CardinalDir.South => Vector2Int.down,
            _ => Vector2Int.left
        };

        private static CardinalDir TurnLeft(CardinalDir d) => (CardinalDir)(((int)d + 3) % 4);
        private static CardinalDir TurnRight(CardinalDir d) => (CardinalDir)(((int)d + 1) % 4);
    }
}
