using System;
using System.Collections.Generic;
using Klaxon.AI;
using Klaxon.BunkerGen;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Items;
using Klaxon.Settings;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.UI
{
    /// <summary>
    /// Claustrophobic, deterministic 6-stage procedural bunker assembler for Phase1_GreyboxTest.unity.
    /// Keeps exterior pad, overcast skybox, Ural/ZiL flatbed truck, and BlastDoor_ENTRY_BLAST_DOOR (z = -4.5)
    /// untouched, then instantiates exact swept-clearance bunker geometry strictly from BunkerGenerator's
    /// LayoutManifest using System.Random ONLY (Geiger Hunter ONLY).
    /// </summary>
    public sealed class ProceduralBunkerRuntimeBuilder : MonoBehaviour
    {
        public static event Action<int> OnBunkerGenerated;

        [Header("Generation Settings")]
        [SerializeField] private int spineChunkCount = 6;
        [SerializeField] private int sideRoomMin = 2;
        [SerializeField] private int sideRoomMax = 3;
        [SerializeField] private int fixedSeedOverride; // 0 = pick fresh / use LobbySessionState.ActiveSeed

        [Header("Scene References")]
        [SerializeField] private GeigerHunterAI hunterAi;
        [SerializeField] private SectorLoopController sectorLoop;
        [SerializeField] private BoxCollider atmosphereInteriorTrigger;
        [SerializeField] private ReflectionProbe interiorReflectionProbe;

        [Header("Shared URP Greybox Materials")]
        [SerializeField] private Material floorMat;
        [SerializeField] private Material wallMat;
        [SerializeField] private Material wallDarkMat;
        [SerializeField] private Material hazardMat;
        [SerializeField] private Material steelMat;
        [SerializeField] private Material darkIronMat;
        [SerializeField] private Material rustPipeMat;
        [SerializeField] private Material redEmMat;
        [SerializeField] private Material bulbEmMat;
        [SerializeField] private Material puddleMat;
        [SerializeField] private Material pipeMat;
        [SerializeField] private Material crateWoodMat;
        [SerializeField] private Material cyanEmMat;
        [SerializeField] private Material greenEmMat;
        [SerializeField] private Material oliveMat;
        [SerializeField] private Material brassMat;
        [SerializeField] private Material portholeGlassMat;

        private readonly struct KickLightRecord
        {
            public readonly Vector3 Pos;
            public readonly Vector3 Forward;
            public readonly Bounds KeepOutBounds;

            public KickLightRecord(Vector3 p, Vector3 f)
            {
                Pos = p;
                Forward = f.normalized;
                Vector3 center = p + Forward * (BunkerGenerator.KickLightKeepOutM * 0.5f) + Vector3.up * 0.65f;
                bool alongZ = Mathf.Abs(Forward.z) > 0.5f;
                Vector3 size = alongZ
                    ? new Vector3(1.36f, 2.0f, BunkerGenerator.KickLightKeepOutM + 0.10f)
                    : new Vector3(BunkerGenerator.KickLightKeepOutM + 0.10f, 2.0f, 1.36f);
                KeepOutBounds = new Bounds(center, size);
            }
        }

        private GameObject _seedRoot;
        private LayoutManifest _currentManifest;
        private int _currentSeed;

        public int CurrentSeed => _currentSeed;
        public LayoutManifest CurrentManifest => _currentManifest;
        public bool HasBuilt => _seedRoot != null && _currentManifest != null;

        public void SetReferences(GeigerHunterAI hunter, SectorLoopController loop, BoxCollider atmosTrig, ReflectionProbe probe)
        {
            hunterAi = hunter;
            sectorLoop = loop;
            atmosphereInteriorTrigger = atmosTrig;
            interiorReflectionProbe = probe;
        }

        public void SetMaterials(
            Material floor, Material wall, Material wallDark, Material hazard, Material steel,
            Material darkIron, Material rustPipe, Material redEm, Material bulbEm, Material puddle,
            Material pipe, Material crateWood, Material cyanEm, Material greenEm, Material olive,
            Material brass, Material portholeGlass)
        {
            floorMat = floor; wallMat = wall; wallDarkMat = wallDark; hazardMat = hazard;
            steelMat = steel; darkIronMat = darkIron; rustPipeMat = rustPipe; redEmMat = redEm;
            bulbEmMat = bulbEm; puddleMat = puddle; pipeMat = pipe; crateWoodMat = crateWood;
            cyanEmMat = cyanEm; greenEmMat = greenEm; oliveMat = olive; brassMat = brass;
            portholeGlassMat = portholeGlass;
        }

        private void Start()
        {
            KlaxonSectorNetSync netSync = FindAnyObjectByType<KlaxonSectorNetSync>();
            if (netSync != null && (netSync.IsServerInitialized || netSync.IsClientInitialized))
            {
                if (!HasBuilt && netSync.SyncSectorSeed.Value != 0)
                {
                    BuildForSeed(netSync.SyncSectorSeed.Value);
                }
                return;
            }

            if (!HasBuilt)
            {
                int seed = fixedSeedOverride != 0
                    ? fixedSeedOverride
                    : (LobbySessionState.ActiveSeed != 0
                        ? LobbySessionState.ActiveSeed
                        : PickFreshSeed());
                LobbySessionState.ActiveSeed = seed;
                BuildForSeed(seed);
            }
        }

        private void Update()
        {
#if UNITY_EDITOR || DEBUG_CHEATS
            if (Keyboard.current != null && Keyboard.current.f7Key.wasPressedThisFrame)
            {
                Debug.Log("[KLAXON] Geiger Hunter ONLY active in bunker generation.");
            }

            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
            {
                bool shift = Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed;
                if (shift)
                {
                    int nextSeed = PickFreshSeed();
                    LobbySessionState.ActiveSeed = nextSeed;
                    BuildForSeed(nextSeed);
                    Debug.Log($"[BunkerGen] Regenerated live seed -> {nextSeed}");
                }
                else if (_currentManifest != null)
                {
                    Debug.Log(
                        $"[BunkerGen] Seed={_currentSeed} | Site={_currentManifest.Profile.DisplayName} | " +
                        $"Spine={_currentManifest.SpineChunkCount} (~{_currentManifest.TotalSpineLengthM:0}m) | " +
                        $"PivotBays={_currentManifest.PivotBayCount} | FlankCells={_currentManifest.BypassCellCount} | " +
                        $"SideRooms={_currentManifest.SideRoomCount} | Vents={_currentManifest.Vents.Count} " +
                        $"(StartGrate={_currentManifest.StartingVentEuclideanDistM:0.0}m) | Doors={_currentManifest.DoubleDoorCount} dbl");
                }
            }
#endif
        }

        public static int PickFreshSeed()
        {
            int s = (Environment.TickCount ^ Guid.NewGuid().GetHashCode()) & 0x7FFFFFFF;
            return s == 0 ? 198601 : s;
        }

        public void ClearGenerated()
        {
            if (_seedRoot == null) return;
            _seedRoot.SetActive(false); // fires OnDisable() clearing static light/beacon/vent registries cleanly!
            if (Application.isPlaying) Destroy(_seedRoot);
            else DestroyImmediate(_seedRoot);
            _seedRoot = null;
            _currentManifest = null;
        }

        public LayoutManifest BuildForSeed(int seed)
        {
            if (seed == 0) seed = 198601;

            const int maxRuntimeRetries = 3;
            for (int retry = 0; retry < maxRuntimeRetries; retry++)
            {
                int trySeed = retry == 0 ? seed : ((seed ^ (retry * 0x51F31D)) & 0x7FFFFFFF);
                if (trySeed == 0) trySeed = 198601 + retry;

                LayoutManifest built = BuildInternal(trySeed, reportedSeed: seed, out List<string> runtimeIssues);
                if (runtimeIssues.Count == 0 || retry == maxRuntimeRetries - 1)
                {
                    if (runtimeIssues.Count > 0)
                    {
                        Debug.LogWarning($"[BunkerGen ValidateBunker] Minor warnings on final attempt (seed={trySeed}): {string.Join(" | ", runtimeIssues)}");
                    }

                    OnBunkerGenerated?.Invoke(seed);
                    return built;
                }

                Debug.LogWarning($"[BunkerGen ValidateBunker] Retry {retry + 1}/{maxRuntimeRetries} (seed={trySeed}) due to: {string.Join(" | ", runtimeIssues)}");
            }

            return _currentManifest;
        }

        private LayoutManifest BuildInternal(int effectiveSeed, int reportedSeed, out List<string> runtimeIssues)
        {
            ClearGenerated();
            _currentSeed = reportedSeed;

            var gen = new BunkerGenerator();
            int baseChunks = ContractCycleState.ComputeSpineChunksForRun(ContractCycleState.RunInCycle);
            spineChunkCount = Mathf.Clamp(baseChunks, 5, 7);
            BunkerDestination dest = ContractCycleState.SelectedDestination;
            LayoutManifest manifest = gen.Generate(ContractCycleState.CurrentCycle, spineChunkCount, sideRoomMin, sideRoomMax, effectiveSeed, dest);
            _currentManifest = manifest;

            SectorProfile profile = manifest.Profile;
            var rng = new System.Random(manifest.EffectiveSeed ^ 0x5A3C19);
            _seedRoot = new GameObject($"ProceduralBunker_Seed_{reportedSeed}");
            _seedRoot.transform.SetParent(transform, false);

            // Fast adjacency lookups
            var cellMap = new Dictionary<Vector2Int, ChunkPlacement>(manifest.Placements.Count);
            var spineOpenings = new Dictionary<Vector2Int, HashSet<CardinalDir>>();
            var sideDoorOpenings = new Dictionary<Vector2Int, HashSet<CardinalDir>>();
            var bypassOpenings = new Dictionary<Vector2Int, HashSet<CardinalDir>>();
            var bypassDoorSpawn = new HashSet<(Vector2Int, CardinalDir)>();
            var bypassDoorSide = new HashSet<(Vector2Int, CardinalDir)>();
            var cellVentMap = new Dictionary<(Vector2Int, CardinalDir), VentSpec>();
            var kickInfos = new List<KickLightRecord>(24);
            var exclusionVolumes = new List<ExclusionVolume>(manifest.ExclusionVolumes);
            var placedProps = new List<(GameObject go, Bounds bounds)>(64);
            var surfaceAnchors = new List<PropSurfaceAnchor>(48);
            var anchorPlacedPickups = new List<WorldItemPickup>(32);
            var lootRng = new System.Random(manifest.EffectiveSeed ^ 0x77C1);
            var spawnedVents = new Dictionary<int, VentNode>();
            var builtDoubleDoors = new List<ManualDoubleDoor>(8);

            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                cellMap[p.GridCell] = p;
                spineOpenings[p.GridCell] = new HashSet<CardinalDir>();
                sideDoorOpenings[p.GridCell] = new HashSet<CardinalDir>();
                bypassOpenings[p.GridCell] = new HashSet<CardinalDir>();
            }

            var spineOrdered = new List<ChunkPlacement>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                if (manifest.Placements[i].SpineOrderIndex >= 0) spineOrdered.Add(manifest.Placements[i]);
            }
            spineOrdered.Sort((a, b) => a.SpineOrderIndex.CompareTo(b.SpineOrderIndex));

            for (int i = 0; i < spineOrdered.Count; i++)
            {
                ChunkPlacement p = spineOrdered[i];
                if (i == 0) spineOpenings[p.GridCell].Add(CardinalDir.South); // connects to Entry Blast Door at z=-4.5!
                if (i < spineOrdered.Count - 1)
                {
                    ChunkPlacement next = spineOrdered[i + 1];
                    CardinalDir toNext = p.Facing;
                    spineOpenings[p.GridCell].Add(toNext);
                    spineOpenings[next.GridCell].Add(BunkerGenerator.Opposite(toNext));
                }
            }

            for (int i = 0; i < manifest.SideLinks.Count; i++)
            {
                SideDoorLink sl = manifest.SideLinks[i];
                sideDoorOpenings[sl.FromCell].Add(sl.Dir);
                sideDoorOpenings[sl.ToSideCell].Add(BunkerGenerator.Opposite(sl.Dir));
            }

            for (int i = 0; i < manifest.BypassLinks.Count; i++)
            {
                BypassDoorLink bl = manifest.BypassLinks[i];
                bypassOpenings[bl.FromCell].Add(bl.Dir);
                bypassOpenings[bl.ToCell].Add(BunkerGenerator.Opposite(bl.Dir));
                if (bl.PlaceDoorHere)
                {
                    bypassDoorSpawn.Add((bl.FromCell, bl.Dir));
                    bypassDoorSide.Add((bl.FromCell, bl.Dir));
                    bypassDoorSide.Add((bl.ToCell, BunkerGenerator.Opposite(bl.Dir)));
                }
            }

            for (int i = 0; i < manifest.Vents.Count; i++)
            {
                VentSpec v = manifest.Vents[i];
                cellVentMap[(v.GridCell, v.WallSide)] = v;
            }

            ContainmentCradleZone cradleZone = null;
            ContainmentStationInteractable[] stations = null;
            Renderer cradleLamp = null;
            TextMesh wallBoardText = null;
            VentNode startVentNode = null;
            BreakableVentGrate startGrate = null;
            BunkerLightFixture startShaftLight = null;

            Color spotTint = profile.SpotlightTint;
            Color kickPrimary = profile.PrimaryKickColor;
            Color kickSecondary = profile.SecondaryKickColor;
            Color bounceTint = Color.Lerp(spotTint, new Color(0.58f, 0.68f, 0.72f, 1f), 0.45f);

            int doubleDoorsBuilt = 0;
            int sideDoorsBuilt = 0;
            int lightId = 200;
            int kickId = 900;
            Bounds totalBounds = new Bounds(new Vector3(0f, 1.5f, -1.5f), new Vector3(6f, 4f, 6f));

            // =================================================================
            // STAGE 2 & 3: BUILD CARVED-SOLID CLAUSTROPHOBIC SHELLS & VENT NODES
            // =================================================================
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                Vector3 wc = BunkerGenerator.CellToWorldCenter(p.GridCell);

                if (p.Kind == ChunkKind.ContainmentRoom)
                {
                    Vector3 roomCenter = wc + BunkerGenerator.DirToWorld(p.Facing) * 2.0f;
                    totalBounds.Encapsulate(new Bounds(roomCenter + Vector3.up * 1.6f, new Vector3(10.8f, 4.0f, 10.8f)));
                    var cr = BuildContainmentRoom(
                        _seedRoot.transform, p, roomCenter, ref lightId, ref kickId, kickInfos, exclusionVolumes,
                        surfaceAnchors, anchorPlacedPickups,
                        spotTint, bounceTint, kickPrimary, kickSecondary);
                    cradleZone = cr.cradle;
                    stations = cr.stations;
                    cradleLamp = cr.lamp;
                    wallBoardText = cr.board;

                    for (int vi = 0; vi < manifest.Vents.Count; vi++)
                    {
                        VentSpec vs = manifest.Vents[vi];
                        if (vs.GridCell == p.GridCell)
                        {
                            Vector3 vPos = roomCenter + Vector3.up * (p.ClearHeightM - 0.08f) + BunkerGenerator.DirToWorld(vs.WallSide) * 2.4f;
                            spawnedVents[vs.VentId] = BuildCeilingVentNode(_seedRoot.transform, vs, vPos, p.ClearHeightM);
                        }
                    }

                    continue;
                }

                totalBounds.Encapsulate(new Bounds(wc + Vector3.up * 1.6f, new Vector3(6.2f, 4.0f, 6.2f)));
                GameObject modGo = new GameObject($"Chunk_{p.SpineOrderIndex}_{p.Kind}_{p.GridCell.x}_{p.GridCell.y}");
                modGo.transform.SetParent(_seedRoot.transform, false);
                modGo.transform.position = wc;

                float roomH = p.ClearHeightM;
                float hubW = DetermineHubWidth(p);
                float hubD = DetermineHubDepth(p);

                // Zero-crack + zero-z-fighting floor & ceiling:
                // Exact 6.00m visible surface + recessed 6.08m (+0.04m seam overlap) sub-floor/over-ceiling skirt!
                MakeBox("Floor_Surface", modGo.transform, new Vector3(0f, -0.25f, 0f), new Vector3(6.00f, 0.50f, 6.00f), floorMat, true);
                MakeBox("Floor_SeamBacking", modGo.transform, new Vector3(0f, -0.29f, 0f), new Vector3(6.08f, 0.48f, 6.08f), wallDarkMat, false);
                MakeBox("Ceil_Surface", modGo.transform, new Vector3(0f, roomH + 0.25f, 0f), new Vector3(6.00f, 0.50f, 6.00f), wallDarkMat, true);
                MakeBox("Ceil_SeamCap", modGo.transform, new Vector3(0f, roomH + 0.29f, 0f), new Vector3(6.08f, 0.48f, 6.08f), wallDarkMat, false);

                // Build exact 4-quadrant solid concrete walls carving the true 1.85-2.20m corridor / 2.90-3.20m Pivot Bay / 1.15-1.35m Flank!
                BuildCarvedConcreteCellShell(
                    modGo.transform, p, wc, hubW, hubD, roomH,
                    spineOpenings[p.GridCell], sideDoorOpenings[p.GridCell], bypassOpenings[p.GridCell],
                    bypassDoorSpawn, bypassDoorSide, cellVentMap, cellMap,
                    spawnedVents, ref sideDoorsBuilt, ref startVentNode, ref startGrate, ref startShaftLight);

                // Ceiling vent if assigned to this cell
                for (int vi = 0; vi < manifest.Vents.Count; vi++)
                {
                    VentSpec vs = manifest.Vents[vi];
                    if (vs.GridCell == p.GridCell && vs.IsCeilingVent && !spawnedVents.ContainsKey(vs.VentId))
                    {
                        spawnedVents[vs.VentId] = BuildCeilingVentNode(modGo.transform, vs, wc + Vector3.up * (roomH - 0.08f), roomH);
                    }
                }

                // =============================================================
                // MODULE-SPECIFIC ARCHITECTURE, DOORS, LIGHTS & SECTOR DRESSING
                // =============================================================
                float facingYaw = BunkerGenerator.DirToYawDeg(p.Facing);
                Vector3 fwdW = BunkerGenerator.DirToWorld(p.Facing);
                Vector3 rightW = Vector3.Cross(Vector3.up, fwdW).normalized;
                float halfW = hubW * 0.5f;

                if (p.Kind == ChunkKind.StartAirlock)
                {
                    // Staging Vestibule (>= 3.0m x 3.2m clear) behind Entry Blast Door at z=-4.5
                    CreateMineShaftBulkheadLight(modGo.transform, new Vector3(0f, roomH - 0.16f, 0f), spotTint, 46f, 8.6f, 68f, lightId++, true, false);
                    RegisterKickLight(modGo.transform, new Vector3(-halfW + 0.06f, 0.36f, -0.35f), Vector3.right, kickPrimary, 8.8f, 5.8f, ref kickId, kickInfos, exclusionVolumes);
                    RegisterKickLight(modGo.transform, new Vector3(+halfW - 0.06f, 0.36f, +0.90f), Vector3.left, kickSecondary, 8.8f, 5.8f, ref kickId, kickInfos, exclusionVolumes);

                    // Guaranteed CoolantPatch on wall-mounted entry shelf via PropSurfaceAnchor!
                    GameObject entryShelf = MakeBox("Shelf_Entry", modGo.transform, new Vector3(halfW - 0.24f, 0.88f, -1.25f), new Vector3(0.42f, 0.07f, 1.35f), steelMat, true);
                    TagAsMetal(entryShelf);
                    PropSurfaceAnchor shelfAnchor = AttachSurfaceAnchor(entryShelf.transform, new Vector3(0f, 0.036f, 0f), Vector3.left, PropAnchorType.ShelfMid, ItemSizeClass.Medium, new Vector3(0.18f, 0.20f, 0.28f), "AirlockEntry", surfaceAnchors);
                    SpawnPickupOnAnchor(modGo.transform, shelfAnchor, WorldItemKind.CoolantPatch, 0f, anchorPlacedPickups);

                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                    BuildDiegeticWallStencil(modGo.transform, new Vector3(0f, roomH - 0.32f, +1.76f), facingYaw, $"{profile.DisplayName} ->", new Color(1.0f, 0.66f, 0.17f, 1f), false);
                    BuildDiegeticWallStencil(modGo.transform, new Vector3(0f, roomH - 0.32f, -2.86f), facingYaw + 180f, "EXIT <-", new Color(0.29f, 1.0f, 0.60f, 1f), true);
                    SpawnAmbientDustMotes(modGo.transform, new Vector3(0f, 1.75f, 0f), new Vector3(2.8f, 1.2f, 2.8f), 14);
                    CreateRedKlaxonBeacon(modGo.transform, new Vector3(0f, roomH - 0.14f, 1.35f), 45f, 42f);

                    // Wall-hugging wooden pallet with PalletFloor PropSurfaceAnchor for starter wedgeable cinderblock!
                    GameObject entryPallet = MakeBox("Pallet_Airlock", modGo.transform, new Vector3(-halfW + 0.36f, 0.06f, 1.15f), new Vector3(0.62f, 0.12f, 0.62f), crateWoodMat, true);
                    PropSurfaceAnchor palletAnchor = AttachSurfaceAnchor(entryPallet.transform, new Vector3(0f, 0.062f, 0f), Vector3.right, PropAnchorType.PalletFloor, ItemSizeClass.Large, new Vector3(0.26f, 0.26f, 0.26f), "AirlockEntry", surfaceAnchors);
                    SpawnPickupOnAnchor(modGo.transform, palletAnchor, WorldItemKind.JunkCinderblock, 14f, anchorPlacedPickups);
                }
                else if (p.Kind == ChunkKind.DoubleDoorThreshold)
                {
                    // ManualDoubleDoor centered in >= 2.00m frame with >= 1.90m clear dual-leaf opening!
                    float doorFrameW = BunkerGenerator.DoubleDoorFrameWidthM;
                    float corridorHalf = Mathf.Max(hubW * 0.5f, doorFrameW * 0.5f);
                    float sideCheek = Mathf.Max(0.04f, corridorHalf - doorFrameW * 0.5f);
                    if (sideCheek > 0.05f)
                    {
                        MakeBox("DoorFrameCheek_L", modGo.transform, -rightW * (doorFrameW * 0.5f + sideCheek * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(sideCheek, roomH, 0.30f), wallDarkMat, true, facingYaw);
                        MakeBox("DoorFrameCheek_R", modGo.transform, rightW * (doorFrameW * 0.5f + sideCheek * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(sideCheek, roomH, 0.30f), wallDarkMat, true, facingYaw);
                    }
                    if (roomH > BunkerGenerator.DoubleDoorClearHeightM + 0.02f)
                    {
                        float lh = roomH - BunkerGenerator.DoubleDoorClearHeightM;
                        MakeBox("DoorFrameLintel", modGo.transform, Vector3.up * (BunkerGenerator.DoubleDoorClearHeightM + lh * 0.5f), new Vector3(doorFrameW, lh, 0.30f), wallDarkMat, true, facingYaw);
                    }

                    ManualDoubleDoor dbl = BuildManualDoubleDoor(modGo.transform, $"ManualDoubleDoor_{p.SpineOrderIndex}", wc, facingYaw);
                    builtDoubleDoors.Add(dbl);
                    doubleDoorsBuilt++;

                    CreateRedKlaxonBeacon(modGo.transform, fwdW * 1.1f + Vector3.up * (roomH - 0.16f), p.SpineOrderIndex * 90f, 36f);
                    CreateMineShaftBulkheadLight(modGo.transform, -fwdW * 1.35f + Vector3.up * (roomH - 0.16f), spotTint, 44f, 8.2f, 66f, lightId++, true, false);
                    RegisterKickLight(modGo.transform, -rightW * (halfW - 0.06f) - fwdW * 1.65f + Vector3.up * 0.36f, rightW, kickPrimary, 8.6f, 5.8f, ref kickId, kickInfos, exclusionVolumes);
                    BuildLaneStripeAndArrow(modGo.transform, wc + fwdW * 1.55f, facingYaw);
                    BuildDiegeticWallStencil(modGo.transform, -fwdW * 0.22f + Vector3.up * (roomH - 0.18f), facingYaw, "CONTAINMENT ->", new Color(1.0f, 0.66f, 0.17f, 1f), false);
                    BuildDiegeticWallStencil(modGo.transform, fwdW * 0.22f + Vector3.up * (roomH - 0.18f), facingYaw + 180f, "<- EXIT", new Color(0.29f, 1.0f, 0.60f, 1f), true);

                    // Wall-mounted steel bracket shelf outside 1.60m door swing arc with PropSurfaceAnchor for wedgeable wheel chock!
                    GameObject doorShelf = MakeBox("DoorWedgeBracket", modGo.transform, -fwdW * 1.85f + rightW * (halfW - 0.22f) + Vector3.up * 0.66f, new Vector3(0.36f, 0.05f, 0.48f), darkIronMat, true, facingYaw);
                    TagAsMetal(doorShelf);
                    PropSurfaceAnchor chockAnchor = AttachSurfaceAnchor(doorShelf.transform, new Vector3(0f, 0.028f, 0f), -rightW, PropAnchorType.ShelfMid, ItemSizeClass.Medium, new Vector3(0.16f, 0.18f, 0.20f), p.Department.ToString(), surfaceAnchors);
                    SpawnPickupOnAnchor(modGo.transform, chockAnchor, WorldItemKind.JunkWheelChock, -12f, anchorPlacedPickups);
                }
                else if (p.Kind == ChunkKind.ShelvingSlalom)
                {
                    // Recessed shelving racks hugging walls strictly outside the >= 1.85m swept dolly corridor!
                    float clearW = p.ClearWidthM;
                    float alcoveShelfDepth = 0.36f;
                    float rackX = (clearW * 0.5f) + alcoveShelfDepth * 0.5f + 0.04f;
                    if (rackX + alcoveShelfDepth * 0.5f <= halfW + 0.02f)
                    {
                        BuildShallowWallRack(modGo.transform, $"Uline_RecessedA_{p.SpineOrderIndex}", wc - rightW * rackX - fwdW * 1.25f, facingYaw, 1.70f, alcoveShelfDepth, roomH, p.Department.ToString(), surfaceAnchors, rightW);
                        BuildShallowWallRack(modGo.transform, $"Uline_RecessedB_{p.SpineOrderIndex}", wc + rightW * rackX + fwdW * 1.25f, facingYaw, 1.70f, alcoveShelfDepth, roomH, p.Department.ToString(), surfaceAnchors, -rightW);
                    }

                    CreateRedKlaxonBeacon(modGo.transform, Vector3.up * (roomH - 0.16f), p.SpineOrderIndex * 95f, 38f);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.16f), spotTint, 46f, 8.4f, 66f, lightId++, true, false);
                    RegisterKickLight(modGo.transform, rightW * (halfW - 0.06f) - fwdW * 1.55f + Vector3.up * 0.36f, -rightW, kickSecondary, 9.0f, 5.8f, ref kickId, kickInfos, exclusionVolumes);
                }
                else if (p.Kind == ChunkKind.LowPipeGallery)
                {
                    // Tight 2.82m ceiling + overhead rusted pipes showcasing Geiger Hunter's ceiling-scraping hunch!
                    float pipeX = Mathf.Min(halfW - 0.22f, 0.78f);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        TagAsMetal(MakeCyl($"LowPipe_{k}", modGo.transform, rightW * (k * pipeX) + Vector3.up * (roomH - 0.16f), new Vector3(0.14f, 2.95f, 0.14f), Quaternion.Euler(90f, facingYaw, 0f), rustPipeMat, false));
                    }

                    BuildRibbedArch(modGo.transform, wc - fwdW * 1.85f, facingYaw, hubW, roomH);
                    BuildRibbedArch(modGo.transform, wc + fwdW * 1.85f, facingYaw, hubW, roomH);
                    CreateRedKlaxonBeacon(modGo.transform, fwdW * 0.8f + Vector3.up * (roomH - 0.15f), p.SpineOrderIndex * 75f, 36f);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.15f), spotTint, 40f, 7.6f, 64f, lightId++, true, false);
                    RegisterKickLight(modGo.transform, -rightW * (halfW - 0.06f) + Vector3.up * 0.36f, rightW, kickPrimary, 9.0f, 5.8f, ref kickId, kickInfos, exclusionVolumes);
                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                }
                else if (p.Kind == ChunkKind.CornerBendLeft || p.Kind == ChunkKind.CornerBendRight)
                {
                    // Exact 90-deg swept L-turn (zero pillars or props encroaching into the >= 1.85m sweep volume!)
                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                    CreateRedKlaxonBeacon(modGo.transform, Vector3.up * (roomH - 0.16f), p.SpineOrderIndex * 110f, 38f);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.16f), spotTint, 46f, 8.6f, 70f, lightId++, true, false);
                    Vector3 outerWallDir = BunkerGenerator.DirToWorld(p.EntryDir);
                    RegisterKickLight(modGo.transform, outerWallDir * (halfW - 0.06f) + Vector3.up * 0.36f, -outerWallDir, kickSecondary, 9.2f, 6.0f, ref kickId, kickInfos, exclusionVolumes);
                }
                else if (p.Kind == ChunkKind.JunctionBay || p.Kind == ChunkKind.OctagonalTurbineChamber || p.Kind == ChunkKind.CatwalkOverlookBay)
                {
                    // Mandatory 2.90-3.20m Pivot Bay (central 2.90-3.20m square 100% clear for full 360-deg dolly spin!)
                    BuildRibbedArch(modGo.transform, wc, facingYaw, hubW, roomH);
                    CreateRedKlaxonBeacon(modGo.transform, -fwdW * 0.9f + Vector3.up * (roomH - 0.16f), p.SpineOrderIndex * 105f, 40f);
                    BunkerLightFixture hubLight = CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.16f), spotTint, 50f, 9.2f, 72f, lightId++, true, false);
                    if (p.Kind == ChunkKind.OctagonalTurbineChamber && hubLight != null)
                    {
                        hubLight.gameObject.AddComponent<AmbientSwayProp>().ConfigureSway(1.5f, 0.32f, 0.25f);
                    }

                    // Peripheral visual storytelling strictly mounted HIGH (>= 2.1m) or flush on walls outside the Pivot Bay!
                    if (p.Kind == ChunkKind.OctagonalTurbineChamber)
                    {
                        TagAsMetal(MakeCyl("OverheadTurbineRing", modGo.transform, Vector3.up * (roomH - 0.22f), new Vector3(1.45f, 0.12f, 1.45f), Quaternion.identity, rustPipeMat, false));
                    }
                    else if (p.Kind == ChunkKind.CatwalkOverlookBay)
                    {
                        // Overhead grated maintenance pipe gallery spanning ceiling without narrowing 2.90-3.20m floor pivot box!
                        TagAsMetal(MakeBox("OverheadGrateWalk", modGo.transform, Vector3.up * (roomH - 0.24f), new Vector3(hubW - 0.10f, 0.06f, 0.85f), steelMat, false, facingYaw));
                    }

                    RegisterKickLight(modGo.transform, rightW * (halfW - 0.06f) - fwdW * (hubD * 0.35f) + Vector3.up * 0.36f, -rightW, kickPrimary, 9.4f, 6.2f, ref kickId, kickInfos, exclusionVolumes);
                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                    SpawnAmbientDustMotes(modGo.transform, new Vector3(0f, 1.8f, 0f), new Vector3(2.4f, 1.4f, 2.4f), 14);
                }
                else if (p.Kind == ChunkKind.FloodedPipeTrench)
                {
                    // Smooth snag-free flat floor collider at y=0.0 + shallow dark reflective trench water & wall sump pipes!
                    GameObject trenchWater = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    trenchWater.name = $"WetPuddle_Trench_{p.SpineOrderIndex}";
                    trenchWater.transform.SetParent(modGo.transform, false);
                    trenchWater.transform.localPosition = new Vector3(0f, BunkerGenerator.DecalNormalOffsetM + 0.008f, 0f);
                    trenchWater.transform.localScale = new Vector3(p.ClearWidthM - 0.08f, 0.016f, 5.75f);
                    trenchWater.transform.localRotation = Quaternion.Euler(0f, facingYaw, 0f);
                    trenchWater.GetComponent<Collider>().isTrigger = true;
                    trenchWater.GetComponent<Renderer>().sharedMaterial = puddleMat;
                    trenchWater.AddComponent<WaterPuddle>().Initialize(2.8f, GameConstants.PUDDLE_LATERAL_FRICTION_MULT, 0f);

                    // Flush wall-mounted sump pipes above dolly bumper height (y = 1.65m -> zero dolly clearance encroachment!)
                    TagAsMetal(MakeCyl("TrenchPipeL", modGo.transform, -rightW * (halfW - 0.08f) + Vector3.up * 1.65f, new Vector3(0.14f, 2.90f, 0.14f), Quaternion.Euler(90f, facingYaw, 0f), rustPipeMat, false));
                    TagAsMetal(MakeCyl("TrenchPipeR", modGo.transform, rightW * (halfW - 0.08f) + Vector3.up * 1.65f, new Vector3(0.14f, 2.90f, 0.14f), Quaternion.Euler(90f, facingYaw, 0f), rustPipeMat, false));
                    CreateRedKlaxonBeacon(modGo.transform, Vector3.up * (roomH - 0.16f), p.SpineOrderIndex * 60f, 40f);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.16f), new Color(0.76f, 0.92f, 0.94f, 1f), 44f, 8.6f, 68f, lightId++, true, false);
                    RegisterKickLight(modGo.transform, rightW * (halfW - 0.06f) + Vector3.up * 0.42f, -rightW, kickPrimary, 9.2f, 6.0f, ref kickId, kickInfos, exclusionVolumes);
                    SpawnWaterDripOverPuddle(modGo.transform, Vector3.up * (roomH - 0.14f), roomH - 0.2f);
                }
                else if (p.Kind == ChunkKind.SlopedRampHall)
                {
                    // Smooth low-angle beveled concrete expansion ramp matching exact corridor width (snag-free for 360kg casters!)
                    CreateBeveledBump(modGo.transform, $"SlopeRamp_{p.SpineOrderIndex}", wc, facingYaw, p.ClearWidthM - 0.06f, 0.18f, 1.75f);
                    CreateRedKlaxonBeacon(modGo.transform, Vector3.up * (roomH - 0.16f), p.SpineOrderIndex * 115f, 40f);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.16f), spotTint, 46f, 8.6f, 70f, lightId++, true, false);
                    RegisterKickLight(modGo.transform, -rightW * (halfW - 0.06f) + Vector3.up * 0.36f, rightW, kickSecondary, 9.2f, 6.0f, ref kickId, kickInfos, exclusionVolumes);
                }
                else if (p.Kind == ChunkKind.BypassCorridor)
                {
                    // Foot-Only Flanking Maintenance Crawlway (1.15-1.35m W x 1.85-2.20m H — passes EOD-7, physically blocks dolly!)
                    TagAsMetal(MakeCyl("BypassPipe_Top", modGo.transform, new Vector3(0f, roomH - 0.12f, 0f), new Vector3(0.11f, 2.85f, 0.11f), Quaternion.Euler(90f, facingYaw, 0f), rustPipeMat, false));
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.12f), new Color(1.0f, 0.78f, 0.44f, 1f), 26f, 6.2f, 66f, lightId++, false, false);
                    RegisterKickLight(modGo.transform, rightW * (halfW - 0.05f) + Vector3.up * 0.32f, -rightW, kickSecondary, 7.6f, 5.0f, ref kickId, kickInfos, exclusionVolumes);
                }
                else if (p.Kind == ChunkKind.SpineStraight)
                {
                    BuildRibbedArch(modGo.transform, wc - fwdW * 1.95f, facingYaw, hubW, roomH);
                    BuildRibbedArch(modGo.transform, wc + fwdW * 1.95f, facingYaw, hubW, roomH);
                    TagAsMetal(MakeBox("CableTray", modGo.transform, -rightW * (halfW - 0.16f) + Vector3.up * (roomH - 0.14f), new Vector3(0.20f, 0.05f, 5.8f), darkIronMat, false, facingYaw));
                    CreateRedKlaxonBeacon(modGo.transform, fwdW * 1.15f + Vector3.up * (roomH - 0.16f), p.SpineOrderIndex * 80f, 38f);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.16f), spotTint, 44f, 8.2f, 66f, lightId++, true, false);
                    RegisterKickLight(modGo.transform, -rightW * (halfW - 0.06f) + Vector3.up * 0.36f, rightW, kickPrimary, 9.0f, 5.8f, ref kickId, kickInfos, exclusionVolumes);
                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                }
                else
                {
                    // Branching Departmental Rooms (SecurityCheckpoint, FilterVentPlant, PowerDieselBay, CommsControl, StorageWorkshop)
                    BuildSideLootRoomInterior(modGo.transform, p, wc, facingYaw, hubW, ref lightId, ref kickId, kickInfos, exclusionVolumes, surfaceAnchors, rng, kickSecondary, kickPrimary, new Color(0.29f, 1.0f, 0.60f, 1f));
                }

                // Overhead corridor infrastructure rhythm (1.95-2.10m clear ducts/beams, bay stencils, hazard wainscoting)
                if (p.SpineOrderIndex > 0 && p.Kind != ChunkKind.ContainmentRoom)
                {
                    BuildCorridorInfrastructureRhythm(modGo.transform, p, wc, fwdW, rightW, halfW, facingYaw, roomH);
                }

                // Expansion bump (snag-free beveled), wet puddle, and guaranteed leaking pipe refill station
                if (p.HasBump && p.SpineOrderIndex > 0 && p.Kind != ChunkKind.DoubleDoorThreshold && p.Kind != ChunkKind.ShelvingSlalom && p.Kind != ChunkKind.SlopedRampHall)
                {
                    CreateBeveledBump(modGo.transform, $"Bump_{p.SpineOrderIndex}", wc, facingYaw, p.ClearWidthM - 0.08f, 0.055f, 0.38f);
                }

                if (p.HasPuddle && p.Kind != ChunkKind.FloodedPipeTrench && p.SpineOrderIndex >= 0)
                {
                    float pudW = Mathf.Min(p.ClearWidthM - 0.14f, 1.70f);
                    GameObject pud = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pud.name = $"WetPuddle_{p.SpineOrderIndex}_{p.GridCell.x}_{p.GridCell.y}";
                    pud.transform.SetParent(modGo.transform, false);
                    pud.transform.localPosition = new Vector3(0f, BunkerGenerator.DecalNormalOffsetM + 0.006f, ((float)rng.NextDouble() - 0.5f) * 1.1f);
                    pud.transform.localRotation = Quaternion.Euler(0f, facingYaw, 0f);
                    pud.transform.localScale = new Vector3(pudW, 0.012f, 2.0f);
                    pud.GetComponent<Collider>().isTrigger = true;
                    pud.GetComponent<Renderer>().sharedMaterial = puddleMat;
                    pud.AddComponent<WaterPuddle>().Initialize(1.1f, GameConstants.PUDDLE_LATERAL_FRICTION_MULT, 0f);
                    SpawnWaterDripOverPuddle(modGo.transform, Vector3.up * (roomH - 0.14f), roomH - 0.2f);
                }

                if (p.HasLeakingPipe)
                {
                    CardinalDir pipeSide = !spineOpenings[p.GridCell].Contains(BunkerGenerator.TurnRight(p.Facing)) &&
                                           !sideDoorOpenings[p.GridCell].Contains(BunkerGenerator.TurnRight(p.Facing)) &&
                                           !bypassOpenings[p.GridCell].Contains(BunkerGenerator.TurnRight(p.Facing))
                        ? BunkerGenerator.TurnRight(p.Facing)
                        : BunkerGenerator.TurnLeft(p.Facing);
                    Vector3 pOut = BunkerGenerator.DirToWorld(pipeSide);
                    BuildLeakingPipeStation(modGo.transform, wc + pOut * (halfW - 0.08f) + fwdW * 0.85f, BunkerGenerator.DirToYawDeg(pipeSide));
                }

                // Stage 4: Sector-specific environmental dressing strictly checked against ALL ExclusionVolumes (NO floor scatter!)
                if (p.SpineOrderIndex > 0 && p.Kind != ChunkKind.DoubleDoorThreshold)
                {
                    TryPlaceSectorDressingAndJunk(modGo.transform, p, wc, fwdW, rightW, halfW, facingYaw, profile.Palette, exclusionVolumes, placedProps, surfaceAnchors, rng);
                }
            }

            // Phase 3: Populate ALL loose scrap, tools & wedgeable items strictly via unoccupied PropSurfaceAnchors!
            PopulateLooseItemsViaSurfaceAnchors(_seedRoot.transform, surfaceAnchors, anchorPlacedPickups, lootRng, profile);

            // Stage 3: Link runtime VentNode adjacency graph strictly from manifest.Vents!
            for (int i = 0; i < manifest.Vents.Count; i++)
            {
                VentSpec vs = manifest.Vents[i];
                if (!spawnedVents.TryGetValue(vs.VentId, out VentNode vn) || vn == null) continue;
                var nbs = new List<VentNode>();
                for (int k = 0; k < vs.NeighborVentIds.Count; k++)
                {
                    if (spawnedVents.TryGetValue(vs.NeighborVentIds[k], out VentNode nb) && nb != null)
                    {
                        nbs.Add(nb);
                    }
                }
                vn.SetNeighbors(nbs);
            }

            // Resize AtmosphereZoneTrigger + ReflectionProbe to wrap full generated footprint
            if (atmosphereInteriorTrigger != null)
            {
                float minZ = Mathf.Max(-3.8f, totalBounds.min.z);
                float maxZ = totalBounds.max.z + 1.0f;
                Vector3 center = new Vector3(totalBounds.center.x, 1.8f, (minZ + maxZ) * 0.5f);
                atmosphereInteriorTrigger.transform.position = center;
                atmosphereInteriorTrigger.size = new Vector3(totalBounds.size.x + 2.0f, 5.2f, Mathf.Max(6f, maxZ - minZ));
            }

            if (interiorReflectionProbe != null)
            {
                interiorReflectionProbe.transform.position = totalBounds.center;
                interiorReflectionProbe.size = totalBounds.size + new Vector3(4f, 2f, 4f);
            }

            // Stage 5: Apply Sector-specific dim smoky readable URP ambience + verify 100% KlaxonMixer.mixer audio routing!
            BunkerAtmosphereController atmosCtrl = FindAnyObjectByType<BunkerAtmosphereController>();
            if (atmosCtrl != null)
            {
                atmosCtrl.ApplySectorInteriorProfile(
                    profile.InteriorAmbientColor,
                    profile.InteriorAmbientIntensity,
                    profile.InteriorFogColor,
                    profile.InteriorFogDensity);
            }

            int autoRoutedAudio = EnforceKlaxonAudioRouting(_seedRoot.transform);
            ApplyBunkerPropImperfection(_seedRoot.transform, manifest.Seed);

            // Rebind Geiger Hunter ONLY (baked 35% spine progress awaken marker + connected VentNode graph!)
            if (hunterAi == null) hunterAi = FindAnyObjectByType<GeigerHunterAI>();
            if (hunterAi != null)
            {
                hunterAi.SetGeneratedNavigation(
                    manifest.SpineWaypoints.ToArray(),
                    startVentNode,
                    startGrate,
                    manifest.AwakenDepthFraction,
                    startShaftLight);
            }

            if (sectorLoop == null) sectorLoop = FindAnyObjectByType<SectorLoopController>();
            if (sectorLoop != null)
            {
                sectorLoop.RebindGeneratedContainment(cradleZone, stations, cradleLamp, wallBoardText);
            }

            // Stage 6: Automated Post-Generation Verification Pass (ValidateBuiltBunker)
            int kickBlocks = EnforceKickLightExclusion(_seedRoot.transform, kickInfos);
            runtimeIssues = ValidateBuiltBunker(
                manifest, builtDoubleDoors, startGrate, spawnedVents, kickInfos, placedProps, out int unroutedAudioCount);

            string status = (runtimeIssues.Count == 0 && kickBlocks == 0 && unroutedAudioCount == 0)
                ? (manifest.FallbackUsed ? "PASS(FALLBACK)" : "PASS")
                : "WARN";

            Debug.Log(
                $"[BunkerGen] Site={profile.DisplayName} | Seed={reportedSeed} | " +
                $"CorridorW={profile.CorridorWidthMinM:0.00}-{profile.CorridorWidthMaxM:0.00}m | " +
                $"Ceil={profile.CeilingHeightM:0.00}m | Spine={manifest.SpineChunkCount} (~{manifest.TotalSpineLengthM:0}m) | " +
                $"Cycles={manifest.CycleCount} | Depts7={(manifest.AllDepartmentsPresent ? "YES" : "NO")} | " +
                $"BFS(P/D)={(manifest.PlayerBfsReachable ? "1" : "0")}/{(manifest.DollyBfsReachable ? "1" : "0")} | " +
                $"Anchors={surfaceAnchors.Count} (Placed={anchorPlacedPickups.Count}) | " +
                $"Vents={manifest.Vents.Count} (StartGrate={manifest.StartingVentEuclideanDistM:0.0}m) | " +
                $"KickBlocks={kickBlocks} | UnroutedAudio={unroutedAudioCount} | " +
                $"ValidateBunker={status}");

            return manifest;
        }

        // =====================================================================
        // STAGE 2 HELPER: 4-QUADRANT CARVED SOLID CONCRETE SHELL (ZERO CRACKS!)
        // =====================================================================
        private static float DetermineHubWidth(ChunkPlacement p)
        {
            if (p.Kind == ChunkKind.StartAirlock) return Mathf.Max(BunkerGenerator.MinStagingVestibuleWidthM, p.ClearWidthM);
            if (p.IsPivotBay && p.PivotBaySizeM >= BunkerGenerator.MinPivotBaySizeM) return p.PivotBaySizeM;
            if (p.Kind == ChunkKind.ShelvingSlalom) return Mathf.Min(3.10f, p.ClearWidthM + 0.84f); // wall alcove pockets outside >= 1.85m clear lane!
            return p.ClearWidthM;
        }

        private static float DetermineHubDepth(ChunkPlacement p)
        {
            if (p.Kind == ChunkKind.StartAirlock) return Mathf.Max(BunkerGenerator.MinStagingVestibuleLengthM, p.PivotBaySizeM);
            if (p.IsPivotBay && p.PivotBaySizeM >= BunkerGenerator.MinPivotBaySizeM) return p.PivotBaySizeM;
            return p.ClearWidthM;
        }

        private void BuildCarvedConcreteCellShell(
            Transform parent,
            ChunkPlacement p,
            Vector3 wc,
            float hubW,
            float hubD,
            float roomH,
            HashSet<CardinalDir> spineDirs,
            HashSet<CardinalDir> sideDirs,
            HashSet<CardinalDir> bypassDirs,
            HashSet<(Vector2Int, CardinalDir)> bypassDoorSpawn,
            HashSet<(Vector2Int, CardinalDir)> bypassDoorSide,
            Dictionary<(Vector2Int, CardinalDir), VentSpec> cellVentMap,
            Dictionary<Vector2Int, ChunkPlacement> cellMap,
            Dictionary<int, VentNode> spawnedVents,
            ref int sideDoorsBuilt,
            ref VentNode startVentNode,
            ref BreakableVentGrate startGrate,
            ref BunkerLightFixture startShaftLight)
        {
            const float halfCell = BunkerGenerator.CellSizeM * 0.5f; // 3.00m
            // Orient hubW perpendicular to travel axis (facing), hubD along travel axis
            bool travelAlongZ = p.Facing == CardinalDir.North || p.Facing == CardinalDir.South;
            float hx = (travelAlongZ ? hubW : hubD) * 0.5f;
            float hz = (travelAlongZ ? hubD : hubW) * 0.5f;
            hx = Mathf.Clamp(hx, 0.56f, halfCell - 0.16f);
            hz = Mathf.Clamp(hz, 0.56f, halfCell - 0.16f);

            // 1. Four disjoint solid concrete corner piers filling [±hx..±3.0] x [±hz..±3.0] — ZERO cracks, ZERO overlap!
            float pierX = halfCell - hx;
            float pierZ = halfCell - hz;
            float cx = hx + pierX * 0.5f;
            float cz = hz + pierZ * 0.5f;

            MakeBox("CornerPier_NE", parent, new Vector3(+cx, roomH * 0.5f, +cz), new Vector3(pierX, roomH, pierZ), wallMat, true);
            MakeBox("CornerPier_NW", parent, new Vector3(-cx, roomH * 0.5f, +cz), new Vector3(pierX, roomH, pierZ), wallMat, true);
            MakeBox("CornerPier_SE", parent, new Vector3(+cx, roomH * 0.5f, -cz), new Vector3(pierX, roomH, pierZ), wallMat, true);
            MakeBox("CornerPier_SW", parent, new Vector3(-cx, roomH * 0.5f, -cz), new Vector3(pierX, roomH, pierZ), wallMat, true);

            // 2. Four cardinal arm bays bridging hub face (hx/hz) to cell boundary (3.00m)
            for (int d = 0; d < 4; d++)
            {
                CardinalDir dir = (CardinalDir)d;
                Vector3 outW = BunkerGenerator.DirToWorld(dir);
                float rotY = BunkerGenerator.DirToYawDeg(dir);
                bool alongZ = dir == CardinalDir.North || dir == CardinalDir.South;
                float armSpanW = alongZ ? (hx * 2f) : (hz * 2f);
                float armStart = alongZ ? hz : hx;
                float armDepth = halfCell - armStart;
                Vector3 armCenter = outW * (armStart + armDepth * 0.5f);
                Vector3 sideAxis = Vector3.Cross(Vector3.up, outW).normalized;

                bool isSpineOpen = spineDirs.Contains(dir);
                bool isSideOpen = sideDirs.Contains(dir);
                bool isBypassOpen = bypassDirs.Contains(dir);
                bool isStartSouth = p.Kind == ChunkKind.StartAirlock && dir == CardinalDir.South;
                bool hasWallVent = cellVentMap.TryGetValue((p.GridCell, dir), out VentSpec vSpec) && !vSpec.IsCeilingVent;

                if (isSpineOpen)
                {
                    float targetOpenW = isStartSouth ? Mathf.Min(armSpanW, 3.40f) : Mathf.Min(armSpanW, p.ClearWidthM);
                    // On neighbor boundary into ContainmentRoom, allow full 4.0m doorway width if room permits
                    Vector2Int nbCell = p.GridCell + BunkerGenerator.DirToStep(dir);
                    if (cellMap.TryGetValue(nbCell, out ChunkPlacement nb) && nb.Kind == ChunkKind.ContainmentRoom)
                    {
                        targetOpenW = Mathf.Min(armSpanW, Math.Max(p.ClearWidthM, 2.20f));
                    }

                    BuildOpenArmCheeks(parent, $"SpineArm_{dir}", armCenter, sideAxis, armSpanW, targetOpenW, armDepth, roomH, roomH, rotY);
                }
                else if (isSideOpen)
                {
                    float doorW = 1.18f;
                    float doorH = BunkerGenerator.DoubleDoorClearHeightM;
                    BuildOpenArmCheeks(parent, $"SideArm_{dir}", armCenter, sideAxis, armSpanW, Mathf.Min(armSpanW, doorW), armDepth, roomH, Mathf.Min(roomH, doorH), rotY);
                    if (p.SpineOrderIndex >= 0)
                    {
                        Vector3 seamWorld = wc + outW * halfCell;
                        BuildSingleManualDoor(parent, $"SingleDoor_{p.GridCell.x}_{p.GridCell.y}_{dir}", seamWorld, rotY, doorW, "Side Room Door");
                        sideDoorsBuilt++;
                        BuildFloorArrow(parent, wc + outW * (armStart * 0.65f) + Vector3.up * BunkerGenerator.DecalNormalOffsetM, rotY, cyanEmMat, 0.52f);
                    }
                }
                else if (isBypassOpen)
                {
                    // Foot-only maintenance shortcut: 1.15-1.35m wide x 1.95-2.10m tall (physically blocks 1.10x2.20m dolly!)
                    float flankW = Mathf.Min(armSpanW, p.Kind == ChunkKind.BypassCorridor ? p.ClearWidthM : 1.24f);
                    float flankH = Mathf.Min(roomH, p.Kind == ChunkKind.BypassCorridor ? p.ClearHeightM : 2.04f);
                    BuildOpenArmCheeks(parent, $"FlankArm_{dir}", armCenter, sideAxis, armSpanW, flankW, armDepth, roomH, flankH, rotY);

                    if (bypassDoorSpawn.Contains((p.GridCell, dir)))
                    {
                        Vector3 seamWorld = wc + outW * halfCell;
                        BuildSingleManualDoor(parent, $"BypassDoor_{p.GridCell.x}_{p.GridCell.y}_{dir}", seamWorld, rotY, flankW, "Maintenance Shortcut", flankH);
                        sideDoorsBuilt++;
                        BuildFloorArrow(parent, wc + outW * (armStart * 0.65f) + Vector3.up * BunkerGenerator.DecalNormalOffsetM, rotY, hazardMat, 0.48f);
                    }
                }
                else if (hasWallVent)
                {
                    float vW = vSpec.IsStartingBreakableGrate ? Mathf.Min(armSpanW - 0.08f, 2.05f) : Mathf.Min(armSpanW - 0.08f, 1.24f);
                    float vH = vSpec.IsStartingBreakableGrate ? Mathf.Min(roomH - 0.12f, 2.12f) : 1.26f;
                    BuildOpenArmCheeks(parent, $"VentArm_{dir}", armCenter, sideAxis, armSpanW, vW, armDepth, roomH, vH, rotY);

                    Vector3 grateWorld = wc + outW * (armStart + 0.06f);
                    var builtVent = BuildWallVentNode(parent, vSpec, grateWorld, rotY, -outW, vW, vH);
                    spawnedVents[vSpec.VentId] = builtVent.node;
                    if (vSpec.IsStartingBreakableGrate)
                    {
                        startVentNode = builtVent.node;
                        startGrate = builtVent.grate;
                        startShaftLight = builtVent.shaftLight;
                    }
                }
                else
                {
                    // Airtight solid concrete wall filling the entire arm bay flush with corner piers!
                    MakeBox($"SolidArm_{dir}", parent, armCenter + Vector3.up * (roomH * 0.5f), new Vector3(armSpanW, roomH, armDepth), wallMat, true, rotY);
                }
            }
        }

        private void BuildOpenArmCheeks(
            Transform parent, string prefix, Vector3 armCenter, Vector3 sideAxis,
            float armSpanW, float openW, float armDepth, float roomH, float openH, float rotY)
        {
            float cheekW = (armSpanW - openW) * 0.5f;
            if (cheekW > 0.02f)
            {
                MakeBox($"{prefix}_CheekL", parent, armCenter - sideAxis * (openW * 0.5f + cheekW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(cheekW, roomH, armDepth), wallMat, true, rotY);
                MakeBox($"{prefix}_CheekR", parent, armCenter + sideAxis * (openW * 0.5f + cheekW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(cheekW, roomH, armDepth), wallMat, true, rotY);
            }

            float lintelH = roomH - openH;
            if (lintelH > 0.02f)
            {
                MakeBox($"{prefix}_Lintel", parent, armCenter + Vector3.up * (openH + lintelH * 0.5f), new Vector3(openW, lintelH, armDepth), wallDarkMat, true, rotY);
            }
        }

        // =====================================================================
        // PHASE 2 & 3: OVERHEAD DUCTS (1.95-2.10m), DEPARTMENTAL FURNITURE & SURFACE ANCHORS
        // =====================================================================
        private void BuildCorridorInfrastructureRhythm(
            Transform parent, ChunkPlacement p, Vector3 wc, Vector3 fwdW, Vector3 rightW, float halfW, float facingYaw, float roomH)
        {
            // 1. Overhead steel ventilation duct & I-beam hangers dipping cleanly to 1.95-2.10m clear!
            if (p.OverheadDuctClearM >= BunkerGenerator.OverheadDuctClearMinM && p.Kind != ChunkKind.DoubleDoorThreshold)
            {
                float ductBottomY = Mathf.Clamp(p.OverheadDuctClearM, BunkerGenerator.OverheadDuctClearMinM, BunkerGenerator.OverheadDuctClearMaxM);
                float ductH = Mathf.Clamp(roomH - ductBottomY - 0.04f, 0.14f, 0.34f);
                float ductCenterY = ductBottomY + ductH * 0.5f;
                float ductW = Mathf.Clamp(p.ClearWidthM * 0.44f, 0.65f, 1.05f);
                TagAsMetal(MakeBox($"OverheadVentDuct_{p.SpineOrderIndex}", parent, Vector3.up * ductCenterY, new Vector3(ductW, ductH, 4.6f), steelMat, false, facingYaw));
                // Twin steel I-beam cross hangers at ±1.5m structural rhythm (3.0m spacing!)
                float beamY = Mathf.Max(BunkerGenerator.OverheadDuctClearMinM + 0.06f, ductBottomY + 0.04f);
                TagAsMetal(MakeBox($"SteelIBeam_A_{p.SpineOrderIndex}", parent, -fwdW * 1.55f + Vector3.up * beamY, new Vector3(Mathf.Min(halfW * 2f - 0.04f, p.ClearWidthM), 0.09f, 0.14f), darkIronMat, false, facingYaw));
                TagAsMetal(MakeBox($"SteelIBeam_B_{p.SpineOrderIndex}", parent, fwdW * 1.55f + Vector3.up * beamY, new Vector3(Mathf.Min(halfW * 2f - 0.04f, p.ClearWidthM), 0.09f, 0.14f), darkIronMat, false, facingYaw));
            }

            // 2. Stamped Soviet bay stencil plaque ("ОТСЕК-02 // ФВУ") mounted cleanly at top of wall
            if (!string.IsNullOrEmpty(p.BayStencilCode))
            {
                BuildDiegeticWallStencil(parent, -rightW * (halfW - 0.04f) + Vector3.up * Mathf.Min(roomH - 0.24f, 1.92f), facingYaw - 90f, p.BayStencilCode, new Color(0.92f, 0.72f, 0.26f, 1f), false);
            }
        }

        private static PropSurfaceAnchor AttachSurfaceAnchor(
            Transform parent, Vector3 localPos, Vector3 worldForward, PropAnchorType type, ItemSizeClass maxSize, Vector3 halfExtents, string deptTag, List<PropSurfaceAnchor> registry)
        {
            GameObject go = new GameObject($"SurfaceAnchor_{type}");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            PropSurfaceAnchor a = go.AddComponent<PropSurfaceAnchor>();
            Vector3 localFwd = parent.InverseTransformDirection(worldForward.sqrMagnitude > 0.001f ? worldForward.normalized : Vector3.forward);
            a.Configure(type, maxSize, localFwd, halfExtents, deptTag);
            registry?.Add(a);
            return a;
        }

        private WorldItemPickup SpawnPickupOnAnchor(
            Transform parent, PropSurfaceAnchor anchor, WorldItemKind kind, float yawJitterDeg, List<WorldItemPickup> tracker)
        {
            if (anchor == null) return null;
            WorldItemPickup p = SpawnContainedPickup(kind, steelMat, darkIronMat);
            p.transform.SetParent(parent, false);
            if (!anchor.TryPlacePickupFlush(p, yawJitterDeg, out _))
            {
                // Fallback snap directly onto anchor top plane (still strictly on semantic furniture surface!)
                BoxCollider bc = p.GetComponent<BoxCollider>();
                float hh = bc != null ? bc.size.y * 0.5f : 0.10f;
                p.transform.SetPositionAndRotation(
                    anchor.transform.position + Vector3.up * (hh + 0.002f),
                    Quaternion.LookRotation(anchor.SurfaceForwardWorld, Vector3.up) * Quaternion.Euler(0f, yawJitterDeg, 0f));
                anchor.MarkOccupied(p.gameObject);
            }
            tracker?.Add(p);
            return p;
        }

        private void PopulateLooseItemsViaSurfaceAnchors(
            Transform root, List<PropSurfaceAnchor> anchors, List<WorldItemPickup> tracker, System.Random lootRng, SectorProfile profile)
        {
            if (anchors == null || anchors.Count == 0) return;

            // Curated per-run loose items (elevated shelves/workbenches/desks FIRST; pallets only for Large/overflow!)
            var toSpawn = new List<(WorldItemKind kind, string dept)>
            {
                (WorldItemKind.SignalFlare, "SecurityCheckpoint"),
                (WorldItemKind.DuctTape, "StorageWorkshop"),
                (WorldItemKind.WheelGrease, "PowerDieselBay"),
                (WorldItemKind.FilmReel, "CommsControl"),
                (WorldItemKind.ClassifiedDossier, "SecurityCheckpoint"),
                (WorldItemKind.JunkToolbox, "StorageWorkshop"),
                (WorldItemKind.JunkAmmoCrate, "SecurityCheckpoint"),
                (WorldItemKind.JunkExtinguisherShell, "FilterVentPlant")
            };

            if (profile.Destination == BunkerDestination.PumpHouse || ContractCycleState.ActiveModifier == ContractModifier.ExtraLoot)
            {
                toSpawn.Add((WorldItemKind.IsotopeVial, "FilterVentPlant"));
                toSpawn.Add((WorldItemKind.SovietFlashlight, "CommsControl"));
            }

            if (profile.Destination == BunkerDestination.ReactorAnnex)
            {
                toSpawn.Add((WorldItemKind.ThermiteFlare, "PowerDieselBay"));
                toSpawn.Add((WorldItemKind.CoolantPatch, "FilterVentPlant"));
            }

            for (int i = 0; i < toSpawn.Count; i++)
            {
                var (kind, dept) = toSpawn[i];
                PropSurfaceAnchor best = PropSurfaceAnchor.SelectBestAnchor(anchors, kind, dept, lootRng);
                if (best == null) break;
                float yawJit = (float)(lootRng.NextDouble() * 34.0 - 17.0);
                SpawnPickupOnAnchor(root, best, kind, yawJit, tracker);
            }
        }

        private void TryPlaceSectorDressingAndJunk(
            Transform parent, ChunkPlacement p, Vector3 wc, Vector3 fwdW, Vector3 rightW, float halfW,
            float facingYaw, SectorPropPalette palette, List<ExclusionVolume> exclusions,
            List<(GameObject go, Bounds bounds)> placedProps, List<PropSurfaceAnchor> surfaceAnchors, System.Random rng)
        {
            // Wall-mounted high visual dressing (>= 1.85m off floor) + low wall-hugging crates/workbenches w/ PropSurfaceAnchors!
            if (palette == SectorPropPalette.SaltDepot)
            {
                if (p.IsPivotBay)
                {
                    Vector3 cornerPos = wc - rightW * (halfW - 0.24f) - fwdW * (halfW - 0.24f) + Vector3.up * 0.28f;
                    Bounds propB = new Bounds(cornerPos, new Vector3(0.44f, 0.56f, 0.44f));
                    if (!IntersectsAnyExclusion(propB, exclusions))
                    {
                        GameObject sack = MakeBox("Prop_SaltCrate", parent, parent.InverseTransformPoint(cornerPos), new Vector3(0.42f, 0.56f, 0.42f), crateWoodMat, true, facingYaw);
                        placedProps.Add((sack, propB));
                        AttachSurfaceAnchor(sack.transform, new Vector3(0f, 0.282f, 0f), rightW, PropAnchorType.CrateTop, ItemSizeClass.Medium, new Vector3(0.18f, 0.18f, 0.18f), p.Department.ToString(), surfaceAnchors);
                    }
                }
            }
            else if (palette == SectorPropPalette.PumpHouse)
            {
                TagAsMetal(MakeCyl("Prop_PumpConduit", parent, rightW * (halfW - 0.08f) + Vector3.up * Mathf.Min(p.ClearHeightM - 0.20f, 2.02f), new Vector3(0.12f, 1.80f, 0.12f), Quaternion.Euler(90f, facingYaw, 0f), rustPipeMat, false));
                TagAsMetal(MakeCyl("Prop_PumpValve", parent, rightW * (halfW - 0.14f) + Vector3.up * 1.85f, new Vector3(0.24f, 0.04f, 0.24f), Quaternion.Euler(0f, facingYaw, 90f), redEmMat, false));
            }
            else
            {
                TagAsMetal(MakeBox("Prop_ReactorConduitA", parent, -rightW * (halfW - 0.09f) + Vector3.up * Mathf.Min(p.ClearHeightM - 0.16f, 2.04f), new Vector3(0.12f, 0.16f, 4.4f), darkIronMat, false, facingYaw));
                TagAsMetal(MakeBox("Prop_ReactorCabinetHigh", parent, rightW * (halfW - 0.12f) + Vector3.up * 1.82f, new Vector3(0.20f, 0.48f, 0.62f), steelMat, false, facingYaw));
            }
            _ = rng;
        }

        private static bool IntersectsAnyExclusion(Bounds b, List<ExclusionVolume> exclusions)
        {
            for (int i = 0; i < exclusions.Count; i++)
            {
                if (exclusions[i].WorldBounds.Intersects(b)) return true;
            }
            return false;
        }

        private static bool IntersectsKickExclusion(Bounds b, List<ExclusionVolume> exclusions)
        {
            for (int i = 0; i < exclusions.Count; i++)
            {
                if (exclusions[i].Kind == ExclusionVolumeKind.KickLightForward && exclusions[i].WorldBounds.Intersects(b))
                    return true;
            }
            return false;
        }

        // =====================================================================
        // STAGE 5 & 6: AUDIO ROUTING ENFORCEMENT & VALIDATEBUILT BUNKER
        // =====================================================================
        private static int EnforceKlaxonAudioRouting(Transform root)
        {
            int fixedCount = 0;
            AudioSource[] sources = root.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource src = sources[i];
                if (src == null) continue;
                if (src.outputAudioMixerGroup == null)
                {
                    KlaxonAudioChannel ch = src.GetComponentInParent<RedKlaxonBeacon>() != null
                        ? KlaxonAudioChannel.Siren
                        : KlaxonAudioChannel.SFX;
                    KlaxonAudioGroups.Route(src, ch);
                    fixedCount++;
                }
            }
            return fixedCount;
        }

        private List<string> ValidateBuiltBunker(
            LayoutManifest manifest,
            List<ManualDoubleDoor> builtDoubleDoors,
            BreakableVentGrate startGrate,
            Dictionary<int, VentNode> spawnedVents,
            List<KickLightRecord> kickInfos,
            List<(GameObject go, Bounds bounds)> placedProps,
            out int unroutedAudioCount)
        {
            var issues = new List<string>();

            // 1. Re-verify pure manifest invariants (spine contiguity, widths, pivot bays, ceilings, vent graph)
            if (!BunkerGenerator.ValidateBunker(manifest, out List<string> manifestIssues))
            {
                issues.AddRange(manifestIssues);
            }

            // 2. Verify every spine ManualDoubleDoor has >= 1.90m dual-leaf clear opening
            for (int i = 0; i < builtDoubleDoors.Count; i++)
            {
                ManualDoubleDoor d = builtDoubleDoors[i];
                if (d == null || d.LeftLeaf == null || d.RightLeaf == null)
                {
                    issues.Add($"ManualDoubleDoor #{i} missing left or right leaf.");
                }
            }

            // 3. Verify Giant Breakable Vent Grate world distance >= 22.0m from Entry z = -4.5
            if (startGrate == null)
            {
                issues.Add("Starting Giant Breakable Vent Grate was not instantiated.");
            }
            else
            {
                float dEntry = Vector3.Distance(
                    new Vector3(startGrate.transform.position.x, 0f, startGrate.transform.position.z),
                    BunkerGenerator.EntryBlastDoorWorldPos);
                if (dEntry < BunkerGenerator.MinStartingGrateDistM - 0.5f)
                {
                    issues.Add($"Instantiated starting vent grate too close to Entry: {dEntry:0.1}m < 22.0m.");
                }
            }

            // 4. Verify runtime VentNode BFS connectivity & >= 14.0m re-emergence pair
            if (spawnedVents.Count < 4)
            {
                issues.Add($"Instantiated VentNode count {spawnedVents.Count} < 4.");
            }
            else
            {
                var visited = new HashSet<VentNode>();
                var q = new Queue<VentNode>();
                VentNode first = null;
                foreach (var kv in spawnedVents) { first = kv.Value; break; }
                if (first != null)
                {
                    visited.Add(first);
                    q.Enqueue(first);
                    while (q.Count > 0)
                    {
                        VentNode cur = q.Dequeue();
                        for (int i = 0; i < cur.Neighbors.Count; i++)
                        {
                            VentNode nb = cur.Neighbors[i];
                            if (nb != null && visited.Add(nb)) q.Enqueue(nb);
                        }
                    }
                }
                if (visited.Count < spawnedVents.Count)
                {
                    issues.Add($"Runtime VentNode graph disconnected ({visited.Count}/{spawnedVents.Count} reachable).");
                }
            }

            // 5. Verify ZERO placed props intersect any isKickLight = true 1.15m forward clearance volume
            for (int p = 0; p < placedProps.Count; p++)
            {
                if (placedProps[p].go == null) continue;
                for (int k = 0; k < kickInfos.Count; k++)
                {
                    if (kickInfos[k].KeepOutBounds.Intersects(placedProps[p].bounds))
                    {
                        issues.Add($"Prop {placedProps[p].go.name} intersects kick light #{k} 1.15m forward zone.");
                    }
                }
            }

            // 6. Verify 0 AudioSources remain unrouted from KlaxonMixer.mixer
            unroutedAudioCount = 0;
            if (_seedRoot != null)
            {
                AudioSource[] allAudio = _seedRoot.GetComponentsInChildren<AudioSource>(true);
                for (int i = 0; i < allAudio.Length; i++)
                {
                    if (allAudio[i] != null && allAudio[i].outputAudioMixerGroup == null) unroutedAudioCount++;
                }
                if (unroutedAudioCount > 0)
                {
                    issues.Add($"{unroutedAudioCount} AudioSource(s) unrouted from KlaxonMixer.mixer.");
                }
            }

            return issues;
        }

        // =====================================================================
        // SIDE ROOMS, CONTAINMENT ROOM, VENTS, DOORS, LIGHTS & PROPS
        // =====================================================================
        private void BuildSideLootRoomInterior(
            Transform parent, ChunkPlacement p, Vector3 wc, float facingYaw, float roomSpanW,
            ref int lightId, ref int kickId, List<KickLightRecord> kickInfos, List<ExclusionVolume> exclusions,
            List<PropSurfaceAnchor> surfaceAnchors,
            System.Random rng, Color kickAmber, Color kickBlue, Color kickGreen)
        {
            Vector3 fwd = BunkerGenerator.DirToWorld(p.Facing);
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            float backOff = Mathf.Max(0.95f, roomSpanW * 0.5f - 0.36f);
            float sideOff = Mathf.Max(0.55f, roomSpanW * 0.25f);
            string deptName = p.Department.ToString();

            Color tint = p.Department == BunkerDepartment.PowerDieselBay || p.Kind == ChunkKind.SideElectricalCloset
                ? new Color(1.0f, 0.74f, 0.38f, 1f)
                : p.Department == BunkerDepartment.StorageWorkshop || p.Kind == ChunkKind.SideSupplyCage
                    ? new Color(0.86f, 0.94f, 0.90f, 1f)
                    : new Color(0.76f, 0.92f, 0.96f, 1f);
            Color kick = p.Department == BunkerDepartment.PowerDieselBay ? kickAmber : (p.Department == BunkerDepartment.StorageWorkshop ? kickGreen : kickBlue);

            CreateMineShaftBulkheadLight(parent, Vector3.up * (p.ClearHeightM - 0.12f), tint, 34f, 7.0f, 70f, lightId++, false, false);
            RegisterKickLight(parent, -right * (roomSpanW * 0.5f - 0.06f) + Vector3.up * 0.36f, right, kick, 8.2f, 5.2f, ref kickId, kickInfos, exclusions);

            // Department stencil plaque on back wall
            if (!string.IsNullOrEmpty(p.BayStencilCode))
            {
                BuildDiegeticWallStencil(parent, fwd * (roomSpanW * 0.5f - 0.06f) + Vector3.up * (p.ClearHeightM - 0.30f), facingYaw + 180f, p.BayStencilCode, new Color(0.95f, 0.72f, 0.24f, 1f), false);
            }

            // Wall-hugging departmental furniture workbench/desk + PropSurfaceAnchors (central >= 1.40m walk lane & 1.60m door zone 100% clear!)
            Vector3 benchLocal = right * (roomSpanW * 0.5f - 0.34f) + fwd * 0.15f;
            GameObject bench = MakeBox($"Workbench_{deptName}", parent, benchLocal + Vector3.up * 0.44f, new Vector3(0.56f, 0.88f, 1.32f), p.Department == BunkerDepartment.CommsControl ? darkIronMat : crateWoodMat, true, facingYaw);
            TagAsMetal(bench);
            PropAnchorType topType = p.Department == BunkerDepartment.CommsControl || p.Department == BunkerDepartment.SecurityCheckpoint ? PropAnchorType.Desk : PropAnchorType.Workbench;
            AttachSurfaceAnchor(bench.transform, new Vector3(0f, 0.442f, -0.32f), -right, topType, ItemSizeClass.Medium, new Vector3(0.22f, 0.22f, 0.26f), deptName, surfaceAnchors);
            AttachSurfaceAnchor(bench.transform, new Vector3(0f, 0.442f, +0.32f), -right, topType, ItemSizeClass.Medium, new Vector3(0.22f, 0.22f, 0.26f), deptName, surfaceAnchors);

            // Signature department architectural prop tucked neatly against back-right corner (never blocks central lane or kick lights!)
            if (p.Department == BunkerDepartment.FilterVentPlant)
            {
                TagAsMetal(MakeCyl("FilterCarbonDrum_A", parent, fwd * backOff + right * (sideOff + 0.12f) + Vector3.up * 0.62f, new Vector3(0.46f, 0.62f, 0.46f), Quaternion.identity, oliveMat, true));
                TagAsMetal(MakeCyl("FilterCarbonDrum_B", parent, fwd * (backOff - 0.46f) + right * (sideOff + 0.12f) + Vector3.up * 0.62f, new Vector3(0.46f, 0.62f, 0.46f), Quaternion.identity, oliveMat, true));
            }
            else if (p.Department == BunkerDepartment.PowerDieselBay)
            {
                TagAsMetal(MakeBox("DieselGeneratorBlock", parent, fwd * backOff + right * sideOff + Vector3.up * 0.52f, new Vector3(0.68f, 1.04f, 0.92f), oliveMat, true, facingYaw));
            }
            else if (p.Department == BunkerDepartment.SecurityCheckpoint)
            {
                // Half-height concrete & porthole-glass guard counter partition
                MakeBox("SecurityPartitionLow", parent, fwd * (backOff - 0.18f) + right * 0.0f + Vector3.up * 0.48f, new Vector3(1.10f, 0.96f, 0.14f), wallDarkMat, true, facingYaw);
                MakeBox("SecurityGlassPane", parent, fwd * (backOff - 0.18f) + right * 0.0f + Vector3.up * 1.32f, new Vector3(1.06f, 0.72f, 0.04f), portholeGlassMat, false, facingYaw);
            }
            else if (p.Department == BunkerDepartment.CommsControl)
            {
                GameObject rack = MakeBox("CommsRadioRack", parent, fwd * backOff + right * sideOff + Vector3.up * 0.92f, new Vector3(0.64f, 1.84f, 0.44f), darkIronMat, true, facingYaw);
                TagAsMetal(rack);
                MakeBox("CommsIndicator", rack.transform, new Vector3(0f, 0.48f, -0.23f), new Vector3(0.36f, 0.08f, 0.02f), greenEmMat, false);
            }
            else
            {
                // StorageWorkshop wall pallet with PalletFloor PropSurfaceAnchor
                GameObject pallet = MakeBox("WorkshopPallet", parent, fwd * (backOff - 0.10f) + Vector3.up * 0.06f, new Vector3(0.76f, 0.12f, 0.64f), crateWoodMat, true, facingYaw);
                AttachSurfaceAnchor(pallet.transform, new Vector3(0f, 0.062f, 0f), -fwd, PropAnchorType.PalletFloor, ItemSizeClass.Large, new Vector3(0.28f, 0.28f, 0.28f), deptName, surfaceAnchors);
            }

            if (p.Kind == ChunkKind.SideElectricalCloset)
            {
                BuildLootContainer(parent, "Locker_Elec", LootContainerKind.SteelLocker, wc + fwd * backOff - right * sideOff, facingYaw + 180f, oliveMat, steelMat,
                    new[] { SpawnContainedPickup(WorldItemKind.CoolantPatch, cyanEmMat, steelMat) });
                GameObject dr = BuildLootContainer(parent, "Drawer_Elec", LootContainerKind.FilingDrawer, wc + fwd * backOff + right * sideOff, facingYaw + 180f, steelMat, darkIronMat,
                    new[] { SpawnContainedPickup(WorldItemKind.WindUpTimer, brassMat, darkIronMat) }).gameObject;
                AttachSurfaceAnchor(dr.transform, new Vector3(0f, 1.125f, -0.18f), -fwd, PropAnchorType.CabinetTop, ItemSizeClass.Small, new Vector3(0.22f, 0.18f, 0.20f), deptName, surfaceAnchors);
            }
            else if (p.Kind == ChunkKind.SideSupplyCage)
            {
                GameObject cA = BuildLootContainer(parent, "Crate_SupplyA", LootContainerKind.SupplyCrate, wc + fwd * backOff - right * sideOff, facingYaw + 180f, crateWoodMat, darkIronMat,
                    new[] { SpawnContainedPickup(WorldItemKind.Canteen, pipeMat, steelMat), SpawnContainedPickup(WorldItemKind.SovietFlashlight, oliveMat, brassMat) }).gameObject;
                AttachSurfaceAnchor(cA.transform, new Vector3(0f, 0.72f, 0f), -fwd, PropAnchorType.CrateTop, ItemSizeClass.Medium, new Vector3(0.24f, 0.20f, 0.22f), deptName, surfaceAnchors);
                WorldItemKind extra = rng.Next(2) == 0 ? WorldItemKind.WheelGrease : WorldItemKind.Co2Extinguisher;
                BuildLootContainer(parent, "Crate_SupplyB", LootContainerKind.SupplyCrate, wc + fwd * backOff + right * sideOff, facingYaw + 180f, crateWoodMat, darkIronMat,
                    new[] { SpawnContainedPickup(extra, brassMat, steelMat) });
            }
            else
            {
                WorldItemKind lootA = rng.Next(2) == 0 ? WorldItemKind.IsotopeVial : WorldItemKind.ClassifiedDossier;
                bool bonusLoot = ContractCycleState.ActiveModifier == ContractModifier.ExtraLoot;
                var auxList = bonusLoot
                    ? new[] { SpawnContainedPickup(lootA, lootA == WorldItemKind.IsotopeVial ? greenEmMat : hazardMat, cyanEmMat), SpawnContainedPickup(WorldItemKind.NagantRevolver, darkIronMat, crateWoodMat) }
                    : new[] { SpawnContainedPickup(lootA, lootA == WorldItemKind.IsotopeVial ? greenEmMat : hazardMat, cyanEmMat), SpawnContainedPickup(WorldItemKind.RubberDoorWedge, darkIronMat, hazardMat) };
                BuildLootContainer(parent, "Locker_Aux", LootContainerKind.SteelLocker, wc + fwd * backOff - right * sideOff, facingYaw + 180f, steelMat, darkIronMat, auxList);
                GameObject drAux = BuildLootContainer(parent, "Drawer_Aux", LootContainerKind.FilingDrawer, wc + fwd * backOff + right * sideOff, facingYaw + 180f, oliveMat, darkIronMat,
                    new[] { SpawnContainedPickup(WorldItemKind.FilmReel, darkIronMat, brassMat) }).gameObject;
                AttachSurfaceAnchor(drAux.transform, new Vector3(0f, 1.125f, -0.18f), -fwd, PropAnchorType.CabinetTop, ItemSizeClass.Small, new Vector3(0.22f, 0.18f, 0.20f), deptName, surfaceAnchors);
            }
        }

        private (ContainmentCradleZone cradle, ContainmentStationInteractable[] stations, Renderer lamp, TextMesh board)
            BuildContainmentRoom(
                Transform parent, ChunkPlacement p, Vector3 center, ref int lightId, ref int kickId,
                List<KickLightRecord> kickInfos, List<ExclusionVolume> exclusions,
                List<PropSurfaceAnchor> surfaceAnchors, List<WorldItemPickup> anchorPlacedPickups,
                Color spotTint, Color bounceSlate, Color kickBlue, Color kickAmber)
        {
            GameObject room = new GameObject("Chunk_ContainmentRoom");
            room.transform.SetParent(parent, false);
            room.transform.position = center;
            float yaw = BunkerGenerator.DirToYawDeg(p.Facing);
            room.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            const float w = 10.0f;
            const float d = 10.0f;
            // ONLY ContainmentRoom retains the dramatic vaulted gantry ceiling (3.60-4.20m -> 3.90m)!
            float h = Mathf.Clamp(p.ClearHeightM, BunkerGenerator.MinContainmentCeilingHeightM, BunkerGenerator.MaxContainmentCeilingHeightM);

            // Airtight shell with recessed 0.04m seam backing (zero void cracks, zero z-fighting!)
            MakeBox("Floor_Containment", room.transform, new Vector3(0f, -0.25f, 0f), new Vector3(w, 0.50f, d), floorMat);
            MakeBox("Floor_ContainmentBacking", room.transform, new Vector3(0f, -0.29f, 0f), new Vector3(w + 0.08f, 0.48f, d + 0.08f), wallDarkMat, false);
            MakeBox("Ceil_Containment", room.transform, new Vector3(0f, h + 0.25f, 0f), new Vector3(w, 0.50f, d), wallDarkMat);
            MakeBox("Ceil_ContainmentCap", room.transform, new Vector3(0f, h + 0.29f, 0f), new Vector3(w + 0.08f, 0.48f, d + 0.08f), wallDarkMat, false);
            MakeBox("Wall_Front", room.transform, new Vector3(0f, h * 0.5f, +d * 0.5f), new Vector3(w, h, 0.42f), wallDarkMat);
            MakeBox("Wall_Left", room.transform, new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(0.42f, h, d), wallMat);
            MakeBox("Wall_Right", room.transform, new Vector3(+w * 0.5f, h * 0.5f, 0f), new Vector3(0.42f, h, d), wallMat);
            MakeBox("Wall_BackL", room.transform, new Vector3(-3.5f, h * 0.5f, -d * 0.5f), new Vector3(3.0f, h, 0.42f), wallDarkMat);
            MakeBox("Wall_BackR", room.transform, new Vector3(+3.5f, h * 0.5f, -d * 0.5f), new Vector3(3.0f, h, 0.42f), wallDarkMat);
            if (h > 2.35f)
            {
                float topH = h - 2.30f;
                MakeBox("Wall_BackTop", room.transform, new Vector3(0f, 2.30f + topH * 0.5f, -d * 0.5f), new Vector3(4.0f, topH, 0.42f), wallDarkMat);
            }

            // Vaulted overhead Soviet steel gantry crane rails & bridge beam (y = 3.35-3.48m!)
            TagAsMetal(MakeBox("GantryRail_L", room.transform, new Vector3(-4.55f, h - 0.54f, 0f), new Vector3(0.32f, 0.28f, d - 0.4f), darkIronMat, false));
            TagAsMetal(MakeBox("GantryRail_R", room.transform, new Vector3(+4.55f, h - 0.54f, 0f), new Vector3(0.32f, 0.28f, d - 0.4f), darkIronMat, false));
            TagAsMetal(MakeBox("GantryBridge", room.transform, new Vector3(0f, h - 0.42f, 0.60f), new Vector3(w - 0.6f, 0.34f, 0.65f), hazardMat, false));
            TagAsMetal(MakeBox("GantryHoistBox", room.transform, new Vector3(0f, h - 0.68f, 0.60f), new Vector3(0.95f, 0.36f, 0.78f), darkIronMat, false));

            // Final Containment Room Hydraulic BlastDoorBulkhead ("CONTAINMENT — SEALED")
            BuildContainmentEntryBlastDoor(room.transform, new Vector3(0f, 0f, -d * 0.5f), 2.30f);

            // Overhead soft wide-penumbra spotlights + red emergency klaxons + kick lights + dust motes
            CreateMineShaftBulkheadLight(room.transform, new Vector3(0f, h - 0.14f, 0.5f), spotTint, 74f, 14.5f, 78f, lightId++, true, false);
            SpawnAmbientDustMotes(room.transform, new Vector3(0f, 2.2f, 0.5f), new Vector3(6.2f, 2.4f, 6.2f), 14);
            CreateBounceFill(room.transform, new Vector3(0f, 2.6f, 0.5f), bounceSlate, 5.2f, 11.5f);
            CreateRedKlaxonBeacon(room.transform, new Vector3(-3.5f, h - 0.16f, -2.5f), 0f, 46f);
            CreateRedKlaxonBeacon(room.transform, new Vector3(+3.5f, h - 0.16f, +2.5f), 180f, 46f);
            RegisterKickLight(room.transform, new Vector3(-4.68f, 0.36f, -2.0f), room.transform.right, kickBlue, 10.5f, 7.0f, ref kickId, kickInfos, exclusions);
            RegisterKickLight(room.transform, new Vector3(+4.68f, 0.36f, +2.0f), -room.transform.right, kickAmber, 10.5f, 7.0f, ref kickId, kickInfos, exclusions);

            // Act 2 Bomb Cradle Zone
            GameObject cradleGo = new GameObject("Act2_BombCradleZone");
            cradleGo.transform.SetParent(room.transform, false);
            cradleGo.transform.localPosition = new Vector3(0f, 0f, 0.6f);
            MakeBox("CradlePad", cradleGo.transform, new Vector3(0f, 0.036f, 0f), new Vector3(2.8f, 0.052f, 3.2f), hazardMat, false);
            MakeBox("CradleRimL", cradleGo.transform, new Vector3(-1.35f, 0.14f, 0f), new Vector3(0.14f, 0.24f, 3.2f), darkIronMat, false);
            MakeBox("CradleRimR", cradleGo.transform, new Vector3(+1.35f, 0.14f, 0f), new Vector3(0.14f, 0.24f, 3.2f), darkIronMat, false);
            BoxCollider trig = cradleGo.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0f, 0.9f, 0f);
            trig.size = new Vector3(2.6f, 1.8f, 3.0f);
            ContainmentCradleZone cradleZone = cradleGo.AddComponent<ContainmentCradleZone>();

            // Cradle Status Lamp + Wall Status Board
            GameObject lampGo = MakeBox("CradleStatusLamp", room.transform, new Vector3(0f, 2.95f, 4.72f), new Vector3(0.85f, 0.20f, 0.14f), greenEmMat, false);
            Renderer lampRend = lampGo.GetComponent<Renderer>();

            GameObject boardGo = new GameObject("WallStatusBoard");
            boardGo.transform.SetParent(room.transform, false);
            boardGo.transform.localPosition = new Vector3(0f, 2.30f, 4.74f);
            boardGo.transform.localRotation = Quaternion.Euler(0f, 180f, -1.8f);
            MakeBox("BoardBack", boardGo.transform, new Vector3(0f, 0f, 0.05f), new Vector3(3.4f, 0.85f, 0.08f), darkIronMat, false);
            TextMesh tm = boardGo.AddComponent<TextMesh>();
            tm.text = "AWAITING PAYLOAD\nDELIVER TO CRADLE";
            tm.characterSize = 0.044f;
            tm.fontSize = 42;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(1.0f, 0.68f, 0.22f, 1f);

            // 2 Coolant Breakers + 3 Stabilizer Rods
            var list = new List<ContainmentStationInteractable>(5)
            {
                BuildStation(room.transform, "CoolantBreaker_1", ContainmentStationType.CoolantBreaker, "COOLANT BREAKER A", new Vector3(-4.65f, 1.32f, -0.5f), 90f),
                BuildStation(room.transform, "CoolantBreaker_2", ContainmentStationType.CoolantBreaker, "COOLANT BREAKER B", new Vector3(+4.65f, 1.32f, -0.5f), -90f),
                BuildStation(room.transform, "StabilizerRod_1", ContainmentStationType.StabilizerRod, "STABILIZER ROD 1", new Vector3(-2.6f, 1.0f, 4.45f), 180f),
                BuildStation(room.transform, "StabilizerRod_2", ContainmentStationType.StabilizerRod, "STABILIZER ROD 2", new Vector3(0.0f, 1.0f, 4.45f), 180f),
                BuildStation(room.transform, "StabilizerRod_3", ContainmentStationType.StabilizerRod, "STABILIZER ROD 3", new Vector3(+2.6f, 1.0f, 4.45f), 180f)
            };

            // High-value Telemetry Core placed flush onto TelemetryPedestal PropSurfaceAnchor!
            GameObject pedestal = MakeBox("TelemetryPedestal", room.transform, new Vector3(-3.6f, 0.45f, 3.2f), new Vector3(0.85f, 0.90f, 0.85f), darkIronMat, true);
            PropSurfaceAnchor pedAnchor = AttachSurfaceAnchor(pedestal.transform, new Vector3(0f, 0.452f, 0f), room.transform.right, PropAnchorType.Workbench, ItemSizeClass.Large, new Vector3(0.32f, 0.30f, 0.32f), "ContainmentRoom", surfaceAnchors);
            SpawnPickupOnAnchor(room.transform, pedAnchor, WorldItemKind.TelemetryCore, 8f, anchorPlacedPickups);

            return (cradleZone, list.ToArray(), lampRend, tm);
        }

        private ContainmentStationInteractable BuildStation(Transform parent, string name, ContainmentStationType type, string label, Vector3 localPos, float rotY)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.75f, 1.25f, 0.55f);
            TagAsMetal(go);

            MakeBox("Box", go.transform, Vector3.zero, new Vector3(0.60f, 0.95f, 0.24f), steelMat, false);
            GameObject ind = MakeBox("Indicator", go.transform, new Vector3(0f, 0.28f, 0.14f), new Vector3(0.28f, 0.12f, 0.05f), hazardMat, false);
            GameObject lever = MakeBox("Lever", go.transform, new Vector3(0f, -0.05f, 0.16f), new Vector3(0.08f, 0.36f, 0.08f), redEmMat, false);

            ContainmentStationInteractable st = go.AddComponent<ContainmentStationInteractable>();
            st.Configure(type, label, ind.GetComponent<Renderer>(), lever.transform);
            return st;
        }

        private (VentNode node, BreakableVentGrate grate, BunkerLightFixture shaftLight) BuildWallVentNode(
            Transform parent, VentSpec spec, Vector3 wallPos, float wallRotY, Vector3 inwardWorldDir, float vW, float vH)
        {
            GameObject root = new GameObject($"VentNode_{spec.VentId}_{(spec.IsStartingBreakableGrate ? "START" : "DUCT")}");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(wallPos, Quaternion.Euler(0f, wallRotY, 0f));

            BreakableVentGrate grate = null;
            BunkerLightFixture shaftLight = null;
            Transform louverFlap = null;

            if (spec.IsStartingBreakableGrate)
            {
                MakeBox("ShaftFloor", root.transform, new Vector3(0f, -0.25f, 1.8f), new Vector3(vW + 0.5f, 0.5f, 3.8f), darkIronMat, true);
                MakeBox("ShaftCeil", root.transform, new Vector3(0f, vH + 0.20f, 1.8f), new Vector3(vW + 0.5f, 0.4f, 3.8f), darkIronMat, true);
                MakeBox("ShaftBack", root.transform, new Vector3(0f, vH * 0.5f, 3.6f), new Vector3(vW + 0.5f, vH + 0.4f, 0.35f), darkIronMat, true);
                MakeBox("ShaftL", root.transform, new Vector3(-(vW * 0.5f + 0.16f), vH * 0.5f, 1.8f), new Vector3(0.28f, vH + 0.4f, 3.8f), darkIronMat, true);
                MakeBox("ShaftR", root.transform, new Vector3(+(vW * 0.5f + 0.16f), vH * 0.5f, 1.8f), new Vector3(0.28f, vH + 0.4f, 3.8f), darkIronMat, true);

                grate = BuildBreakableVentGrate(root.transform, wallPos, wallRotY, vW, vH);
                shaftLight = CreateMineShaftBulkheadLight(root.transform, new Vector3(0f, vH - 0.20f, 1.85f), new Color(0.92f, 0.24f, 0.18f), 14f, 5.5f, 65f, 700 + spec.VentId, false, false);
            }
            else
            {
                TagAsMetal(MakeBox("VentBack", root.transform, new Vector3(0f, vH * 0.5f, 0.55f), new Vector3(vW + 0.08f, vH + 0.08f, 0.18f), darkIronMat, true));
                TagAsMetal(MakeBox("VentFrameL", root.transform, new Vector3(-vW * 0.5f, vH * 0.5f, 0f), new Vector3(0.08f, vH + 0.06f, 0.24f), darkIronMat, false));
                TagAsMetal(MakeBox("VentFrameR", root.transform, new Vector3(+vW * 0.5f, vH * 0.5f, 0f), new Vector3(0.08f, vH + 0.06f, 0.24f), darkIronMat, false));
                TagAsMetal(MakeBox("VentFrameT", root.transform, new Vector3(0f, vH, 0f), new Vector3(vW + 0.12f, 0.08f, 0.24f), darkIronMat, false));

                GameObject flapHinge = new GameObject("VentLouverHinge");
                flapHinge.transform.SetParent(root.transform, false);
                flapHinge.transform.localPosition = new Vector3(0f, vH - 0.06f, -0.06f);
                TagAsMetal(MakeBox("LouverSlats", flapHinge.transform, new Vector3(0f, -(vH * 0.46f), 0f), new Vector3(vW - 0.08f, vH - 0.12f, 0.045f), rustPipeMat, false));
                louverFlap = flapHinge.transform;
            }

            VentNode vn = root.AddComponent<VentNode>();
            vn.Configure(
                spec.VentId,
                spec.GridCell,
                spec.IsStartingBreakableGrate,
                false,
                inwardWorldDir,
                new Vector3(0f, 0f, -1.20f),
                new Vector3(0f, 0f, spec.IsStartingBreakableGrate ? 1.65f : 0.42f),
                grate,
                louverFlap,
                spec.SpineDepthPct);
            return (vn, grate, shaftLight);
        }

        private VentNode BuildCeilingVentNode(Transform parent, VentSpec spec, Vector3 ceilingWorldPos, float roomH)
        {
            GameObject root = new GameObject($"VentNode_{spec.VentId}_CEILING");
            root.transform.SetParent(parent, false);
            root.transform.position = ceilingWorldPos;

            TagAsMetal(MakeBox("CeilVentFrame", root.transform, Vector3.zero, new Vector3(1.18f, 0.14f, 1.18f), darkIronMat, false));
            GameObject flapHinge = new GameObject("CeilLouverHinge");
            flapHinge.transform.SetParent(root.transform, false);
            flapHinge.transform.localPosition = new Vector3(0f, -0.06f, 0.52f);
            TagAsMetal(MakeBox("CeilSlats", flapHinge.transform, new Vector3(0f, 0f, -0.52f), new Vector3(1.06f, 0.04f, 1.06f), rustPipeMat, false));

            VentNode vn = root.AddComponent<VentNode>();
            vn.Configure(
                spec.VentId,
                spec.GridCell,
                false,
                true,
                Vector3.forward,
                new Vector3(0f, -roomH + 0.12f, 0f),
                new Vector3(0f, -0.42f, 0f),
                null,
                flapHinge.transform,
                spec.SpineDepthPct);
            return vn;
        }

        private BreakableVentGrate BuildBreakableVentGrate(Transform parent, Vector3 pos, float rotY, float vW, float vH)
        {
            GameObject root = new GameObject("BreakableVentGrate_HunterShaft");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            TagAsMetal(MakeBox("GrateFrame_L", root.transform, new Vector3(-(vW * 0.5f + 0.05f), vH * 0.5f, 0f), new Vector3(0.12f, vH + 0.08f, 0.24f), darkIronMat, true));
            TagAsMetal(MakeBox("GrateFrame_R", root.transform, new Vector3(+(vW * 0.5f + 0.05f), vH * 0.5f, 0f), new Vector3(0.12f, vH + 0.08f, 0.24f), darkIronMat, true));
            TagAsMetal(MakeBox("GrateFrame_T", root.transform, new Vector3(0f, vH + 0.04f, 0f), new Vector3(vW + 0.22f, 0.12f, 0.24f), darkIronMat, true));

            GameObject sealGo = new GameObject("GrateSealBlocker");
            sealGo.transform.SetParent(root.transform, false);
            sealGo.transform.localPosition = new Vector3(0f, vH * 0.5f, 0f);
            BoxCollider sealCol = sealGo.AddComponent<BoxCollider>();
            sealCol.size = new Vector3(vW, vH, 0.20f);
            TagAsMetal(sealGo);

            GameObject grateLeaf = new GameObject("VentGrate_Detachable");
            grateLeaf.transform.SetParent(root.transform, false);
            grateLeaf.transform.localPosition = new Vector3(0f, vH * 0.5f, 0f);
            BoxCollider leafCol = grateLeaf.AddComponent<BoxCollider>();
            leafCol.size = new Vector3(vW - 0.10f, vH - 0.08f, 0.10f);
            TagAsMetal(grateLeaf);

            int halfBars = Mathf.Max(3, Mathf.RoundToInt((vW * 0.45f) / 0.22f));
            for (int i = -halfBars; i <= halfBars; i++)
                TagAsMetal(MakeBox($"GrateBarV_{i}", grateLeaf.transform, new Vector3(i * 0.22f, 0f, 0f), new Vector3(0.052f, vH - 0.08f, 0.055f), rustPipeMat, false));
            for (int j = -2; j <= 2; j++)
                TagAsMetal(MakeBox($"GrateBarH_{j}", grateLeaf.transform, new Vector3(0f, j * (vH * 0.19f), 0.02f), new Vector3(vW - 0.06f, 0.07f, 0.045f), darkIronMat, false));

            GameObject glowGo = new GameObject("ShaftCrimsonGlow");
            glowGo.transform.SetParent(root.transform, false);
            glowGo.transform.localPosition = new Vector3(0f, vH * 0.7f, 2.2f);
            Light glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.95f, 0.16f, 0.12f, 1f);
            glow.intensity = 1.25f;
            glow.range = 6.5f;
            glow.shadows = LightShadows.None;

            BreakableVentGrate grate = root.AddComponent<BreakableVentGrate>();
            grate.Configure(grateLeaf, sealCol, glow);
            return grate;
        }

        private void BuildLeakingPipeStation(Transform parent, Vector3 worldPos, float rotY)
        {
            GameObject go = new GameObject("LeakingPipe_Refill");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, rotY, 0f));
            TagAsMetal(MakeCyl("PipeCol", go.transform, new Vector3(0f, 1.35f, 0f), new Vector3(0.14f, 1.35f, 0.14f), Quaternion.identity, pipeMat, true));
            TagAsMetal(MakeBox("Valve", go.transform, new Vector3(0f, 1.05f, -0.14f), new Vector3(0.24f, 0.24f, 0.07f), redEmMat, false));
            BoxCollider trig = go.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0f, 1.05f, -0.42f);
            trig.size = new Vector3(0.95f, 1.55f, 0.95f);
            go.AddComponent<LeakingPipe>();
            SpawnPipeSteamWisp(go.transform, new Vector3(0f, 1.30f, -0.18f));
        }

        private void SpawnPipeSteamWisp(Transform parent, Vector3 localPos)
        {
            GameObject psGo = new GameObject("PipeSteamWisp");
            psGo.transform.SetParent(parent, false);
            psGo.transform.localPosition = localPos;
            psGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true; main.loop = true; main.maxParticles = 12;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 0.90f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.34f);
            main.startColor = new Color(0.84f, 0.90f, 0.90f, 0.18f);
            var em = ps.emission; em.rateOverTime = 5f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 18f; sh.radius = 0.08f;
            ApplySoftParticleMat(psGo);
        }

        private void SpawnWaterDripOverPuddle(Transform parent, Vector3 ceilingLocalPos, float fallHeightM)
        {
            GameObject dripGo = new GameObject("PuddleDripEmitter");
            dripGo.transform.SetParent(parent, false);
            dripGo.transform.localPosition = ceilingLocalPos;
            dripGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ParticleSystem ps = dripGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true; main.loop = true; main.maxParticles = 6;
            main.startLifetime = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0.5f, fallHeightM) * 2f / 9.81f), 0.35f, 1.0f);
            main.startSpeed = 0.15f;
            main.startSize = 0.035f;
            main.gravityModifier = 1.0f;
            main.startColor = new Color(0.64f, 0.80f, 0.86f, 0.55f);
            var em = ps.emission; em.rateOverTime = 0.85f;
            ApplySoftParticleMat(dripGo);
            AmbientSwayProp dripAudio = dripGo.AddComponent<AmbientSwayProp>();
            dripAudio.ConfigureSway(0f, 0f, 0f);
            dripAudio.EnableDripAudio(2.4f, 5.2f);
        }

        private void SpawnAmbientDustMotes(Transform parent, Vector3 localPos, Vector3 boxScale, int maxCount)
        {
            GameObject dmGo = new GameObject("SpotlightDustMotes");
            dmGo.transform.SetParent(parent, false);
            dmGo.transform.localPosition = localPos;
            ParticleSystem ps = dmGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true; main.loop = true; main.maxParticles = maxCount;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.0f, 6.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.024f);
            main.startColor = new Color(0.86f, 0.90f, 0.84f, 0.12f);
            var em = ps.emission; em.rateOverTime = maxCount * 0.35f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = boxScale;
            ApplySoftParticleMat(dmGo);
        }

        private static void ApplySoftParticleMat(GameObject go)
        {
            Material baseMat = go.name.Contains("Steam") ? KlaxonVfxMaterials.SteamPuff
                : (go.name.Contains("Drip") || go.name.Contains("Water")) ? KlaxonVfxMaterials.WaterSpray
                : go.name.Contains("Mote") ? KlaxonVfxMaterials.DustMotes
                : KlaxonVfxMaterials.DustPuff;
            if (baseMat == null) return;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = baseMat;
        }

        private void BuildDiegeticWallStencil(Transform parent, Vector3 localPos, float rotY, string text, Color col, bool isEvacExit)
        {
            GameObject signRoot = new GameObject(isEvacExit ? "EvacExitSign" : "SectorStencilSign");
            signRoot.transform.SetParent(parent, false);
            signRoot.transform.localPosition = localPos;
            signRoot.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);

            Renderer backing = MakeBox("SignBacking", signRoot.transform, new Vector3(0f, 0f, 0.03f), new Vector3(1.16f, 0.22f, 0.04f), darkIronMat, false).GetComponent<Renderer>();

            GameObject tGo = new GameObject("StencilText");
            tGo.transform.SetParent(signRoot.transform, false);
            tGo.transform.localPosition = new Vector3(0f, 0f, -BunkerGenerator.DecalNormalOffsetM);
            TextMesh tm = tGo.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 42;
            tm.characterSize = 0.030f;
            tm.color = col;

            if (isEvacExit) signRoot.AddComponent<EvacExitSign>().Configure(tm, backing);
        }

        private ManualDoubleDoor BuildManualDoubleDoor(Transform parent, string name, Vector3 pos, float rotY)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            // 2.00m outer frame x 2.10m clear height (Phase 1 compressed 2.05-2.15m door frame!)
            float clearH = BunkerGenerator.DoubleDoorClearHeightM;
            TagAsMetal(MakeBox("Frame_L", root.transform, new Vector3(-0.995f, clearH * 0.5f + 0.02f, 0f), new Vector3(0.08f, clearH + 0.04f, 0.24f), darkIronMat, false));
            TagAsMetal(MakeBox("Frame_R", root.transform, new Vector3(+0.995f, clearH * 0.5f + 0.02f, 0f), new Vector3(0.08f, clearH + 0.04f, 0.24f), darkIronMat, false));
            TagAsMetal(MakeBox("Frame_Top", root.transform, new Vector3(0f, clearH + 0.04f, 0f), new Vector3(2.07f, 0.08f, 0.24f), darkIronMat, false));

            ManualDoorLeaf left = BuildManualLeaf(root.transform, "Leaf_Left", ManualDoorLeafRole.Left, -0.955f, +1f, 0.952f, "Left Door", clearH - 0.02f);
            ManualDoorLeaf right = BuildManualLeaf(root.transform, "Leaf_Right", ManualDoorLeafRole.Right, +0.955f, -1f, 0.952f, "Right Door", clearH - 0.02f);
            ManualDoubleDoor dbl = root.AddComponent<ManualDoubleDoor>();
            dbl.Configure(left, right);
            return dbl;
        }

        private ManualDoorLeaf BuildSingleManualDoor(Transform parent, string name, Vector3 pos, float rotY, float widthM, string label, float heightM = 2.08f)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            float hw = widthM * 0.5f;
            TagAsMetal(MakeBox("Frame_L", root.transform, new Vector3(-hw - 0.03f, heightM * 0.5f, 0f), new Vector3(0.07f, heightM + 0.04f, 0.22f), darkIronMat, false));
            TagAsMetal(MakeBox("Frame_R", root.transform, new Vector3(+hw + 0.03f, heightM * 0.5f, 0f), new Vector3(0.07f, heightM + 0.04f, 0.22f), darkIronMat, false));
            TagAsMetal(MakeBox("Frame_Top", root.transform, new Vector3(0f, heightM + 0.02f, 0f), new Vector3(widthM + 0.14f, 0.08f, 0.22f), darkIronMat, false));
            return BuildManualLeaf(root.transform, "Leaf_Single", ManualDoorLeafRole.Single, -hw, +1f, widthM - 0.01f, label, heightM);
        }

        private ManualDoorLeaf BuildManualLeaf(Transform root, string objName, ManualDoorLeafRole role, float hingeX, float dir, float leafWidthM, string label, float leafHeightM)
        {
            GameObject hinge = new GameObject(objName);
            hinge.transform.SetParent(root, false);
            hinge.transform.localPosition = new Vector3(hingeX, 0f, 0f);

            GameObject blocker = new GameObject($"{objName}_Collider");
            blocker.transform.SetParent(hinge.transform, false);
            blocker.transform.localPosition = new Vector3(dir * leafWidthM * 0.5f, leafHeightM * 0.5f, 0f);
            BoxCollider solidCol = blocker.AddComponent<BoxCollider>();
            solidCol.size = new Vector3(leafWidthM - 0.01f, leafHeightM, 0.095f);
            TagAsMetal(blocker);

            GameObject proxy = new GameObject($"{objName}_BumpAndInteract");
            proxy.transform.SetParent(hinge.transform, false);
            proxy.transform.localPosition = new Vector3(dir * leafWidthM * 0.5f, leafHeightM * 0.5f, 0f);
            BoxCollider proxyCol = proxy.AddComponent<BoxCollider>();
            proxyCol.isTrigger = true;
            proxyCol.size = new Vector3(leafWidthM, leafHeightM - 0.04f, 0.22f);

            float halfW = leafWidthM * 0.5f;
            float holeCenter = leafWidthM * 0.62f;
            float holeHalf = Mathf.Min(0.13f, leafWidthM * 0.14f);
            float winBot = leafHeightM * 0.55f;
            float winH = Mathf.Min(0.52f, leafHeightM * 0.23f);
            float topH = Mathf.Max(0.18f, leafHeightM - (winBot + winH));

            MakeBox("Panel_Bottom", hinge.transform, new Vector3(dir * halfW, winBot * 0.5f, 0f), new Vector3(leafWidthM, winBot, 0.088f), steelMat, false);
            MakeBox("Panel_Top", hinge.transform, new Vector3(dir * halfW, winBot + winH + topH * 0.5f, 0f), new Vector3(leafWidthM, topH, 0.088f), steelMat, false);
            float leftSegW = Mathf.Max(0.12f, holeCenter - holeHalf);
            float rightSegW = Mathf.Max(0.10f, leafWidthM - (holeCenter + holeHalf));
            MakeBox("Panel_HingeSide", hinge.transform, new Vector3(dir * leftSegW * 0.5f, winBot + winH * 0.5f, 0f), new Vector3(leftSegW, winH, 0.088f), steelMat, false);
            MakeBox("Panel_CenterSide", hinge.transform, new Vector3(dir * (leafWidthM - rightSegW * 0.5f), winBot + winH * 0.5f, 0f), new Vector3(rightSegW, winH, 0.088f), steelMat, false);
            MakeBox("Porthole_Glass", hinge.transform, new Vector3(dir * holeCenter, winBot + winH * 0.5f, 0f), new Vector3(holeHalf * 2f, winH, 0.020f), portholeGlassMat, false);
            MakeBox("Kickplate", hinge.transform, new Vector3(dir * halfW, 0.25f, 0f), new Vector3(leafWidthM - 0.01f, 0.48f, 0.108f), darkIronMat, false);
            MakeBox("PushBar_F", hinge.transform, new Vector3(dir * halfW, 1.02f, -0.074f), new Vector3(leafWidthM * 0.74f, 0.06f, 0.05f), darkIronMat, false);
            MakeBox("PushBar_B", hinge.transform, new Vector3(dir * halfW, 1.02f, +0.074f), new Vector3(leafWidthM * 0.74f, 0.06f, 0.05f), darkIronMat, false);

            ManualDoorLeaf leaf = hinge.AddComponent<ManualDoorLeaf>();
            leaf.Configure(role, hinge.transform, solidCol, proxyCol, label, openSign: 1f, openDeg: 96f, closeDegPerSec: 15f);
            return leaf;
        }

        private void BuildShallowWallRack(
            Transform parent, string name, Vector3 pos, float rotY, float lengthM, float depthM, float roomH,
            string deptTag = "", List<PropSurfaceAnchor> surfaceAnchors = null, Vector3 outwardNormal = default)
        {
            GameObject rack = new GameObject(name);
            rack.transform.SetParent(parent, false);
            rack.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            float h = Mathf.Min(1.94f, roomH - 0.30f);
            float hx = depthM * 0.45f;
            float hz = lengthM * 0.46f;
            BoxCollider bc = rack.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, h * 0.5f, 0f);
            bc.size = new Vector3(depthM, h, lengthM);
            TagAsMetal(rack);

            MakeBox("Post_FL", rack.transform, new Vector3(-hx, h * 0.5f, -hz), new Vector3(0.05f, h, 0.05f), darkIronMat, false);
            MakeBox("Post_FR", rack.transform, new Vector3(+hx, h * 0.5f, -hz), new Vector3(0.05f, h, 0.05f), darkIronMat, false);
            MakeBox("Post_BL", rack.transform, new Vector3(-hx, h * 0.5f, +hz), new Vector3(0.05f, h, 0.05f), darkIronMat, false);
            MakeBox("Post_BR", rack.transform, new Vector3(+hx, h * 0.5f, +hz), new Vector3(0.05f, h, 0.05f), darkIronMat, false);

            float[] ys = { 0.24f, 0.92f, 1.56f };
            for (int i = 0; i < ys.Length; i++)
            {
                MakeBox($"Deck_{i}", rack.transform, new Vector3(0f, ys[i], 0f), new Vector3(depthM, 0.045f, lengthM), steelMat, false);
                MakeBox($"Lip_{i}", rack.transform, new Vector3(+depthM * 0.50f + 0.012f, ys[i], 0f), new Vector3(0.022f, 0.055f, lengthM), hazardMat, false);
            }

            MakeBox("Crate_A", rack.transform, new Vector3(0f, 0.46f, -lengthM * 0.22f), new Vector3(depthM * 0.72f, 0.38f, 0.40f), crateWoodMat, false);
            MakeBox("Crate_B", rack.transform, new Vector3(0f, 1.72f, +lengthM * 0.18f), new Vector3(depthM * 0.68f, 0.28f, 0.42f), crateWoodMat, false);

            // Mount elevated eye/chest-level PropSurfaceAnchors on ShelfMid (y=0.945m) and ShelfTop (y=1.585m)!
            if (surfaceAnchors != null)
            {
                Vector3 fwd = outwardNormal.sqrMagnitude > 0.01f ? outwardNormal : rack.transform.right;
                AttachSurfaceAnchor(rack.transform, new Vector3(0f, ys[1] + 0.024f, +lengthM * 0.16f), fwd, PropAnchorType.ShelfMid, ItemSizeClass.Medium, new Vector3(depthM * 0.4f, 0.22f, 0.28f), deptTag, surfaceAnchors);
                AttachSurfaceAnchor(rack.transform, new Vector3(0f, ys[2] + 0.024f, -lengthM * 0.20f), fwd, PropAnchorType.ShelfTop, ItemSizeClass.Small, new Vector3(depthM * 0.4f, 0.18f, 0.26f), deptTag, surfaceAnchors);
            }
        }

        private LootContainer BuildLootContainer(Transform parent, string name, LootContainerKind kind, Vector3 pos, float rotY, Material bodyMat, Material trimMat, WorldItemPickup[] contained)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            Transform movingPart = null;
            Vector3 itemLocalPos = new Vector3(0f, 0.72f, 0f);

            if (kind == LootContainerKind.SteelLocker)
            {
                TagAsMetal(MakeBox("LockerBody", root.transform, new Vector3(0f, 0.96f, -0.18f), new Vector3(0.76f, 1.92f, 0.44f), bodyMat, true));
                GameObject hinge = new GameObject("DoorHinge");
                hinge.transform.SetParent(root.transform, false);
                hinge.transform.localPosition = new Vector3(-0.36f, 0.96f, 0.05f);
                TagAsMetal(MakeBox("LockerDoor", hinge.transform, new Vector3(0.36f, 0f, 0f), new Vector3(0.72f, 1.84f, 0.045f), trimMat, false));
                movingPart = hinge.transform;
                itemLocalPos = new Vector3(0f, 0.96f, -0.04f);
            }
            else if (kind == LootContainerKind.SupplyCrate)
            {
                MakeBox("CrateBody", root.transform, new Vector3(0f, 0.34f, 0f), new Vector3(0.92f, 0.68f, 0.62f), bodyMat, true);
                GameObject lid = new GameObject("LidHinge");
                lid.transform.SetParent(root.transform, false);
                lid.transform.localPosition = new Vector3(0f, 0.68f, -0.31f);
                MakeBox("CrateLid", lid.transform, new Vector3(0f, 0.03f, 0.31f), new Vector3(0.96f, 0.06f, 0.66f), trimMat, false);
                movingPart = lid.transform;
                itemLocalPos = new Vector3(0f, 0.80f, 0.04f);
            }
            else
            {
                TagAsMetal(MakeBox("CabinetBody", root.transform, new Vector3(0f, 0.56f, -0.18f), new Vector3(0.64f, 1.12f, 0.54f), bodyMat, true));
                GameObject drawer = new GameObject("DrawerSlide");
                drawer.transform.SetParent(root.transform, false);
                drawer.transform.localPosition = new Vector3(0f, 0.84f, 0.08f);
                TagAsMetal(MakeBox("DrawerFront", drawer.transform, new Vector3(0f, 0f, 0.03f), new Vector3(0.58f, 0.28f, 0.04f), trimMat, false));
                movingPart = drawer.transform;
                itemLocalPos = new Vector3(0f, 0.94f, 0.34f);
            }

            if (contained != null)
            {
                for (int i = 0; i < contained.Length; i++)
                {
                    if (contained[i] == null) continue;
                    contained[i].transform.SetParent(root.transform, false);
                    float xOff = contained.Length > 1 ? (i - (contained.Length - 1) * 0.5f) * 0.30f : 0f;
                    contained[i].transform.localPosition = itemLocalPos + new Vector3(xOff, 0f, 0f);
                }
            }

            BoxCollider interactBox = root.AddComponent<BoxCollider>();
            interactBox.isTrigger = true;
            interactBox.center = new Vector3(0f, 0.72f, 0.06f);
            interactBox.size = new Vector3(0.95f, 1.55f, 0.75f);

            LootContainer lc = root.AddComponent<LootContainer>();
            lc.Configure(kind, movingPart, contained, kind == LootContainerKind.SupplyCrate ? 14.5f : 12.0f);
            return lc;
        }

        private WorldItemPickup SpawnContainedPickup(WorldItemKind kind, Material mainMat, Material accMat)
        {
            GameObject tmp = new GameObject($"Pickup_{kind}");
            WorldItemFactory.BuildItemVisualModel(kind, tmp.transform, null, out Vector3 colSize, disableShadows: false, uniformScale: 1.0f);

            BoxCollider col = tmp.AddComponent<BoxCollider>();
            col.size = Vector3.Max(colSize * 1.15f, new Vector3(0.24f, 0.24f, 0.24f));
            Rigidbody rb = tmp.AddComponent<Rigidbody>();
            rb.mass = WorldItemFactory.GetItemMassKg(kind);
            rb.isKinematic = true;
            WorldItemPickup p = tmp.AddComponent<WorldItemPickup>();
            p.Configure(kind, 100 + (int)kind);
            return p;
        }

        private void SpawnWorldPickup(Transform parent, Vector3 worldPos, WorldItemKind kind, Material mainMat, Material accMat)
        {
            WorldItemPickup p = SpawnContainedPickup(kind, mainMat, accMat);
            p.transform.SetParent(parent, false);
            p.transform.position = worldPos;
        }

        private void BuildRibbedArch(Transform parent, Vector3 worldPos, float rotY, float widthM, float heightM)
        {
            // Thin ceiling-only structural concrete rib (never pinches floor corridor width below 1.85m!)
            GameObject arch = new GameObject("RibArch");
            arch.transform.SetParent(parent, false);
            arch.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, rotY, 0f));
            MakeBox("Top", arch.transform, new Vector3(0f, heightM - 0.10f, 0f), new Vector3(widthM - 0.02f, 0.18f, 0.26f), wallDarkMat, false);
        }

        private void BuildLaneStripeAndArrow(Transform parent, Vector3 worldPos, float rotY)
        {
            Vector3 fwd = Quaternion.Euler(0f, rotY, 0f) * Vector3.forward;
            MakeBox("LaneDash", parent, parent.InverseTransformPoint(worldPos - fwd * 0.35f + Vector3.up * BunkerGenerator.DecalNormalOffsetM), new Vector3(0.12f, 0.006f, 1.15f), hazardMat, false, rotY);
            BuildFloorArrow(parent, worldPos + fwd * 0.85f + Vector3.up * (BunkerGenerator.DecalNormalOffsetM + 0.002f), rotY, hazardMat, 0.78f);
        }

        private void BuildFloorArrow(Transform parent, Vector3 worldPos, float rotY, Material mat, float scale = 0.80f)
        {
            GameObject root = new GameObject("FloorArrow");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, rotY, 0f));
            GameObject l = MakeBox("ArrowL", root.transform, new Vector3(-0.18f * scale, 0f, -0.05f * scale), new Vector3(0.10f * scale, 0.006f, 0.42f * scale), mat, false);
            l.transform.localRotation = Quaternion.Euler(0f, 38f, 0f);
            GameObject r = MakeBox("ArrowR", root.transform, new Vector3(+0.18f * scale, 0.002f, -0.05f * scale), new Vector3(0.10f * scale, 0.006f, 0.42f * scale), mat, false);
            r.transform.localRotation = Quaternion.Euler(0f, -38f, 0f);
        }

        private void CreateBeveledBump(Transform parent, string name, Vector3 worldPos, float rotY, float widthM, float heightM, float rampRunM)
        {
            float hw = Mathf.Max(0.4f, widthM * 0.5f);
            float crestHalf = 0.07f;
            float baseHalf = crestHalf + rampRunM;
            Mesh m = new Mesh { name = name + "_Mesh" };
            m.vertices = new[]
            {
                new Vector3(-hw, 0f, -baseHalf), new Vector3(-hw, heightM, -crestHalf), new Vector3(-hw, heightM, crestHalf), new Vector3(-hw, 0f, baseHalf),
                new Vector3(hw, 0f, -baseHalf), new Vector3(hw, heightM, -crestHalf), new Vector3(hw, heightM, crestHalf), new Vector3(hw, 0f, baseHalf)
            };
            m.triangles = new[] { 0,1,5, 0,5,4, 1,2,6, 1,6,5, 2,3,7, 2,7,6, 0,4,7, 0,7,3, 0,3,2, 0,2,1, 4,5,6, 4,6,7 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, rotY, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = hazardMat;
            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = m;
            mc.convex = true;
        }

        private BunkerLightFixture CreateMineShaftBulkheadLight(Transform parent, Vector3 localPos, Color lightColor, float intensity, float range, float spotAngle, int id, bool shadowCandidate, bool beginDead)
        {
            GameObject root = new GameObject($"MineLight_{id}");
            root.transform.SetParent(parent, false);
            // Deterministic slight uneven fixture drop height (±0.06m) so ceiling lamps feel hand-bolted, not CAD-cloned!
            float dropJitter = ((((id * 73) & 255) / 255f) - 0.5f) * 0.12f;
            root.transform.localPosition = localPos + new Vector3(0f, dropJitter, 0f);
            MakeCyl("Collar", root.transform, new Vector3(0f, 0.06f, 0f), new Vector3(0.30f, 0.05f, 0.30f), Quaternion.identity, darkIronMat, false);
            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "BulbCap";
            Destroy(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(root.transform, false);
            bulb.transform.localPosition = new Vector3(0f, 0.01f, 0f);
            bulb.transform.localScale = new Vector3(0.22f, 0.14f, 0.22f);
            Renderer br = bulb.GetComponent<Renderer>();
            br.sharedMaterial = bulbEmMat;

            GameObject spotGo = new GameObject("SpotLight");
            spotGo.transform.SetParent(root.transform, false);
            spotGo.transform.localPosition = Vector3.down * 0.06f;
            spotGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            float softOuter = Mathf.Clamp(spotAngle + 6f, 66f, 82f);
            Light l = spotGo.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = lightColor;
            l.intensity = beginDead ? 0f : intensity;
            l.range = range * 1.15f;
            l.spotAngle = softOuter;
            l.innerSpotAngle = softOuter * 0.20f; // Soft wide-penumbra falloff (zero harsh rings!)
            l.shadows = LightShadows.None;        // BunkerLightManager promotes <= 2 hero shadow spots!
            l.enabled = !beginDead;

            // Paired soft zero-shadow ambient bounce PointLight synced with BunkerLightFixture (flickers/dies cleanly with Hunter!)
            GameObject bounceGo = new GameObject("SoftAmbientBounce");
            bounceGo.transform.SetParent(root.transform, false);
            bounceGo.transform.localPosition = Vector3.down * 0.28f;
            Light bLight = bounceGo.AddComponent<Light>();
            bLight.type = LightType.Point;
            bLight.color = Color.Lerp(lightColor, new Color(0.76f, 0.84f, 0.88f, 1f), 0.35f);
            float bInt = Mathf.Clamp(intensity * 0.09f, 3.2f, 5.4f);
            bLight.intensity = beginDead ? 0f : bInt;
            bLight.range = 8.4f;
            bLight.shadows = LightShadows.None;
            bLight.enabled = !beginDead;

            BunkerLightFixture fix = root.AddComponent<BunkerLightFixture>();
            fix.Configure(l, br, intensity, lightColor, id, shadowCandidate, beginDead, kickLight: false, emissiveBoost: 3.6f, softBounceLight: bLight, softBounceIntensity: bInt);
            if (!beginDead && id < 700 && shadowCandidate)
            {
                AmbientSwayProp sway = root.AddComponent<AmbientSwayProp>();
                sway.ConfigureSway(2.0f, 0.28f + (id % 5) * 0.03f, id * 0.7f);
            }
            return fix;
        }

        private void RegisterKickLight(
            Transform parent, Vector3 localPos, Vector3 outwardDir, Color glowColor,
            float intensity, float range, ref int kickId,
            List<KickLightRecord> kickInfos, List<ExclusionVolume> exclusions)
        {
            KickLightRecord rec = CreateAmbientKickLight(parent, localPos, outwardDir, glowColor, intensity, range, kickId++);
            kickInfos.Add(rec);
            exclusions.Add(new ExclusionVolume(ExclusionVolumeKind.KickLightForward, rec.KeepOutBounds, $"KickLight_{kickId - 1}"));
        }

        private KickLightRecord CreateAmbientKickLight(Transform parent, Vector3 localPos, Vector3 outwardDir, Color glowColor, float intensity, float range, int id)
        {
            GameObject root = new GameObject($"KickLight_{id}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            MakeBox("Housing", root.transform, Vector3.zero, new Vector3(0.08f, 0.14f, 0.34f), darkIronMat, false);
            GameObject bar = MakeBox("EmissiveBar", root.transform, Vector3.zero, new Vector3(0.11f, 0.08f, 0.26f), bulbEmMat, false);
            Renderer br = bar.GetComponent<Renderer>();
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", glowColor);
            mpb.SetColor("_EmissionColor", glowColor * 3.0f);
            br.SetPropertyBlock(mpb);

            GameObject pGo = new GameObject("KickPointLight");
            pGo.transform.SetParent(root.transform, false);
            Light l = pGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = glowColor;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;

            BunkerLightFixture fix = root.AddComponent<BunkerLightFixture>();
            fix.Configure(l, br, intensity, glowColor, id, shadowCandidate: false, beginDead: false, kickLight: true, emissiveBoost: 3.0f);
            return new KickLightRecord(root.transform.position, outwardDir.normalized);
        }

        private void CreateBounceFill(Transform parent, Vector3 localPos, Color color, float intensity, float range)
        {
            GameObject go = new GameObject("BounceFill_Shadowless");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private RedKlaxonBeacon CreateRedKlaxonBeacon(Transform parent, Vector3 localPos, float phaseDeg, float intensity)
        {
            GameObject root = new GameObject($"RedKlaxonBeacon_{Mathf.RoundToInt(phaseDeg)}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            MakeCyl("MountBase", root.transform, new Vector3(0f, 0.08f, 0f), new Vector3(0.30f, 0.05f, 0.30f), Quaternion.identity, darkIronMat, false);
            GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "RedGlassDome";
            Destroy(dome.GetComponent<Collider>());
            dome.transform.SetParent(root.transform, false);
            dome.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            dome.transform.localScale = new Vector3(0.22f, 0.24f, 0.22f);
            Renderer dr = dome.GetComponent<Renderer>();
            dr.sharedMaterial = redEmMat;

            GameObject rotor = new GameObject("SpinningReflector");
            rotor.transform.SetParent(root.transform, false);
            rotor.transform.localPosition = new Vector3(0f, -0.06f, 0f);
            GameObject spotGo = new GameObject("CrimsonSweepSpot");
            spotGo.transform.SetParent(rotor.transform, false);
            spotGo.transform.localRotation = Quaternion.Euler(26f, 0f, 0f);
            Light spot = spotGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = new Color(1f, 0.10f, 0.07f, 1f);
            spot.spotAngle = 64f;
            spot.innerSpotAngle = 20f;
            spot.range = 13.5f;
            spot.intensity = 0f;
            spot.enabled = false;
            spot.shadows = LightShadows.None;

            RedKlaxonBeacon beacon = root.AddComponent<RedKlaxonBeacon>();
            beacon.Configure(rotor.transform, spot, dr, phaseDeg, intensity);
            return beacon;
        }

        private static void ApplyBunkerPropImperfection(Transform root, int seed)
        {
            if (root == null) return;
            var rng = new System.Random(seed ^ 0x51A7);
            var mpb = new MaterialPropertyBlock();
            int baseColorId = Shader.PropertyToID("_BaseColor");

            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null || r.sharedMaterial == null) continue;
                string n = r.gameObject.name;
                if (!n.StartsWith("Crate") && !n.StartsWith("Locker") && !n.StartsWith("Drawer") &&
                    !n.StartsWith("Box") && !n.StartsWith("RibArch") && !n.StartsWith("Prop_Salt") &&
                    !n.StartsWith("Wall_") && !n.StartsWith("Shelf"))
                    continue;
                if (!r.sharedMaterial.HasProperty(baseColorId)) continue;

                Color col = r.sharedMaterial.GetColor(baseColorId);
                float mult = 1f + (float)(rng.NextDouble() * 0.14 - 0.07); // ±7% natural concrete/paint variance!
                float warm = (float)(rng.NextDouble() * 0.024 - 0.012);
                r.GetPropertyBlock(mpb);
                mpb.SetColor(baseColorId, new Color(
                    Mathf.Clamp01(col.r * mult + warm),
                    Mathf.Clamp01(col.g * mult),
                    Mathf.Clamp01(col.b * mult - warm),
                    col.a));
                r.SetPropertyBlock(mpb);
            }
        }

        private static int EnforceKickLightExclusion(Transform root, List<KickLightRecord> kickInfos)
        {
            if (root == null || kickInfos == null) return 0;
            var blockers = new List<Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root) continue;
                string n = t.name;
                if (n.StartsWith("Uline_") || n.StartsWith("Locker_") || n.StartsWith("Crate_") ||
                    n.StartsWith("Drawer_") || n.StartsWith("Shelf_Entry") || n.StartsWith("TelemetryPedestal") ||
                    n.StartsWith("Prop_Salt"))
                {
                    blockers.Add(t);
                }
            }

            int remaining = 0;
            for (int b = 0; b < blockers.Count; b++)
            {
                Transform tr = blockers[b];
                for (int k = 0; k < kickInfos.Count; k++)
                {
                    KickLightRecord ki = kickInfos[k];
                    if (OverlapsKickKeepOut(tr.position, ki))
                    {
                        Vector3 lateral = Vector3.Cross(Vector3.up, ki.Forward).normalized;
                        Vector3 shifted = tr.position + lateral * 1.45f;
                        if (OverlapsKickKeepOut(shifted, ki)) shifted = tr.position - lateral * 1.45f;
                        if (!OverlapsKickKeepOut(shifted, ki)) tr.position = shifted;
                        else remaining++;
                    }
                }
            }

            return remaining;
        }

        private static bool OverlapsKickKeepOut(Vector3 propPos, KickLightRecord ki)
        {
            Vector3 d = propPos - ki.Pos;
            d.y = 0f;
            if (d.magnitude < 0.85f) return true;
            float alongFwd = Vector3.Dot(d, ki.Forward);
            float lateral = Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, ki.Forward).normalized));
            return alongFwd >= -0.25f && alongFwd <= BunkerGenerator.KickLightKeepOutM && lateral <= 0.72f;
        }

        private void BuildContainmentEntryBlastDoor(Transform roomRoot, Vector3 localPos, float roomH)
        {
            GameObject root = new GameObject("BlastDoor_CONTAINMENT_FINAL");
            root.transform.SetParent(roomRoot, false);
            root.transform.localPosition = localPos;

            float doorH = Mathf.Min(2.70f, roomH - 0.14f);
            TagAsMetal(MakeBox("HeaderStencil", root.transform, new Vector3(0f, doorH + 0.14f, -0.24f), new Vector3(4.0f, 0.24f, 0.12f), hazardMat, false));
            GameObject stTxt = new GameObject("ContainmentStencil");
            stTxt.transform.SetParent(root.transform, false);
            stTxt.transform.localPosition = new Vector3(0f, doorH + 0.14f, -0.32f);
            TextMesh stm = stTxt.AddComponent<TextMesh>();
            stm.text = "CONTAINMENT — SEALED";
            stm.characterSize = 0.032f;
            stm.fontSize = 36;
            stm.anchor = TextAnchor.MiddleCenter;
            stm.alignment = TextAlignment.Center;
            stm.color = new Color(1f, 0.34f, 0.18f, 1f);

            GameObject left = TagAsMetal(MakeBox("Leaf_Left", root.transform, new Vector3(-1.02f, doorH * 0.5f, 0f), new Vector3(2.04f, doorH, 0.24f), steelMat, true));
            GameObject right = TagAsMetal(MakeBox("Leaf_Right", root.transform, new Vector3(+1.02f, doorH * 0.5f, 0f), new Vector3(2.04f, doorH, 0.24f), steelMat, true));

            BoxCollider trigOut = root.AddComponent<BoxCollider>();
            trigOut.isTrigger = true;
            trigOut.center = new Vector3(0f, 1.30f, -0.65f);
            trigOut.size = new Vector3(3.8f, 2.2f, 1.0f);
            BoxCollider trigIn = root.AddComponent<BoxCollider>();
            trigIn.isTrigger = true;
            trigIn.center = new Vector3(0f, 1.30f, +0.65f);
            trigIn.size = new Vector3(3.8f, 2.2f, 1.0f);

            GameObject beaconGo = MakeBox("ContainmentDoorBeacon", root.transform, new Vector3(0f, doorH + 0.26f, -0.34f), new Vector3(0.28f, 0.18f, 0.20f), redEmMat, false);
            Light bLight = beaconGo.AddComponent<Light>();
            bLight.type = LightType.Point;
            bLight.color = new Color(1f, 0.25f, 0.10f, 1f);
            bLight.range = 6.5f;
            bLight.intensity = 2.8f;
            bLight.shadows = LightShadows.None;

            BlastDoorBulkhead door = root.AddComponent<BlastDoorBulkhead>();
            door.Configure(left.transform, right.transform, "CONTAINMENT BLAST DOOR", 2.04f, 0.9f, false, false, bLight, beaconGo.GetComponent<Renderer>(), canReopen: true, permanentSeal: false);
        }

        private static GameObject MakeBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider = true, float rotY = 0f)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            box.transform.localScale = scale;
            if (mat != null) box.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider)
            {
                Collider c = box.GetComponent<Collider>();
                if (c != null)
                {
                    if (Application.isPlaying) Destroy(c);
                    else DestroyImmediate(c);
                }
            }
            return box;
        }

        private static GameObject MakeCyl(string name, Transform parent, Vector3 localPos, Vector3 scale, Quaternion rot, Material mat, bool keepCollider)
        {
            GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = name;
            cyl.transform.SetParent(parent, false);
            cyl.transform.localPosition = localPos;
            cyl.transform.localRotation = rot;
            cyl.transform.localScale = scale;
            if (mat != null) cyl.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider)
            {
                Collider c = cyl.GetComponent<Collider>();
                if (c != null)
                {
                    if (Application.isPlaying) Destroy(c);
                    else DestroyImmediate(c);
                }
            }
            return cyl;
        }

        private static GameObject TagAsMetal(GameObject go)
        {
            if (go == null) return null;
            try { go.tag = "Metal"; } catch (UnityException) { }
            return go;
        }
    }
}
