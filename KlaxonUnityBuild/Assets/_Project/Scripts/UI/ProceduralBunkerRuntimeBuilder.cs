using System;
using System.Collections.Generic;
using Klaxon.AI;
using Klaxon.BunkerGen;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Items;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Klaxon.UI
{
    /// <summary>
    /// Runtime procedural bunker assembler for Phase1_GreyboxTest.unity.
    /// Keeps exterior pad, overcast skybox, Ural/ZiL flatbed truck, and BlastDoor_ENTRY_BLAST_DOOR (z = -4.5)
    /// completely untouched, then builds everything past z = -4.5 deterministically from LayoutManifest
    /// using System.Random exclusively.
    /// </summary>
    public sealed class ProceduralBunkerRuntimeBuilder : MonoBehaviour
    {
        public static event Action<int> OnBunkerGenerated;

        [Header("Generation Settings")]
        [SerializeField] private int sectorIndex = 1;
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
            public KickLightRecord(Vector3 p, Vector3 f) { Pos = p; Forward = f; }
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
            // If FishNet KlaxonSectorNetSync is already active as a client/server, it calls BuildForSeed via SyncSectorSeed.
            // Offline / direct editor Play-Mode falls straight into automatic local seed generation!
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
                WatchmanAI wm = FindAnyObjectByType<WatchmanAI>();
                if (wm != null)
                {
                    Vector3 near = _currentManifest != null && _currentManifest.SpineWaypoints.Count > 2
                        ? _currentManifest.SpineWaypoints[Mathf.Min(2, _currentManifest.SpineWaypoints.Count - 1)]
                        : new Vector3(0f, 0f, 14f);
                    wm.ToggleDebugSpawn(near);
                }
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
                    Debug.Log($"[BunkerGen] Current Seed={_currentSeed} | Spine={_currentManifest.SpineChunkCount} chunks (~{_currentManifest.TotalSpineLengthM:0}m) | SideRooms={_currentManifest.SideRoomCount} | Vents={_currentManifest.Vents.Count} | Doors={_currentManifest.DoubleDoorCount} | Fallback={_currentManifest.FallbackUsed}");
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
            _seedRoot.SetActive(false); // immediately fires OnDisable() clearing static light/beacon/vent registries!
            if (Application.isPlaying) Destroy(_seedRoot);
            else DestroyImmediate(_seedRoot);
            _seedRoot = null;
            _currentManifest = null;
        }

        public LayoutManifest BuildForSeed(int seed)
        {
            if (seed == 0) seed = 198601;
            ClearGenerated();
            _currentSeed = seed;

            var gen = new BunkerGenerator();
            int effectiveChunks = ContractCycleState.ComputeSpineChunksForRun(ContractCycleState.RunInCycle);
            spineChunkCount = Mathf.Clamp(effectiveChunks, 5, 7);
            BunkerDestination dest = ContractCycleState.SelectedDestination;
            LayoutManifest manifest = gen.Generate(ContractCycleState.CurrentCycle, spineChunkCount, sideRoomMin, sideRoomMax, seed, dest);
            _currentManifest = manifest;

            var rng = new System.Random(seed ^ 0x5A3C19);
            _seedRoot = new GameObject($"ProceduralBunker_Seed_{seed}");
            _seedRoot.transform.SetParent(transform, false);

            // Fast lookup maps
            var cellMap = new Dictionary<Vector2Int, ChunkPlacement>();
            var spineOpenings = new Dictionary<Vector2Int, HashSet<CardinalDir>>();
            var sideDoorOpenings = new Dictionary<Vector2Int, HashSet<CardinalDir>>();
            var bypassOpenings = new Dictionary<Vector2Int, HashSet<CardinalDir>>();
            var bypassDoorSpawn = new HashSet<(Vector2Int, CardinalDir)>();
            var bypassDoorWidthSide = new HashSet<(Vector2Int, CardinalDir)>();
            var sideLinkMap = new Dictionary<(Vector2Int, CardinalDir), SideDoorLink>();
            var cellVentMap = new Dictionary<(Vector2Int, CardinalDir), VentSpec>();
            var kickInfos = new List<KickLightRecord>();
            var rackBoundsChecks = new List<(string name, float laneClearM)>();
            var spawnedVents = new Dictionary<int, VentNode>();

            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                cellMap[p.GridCell] = p;
                spineOpenings[p.GridCell] = new HashSet<CardinalDir>();
                sideDoorOpenings[p.GridCell] = new HashSet<CardinalDir>();
                bypassOpenings[p.GridCell] = new HashSet<CardinalDir>();
            }

            // Connect consecutive spine cells symmetrically (uniform 4.0m portal openings!)
            var spineOrdered = new List<ChunkPlacement>();
            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                if (manifest.Placements[i].SpineOrderIndex >= 0) spineOrdered.Add(manifest.Placements[i]);
            }

            spineOrdered.Sort((a, b) => a.SpineOrderIndex.CompareTo(b.SpineOrderIndex));
            for (int i = 0; i < spineOrdered.Count; i++)
            {
                ChunkPlacement p = spineOrdered[i];
                if (i == 0)
                {
                    // StartAirlock connects South to fixed BlastDoor_ENTRY_BLAST_DOOR at z = -4.5!
                    spineOpenings[p.GridCell].Add(CardinalDir.South);
                }

                if (i < spineOrdered.Count - 1)
                {
                    ChunkPlacement next = spineOrdered[i + 1];
                    CardinalDir toNext = p.Facing;
                    spineOpenings[p.GridCell].Add(toNext);
                    spineOpenings[next.GridCell].Add(BunkerGenerator.Opposite(toNext));
                }
            }

            // Mark side room door links symmetrically
            for (int i = 0; i < manifest.SideLinks.Count; i++)
            {
                SideDoorLink sl = manifest.SideLinks[i];
                sideDoorOpenings[sl.FromCell].Add(sl.Dir);
                sideDoorOpenings[sl.ToSideCell].Add(BunkerGenerator.Opposite(sl.Dir));
                sideLinkMap[(sl.FromCell, sl.Dir)] = sl;
            }

            // Mark looped BypassCorridor openings symmetrically (single maintenance door only where PlaceDoorHere is true!)
            for (int i = 0; i < manifest.BypassLinks.Count; i++)
            {
                BypassDoorLink bl = manifest.BypassLinks[i];
                bypassOpenings[bl.FromCell].Add(bl.Dir);
                bypassOpenings[bl.ToCell].Add(BunkerGenerator.Opposite(bl.Dir));
                if (bl.PlaceDoorHere)
                {
                    bypassDoorSpawn.Add((bl.FromCell, bl.Dir));
                    bypassDoorWidthSide.Add((bl.FromCell, bl.Dir));
                    bypassDoorWidthSide.Add((bl.ToCell, BunkerGenerator.Opposite(bl.Dir)));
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

            Color sterileBulb = new Color(0.90f, 0.94f, 0.92f, 1f);
            Color bounceSlate = new Color(0.55f, 0.64f, 0.68f, 1f);
            Color kickBlue = new Color(0.30f, 0.56f, 0.78f, 1f);
            Color kickGreen = new Color(0.32f, 0.62f, 0.44f, 1f);
            Color kickAmber = new Color(0.86f, 0.46f, 0.14f, 1f);

            int doubleDoorsBuilt = 0;
            int sideDoorsBuilt = 0;
            int lightId = 200;
            int kickId = 900;
            Bounds totalBounds = new Bounds(new Vector3(0f, 2f, -1.5f), new Vector3(6f, 5f, 6f));

            for (int i = 0; i < manifest.Placements.Count; i++)
            {
                ChunkPlacement p = manifest.Placements[i];
                Vector3 wc = BunkerGenerator.CellToWorldCenter(p.GridCell);
                float cellHalf = BunkerGenerator.CellSizeM * 0.5f;

                if (p.Kind == ChunkKind.ContainmentRoom)
                {
                    Vector3 roomCenter = wc + BunkerGenerator.DirToWorld(p.Facing) * 2.0f;
                    totalBounds.Encapsulate(new Bounds(roomCenter + Vector3.up * 2.3f, new Vector3(11f, 5.2f, 11f)));
                    var cr = BuildContainmentRoom(
                        _seedRoot.transform, p, roomCenter, ref lightId, ref kickId, kickInfos,
                        sterileBulb, bounceSlate, kickBlue, kickAmber);
                    cradleZone = cr.cradle;
                    stations = cr.stations;
                    cradleLamp = cr.lamp;
                    wallBoardText = cr.board;

                    // Embed ceiling vent in ContainmentRoom if assigned
                    foreach (VentSpec vs in manifest.Vents)
                    {
                        if (vs.GridCell == p.GridCell)
                        {
                            VentNode vn = BuildCeilingVentNode(_seedRoot.transform, vs, roomCenter + Vector3.up * (p.ClearHeightM - 0.08f) + BunkerGenerator.DirToWorld(vs.WallSide) * 2.5f, p.ClearHeightM);
                            spawnedVents[vs.VentId] = vn;
                        }
                    }

                    continue;
                }

                totalBounds.Encapsulate(new Bounds(wc + Vector3.up * 1.8f, new Vector3(6.4f, 4.4f, 6.4f)));
                GameObject modGo = new GameObject($"Chunk_{p.SpineOrderIndex}_{p.Kind}_{p.GridCell.x}_{p.GridCell.y}");
                modGo.transform.SetParent(_seedRoot.transform, false);
                modGo.transform.position = wc;

                float roomH = p.ClearHeightM;
                float halfSpan = cellHalf;

                // Solid Floor & Ceiling slab spanning exact 6.0m x 6.0m tile (zero gaps, zero sky leak!)
                MakeBox("Floor", modGo.transform, new Vector3(0f, -0.25f, 0f), new Vector3(6.04f, 0.50f, 6.04f), floorMat);
                MakeBox("Ceiling", modGo.transform, new Vector3(0f, roomH + 0.25f, 0f), new Vector3(6.04f, 0.50f, 6.04f), wallDarkMat);

                // Build all 4 cardinal walls (solid, 4.0m spine portal, single side door, or wall vent!)
                for (int d = 0; d < 4; d++)
                {
                    CardinalDir dir = (CardinalDir)d;
                    Vector3 outW = BunkerGenerator.DirToWorld(dir);
                    float rotY = BunkerGenerator.DirToYawDeg(dir);
                    Vector3 edgeLocal = outW * (halfSpan - 0.20f);

                    bool isSpineOpen = spineOpenings[p.GridCell].Contains(dir);
                    bool isSideOpen = sideDoorOpenings[p.GridCell].Contains(dir);
                    bool isBypassOpen = bypassOpenings[p.GridCell].Contains(dir);
                    bool isStartSouth = p.Kind == ChunkKind.StartAirlock && dir == CardinalDir.South;
                    bool hasVentHere = cellVentMap.TryGetValue((p.GridCell, dir), out VentSpec vSpec) && !vSpec.IsCeilingVent;

                    if (isSpineOpen)
                    {
                        float portalW = isStartSouth ? 4.4f : 4.0f;
                        float wingW = (6.0f - portalW) * 0.5f;
                        Vector3 sideAxis = Vector3.Cross(Vector3.up, outW).normalized;
                        MakeBox($"WallPortalL_{dir}", modGo.transform, edgeLocal - sideAxis * (portalW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.40f), wallMat, true, rotY);
                        MakeBox($"WallPortalR_{dir}", modGo.transform, edgeLocal + sideAxis * (portalW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.40f), wallMat, true, rotY);
                        float lintelH = Mathf.Max(0.28f, roomH - 3.12f);
                        if (roomH > 3.05f)
                        {
                            MakeBox($"WallPortalT_{dir}", modGo.transform, edgeLocal + Vector3.up * (roomH - lintelH * 0.5f), new Vector3(portalW + 0.1f, lintelH, 0.42f), wallDarkMat, true, rotY);
                        }
                    }
                    else if (isSideOpen)
                    {
                        // Side wall sits strictly on the spine side so adjacent rooms don't duplicate doors!
                        if (p.SpineOrderIndex >= 0)
                        {
                            float doorW = 1.18f;
                            float wingW = (6.0f - doorW) * 0.5f;
                            Vector3 sideAxis = Vector3.Cross(Vector3.up, outW).normalized;
                            Vector3 seamLocal = outW * halfSpan;
                            MakeBox($"SideWallL_{dir}", modGo.transform, seamLocal - sideAxis * (doorW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.38f), wallMat, true, rotY);
                            MakeBox($"SideWallR_{dir}", modGo.transform, seamLocal + sideAxis * (doorW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.38f), wallMat, true, rotY);
                            MakeBox($"SideWallT_{dir}", modGo.transform, seamLocal + Vector3.up * (2.58f + (roomH - 2.58f) * 0.5f), new Vector3(doorW + 0.12f, roomH - 2.58f, 0.40f), wallDarkMat, true, rotY);
                            BuildSingleManualDoor(modGo.transform, $"SingleDoor_{p.GridCell.x}_{p.GridCell.y}_{dir}", wc + seamLocal, rotY, doorW, "Side Room Door");
                            sideDoorsBuilt++;
                            // Breadcrumb chevron into side room
                            BuildFloorArrow(modGo.transform, wc + outW * 1.9f + Vector3.up * 0.012f, rotY, cyanEmMat, 0.55f);
                        }
                    }
                    else if (isBypassOpen)
                    {
                        float archW = bypassDoorWidthSide.Contains((p.GridCell, dir)) ? 1.24f : 2.80f;
                        float wingW = (6.0f - archW) * 0.5f;
                        Vector3 sideAxis = Vector3.Cross(Vector3.up, outW).normalized;
                        Vector3 seamLocal = outW * halfSpan;
                        MakeBox($"BypassWallL_{dir}", modGo.transform, seamLocal - sideAxis * (archW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.36f), wallDarkMat, true, rotY);
                        MakeBox($"BypassWallR_{dir}", modGo.transform, seamLocal + sideAxis * (archW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.36f), wallDarkMat, true, rotY);
                        if (roomH > 2.58f)
                        {
                            MakeBox($"BypassWallT_{dir}", modGo.transform, seamLocal + Vector3.up * (2.58f + (roomH - 2.58f) * 0.5f), new Vector3(archW + 0.12f, roomH - 2.58f, 0.38f), wallDarkMat, true, rotY);
                        }

                        if (bypassDoorSpawn.Contains((p.GridCell, dir)))
                        {
                            BuildSingleManualDoor(modGo.transform, $"BypassDoor_{p.GridCell.x}_{p.GridCell.y}_{dir}", wc + seamLocal, rotY, archW, "Service Bypass Door");
                            sideDoorsBuilt++;
                            BuildFloorArrow(modGo.transform, wc + outW * 1.9f + Vector3.up * 0.012f, rotY, hazardMat, 0.52f);
                        }
                    }
                    else if (hasVentHere)
                    {
                        float vW = vSpec.IsStartingBreakableGrate ? 2.60f : 1.35f;
                        float vH = vSpec.IsStartingBreakableGrate ? 2.76f : 1.35f;
                        float wingW = (6.0f - vW) * 0.5f;
                        Vector3 sideAxis = Vector3.Cross(Vector3.up, outW).normalized;
                        MakeBox($"VentWallL_{dir}", modGo.transform, edgeLocal - sideAxis * (vW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.40f), wallMat, true, rotY);
                        MakeBox($"VentWallR_{dir}", modGo.transform, edgeLocal + sideAxis * (vW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.40f), wallMat, true, rotY);
                        if (roomH > vH + 0.08f)
                        {
                            MakeBox($"VentWallT_{dir}", modGo.transform, edgeLocal + Vector3.up * (vH + (roomH - vH) * 0.5f), new Vector3(vW + 0.08f, roomH - vH, 0.42f), wallDarkMat, true, rotY);
                        }

                        var builtVent = BuildWallVentNode(modGo.transform, vSpec, wc + outW * (halfSpan - 0.16f), rotY, -outW);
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
                        MakeBox($"Wall_{dir}", modGo.transform, edgeLocal + Vector3.up * (roomH * 0.5f), new Vector3(6.04f, roomH, 0.40f), wallMat, true, rotY);
                    }
                }

                // Ceiling vent fallback if cell had a ceiling vent spec
                foreach (VentSpec vs in manifest.Vents)
                {
                    if (vs.GridCell == p.GridCell && vs.IsCeilingVent && !spawnedVents.ContainsKey(vs.VentId))
                    {
                        spawnedVents[vs.VentId] = BuildCeilingVentNode(modGo.transform, vs, wc + Vector3.up * (roomH - 0.08f), roomH);
                    }
                }

                // Module-specific interior architecture, doors, shelves, lights, loot & survival guarantees!
                float facingYaw = BunkerGenerator.DirToYawDeg(p.Facing);
                Vector3 fwdW = BunkerGenerator.DirToWorld(p.Facing);
                Vector3 rightW = Vector3.Cross(Vector3.up, fwdW).normalized;

                if (p.Kind == ChunkKind.StartAirlock)
                {
                    BuildRibbedArch(modGo.transform, wc + fwdW * 2.2f, facingYaw, 5.2f, roomH);
                    CreateMineShaftBulkheadLight(modGo.transform, new Vector3(0f, roomH - 0.18f, 0f), sterileBulb, 52f, 9.0f, 68f, lightId++, true, false);
                    CreateBounceFill(modGo.transform, new Vector3(0f, 2.2f, 1.0f), bounceSlate, 4.0f, 7.2f);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, new Vector3(-2.48f, 0.36f, -0.4f), Vector3.right, kickBlue, 9.5f, 6.2f, kickId++));
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, new Vector3(+2.48f, 0.36f, +1.0f), Vector3.left, kickAmber, 9.5f, 6.2f, kickId++));

                    // Guaranteed CoolantPatch on entry shelf (kept safely outside kick light keep-out!)
                    TagAsMetal(MakeBox("Shelf_Entry", modGo.transform, new Vector3(2.18f, 0.90f, -1.6f), new Vector3(0.55f, 0.08f, 1.9f), steelMat, true));
                    SpawnWorldPickup(modGo.transform, wc + new Vector3(2.15f, 1.02f, -1.6f), WorldItemKind.CoolantPatch, cyanEmMat, steelMat);
                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                    SpawnAmbientDustMotes(modGo.transform, new Vector3(0f, 2.2f, 0f), new Vector3(3.2f, 1.8f, 3.2f), 14);
                    // Continuous Evac beacon coverage inside StartAirlock!
                    CreateRedKlaxonBeacon(modGo.transform, new Vector3(0f, roomH - 0.18f, 1.6f), 45f, 44f);
                    // Starter junk doorstop beside entry bay
                    SpawnWorldPickup(modGo.transform, wc + new Vector3(-2.15f, 0.25f, 1.4f), WorldItemKind.JunkCinderblock, wallDarkMat, darkIronMat);
                }
                else if (p.Kind == ChunkKind.DoubleDoorThreshold)
                {
                    float doorW = BunkerGenerator.DoubleDoorClearWidthM; // 1.90m exact!
                    float wingW = (5.68f - doorW) * 0.5f;
                    MakeBox("Bulkhead_L", modGo.transform, -rightW * (doorW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.36f), wallDarkMat, true, facingYaw);
                    MakeBox("Bulkhead_R", modGo.transform, rightW * (doorW * 0.5f + wingW * 0.5f) + Vector3.up * (roomH * 0.5f), new Vector3(wingW, roomH, 0.36f), wallDarkMat, true, facingYaw);
                    MakeBox("Bulkhead_T", modGo.transform, Vector3.up * (2.58f + (roomH - 2.58f) * 0.5f), new Vector3(doorW + 0.14f, roomH - 2.58f, 0.38f), wallDarkMat, true, facingYaw);
                    BuildManualDoubleDoor(modGo.transform, $"ManualDoubleDoor_{p.SpineOrderIndex}", wc, facingYaw);
                    doubleDoorsBuilt++;

                    CreateRedKlaxonBeacon(modGo.transform, fwdW * 1.0f + Vector3.up * (roomH - 0.18f), p.SpineOrderIndex * 90f, 36f);
                    CreateMineShaftBulkheadLight(modGo.transform, -fwdW * 1.4f + Vector3.up * (roomH - 0.18f), sterileBulb, 48f, 8.6f, 64f, lightId++, true, false);
                    CreateBounceFill(modGo.transform, fwdW * 1.6f + Vector3.up * 2.1f, bounceSlate, 3.6f, 6.8f);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, -rightW * 2.55f - fwdW * 1.8f + Vector3.up * 0.36f, rightW, kickBlue, 9.5f, 6.2f, kickId++));
                    BuildLaneStripeAndArrow(modGo.transform, wc + fwdW * 1.8f, facingYaw);
                }
                else if (p.Kind == ChunkKind.ShelvingSlalom)
                {
                    // Staggered Uline steel racks jutting inward from alternating walls (2.35m long in 5.6m clear span => >= 3.2m clear lane >= 1.65m!)
                    float rackLen = 2.30f;
                    float rackDepth = 0.60f;
                    Vector3 r1Pos = wc - rightW * (2.75f - rackLen * 0.5f) - fwdW * 1.25f;
                    Vector3 r2Pos = wc + rightW * (2.75f - rackLen * 0.5f) + fwdW * 1.25f;
                    float lane1 = 5.60f - rackLen;
                    BuildUlineShelvingRack(modGo.transform, $"Uline_SlalomA_{p.SpineOrderIndex}", r1Pos, facingYaw + 90f, rackLen, rackDepth);
                    BuildUlineShelvingRack(modGo.transform, $"Uline_SlalomB_{p.SpineOrderIndex}", r2Pos, facingYaw + 90f, rackLen, rackDepth);
                    rackBoundsChecks.Add(($"Uline_SlalomA_{p.SpineOrderIndex}", lane1));
                    rackBoundsChecks.Add(($"Uline_SlalomB_{p.SpineOrderIndex}", lane1));

                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.18f), sterileBulb, 50f, 8.8f, 66f, lightId++, true, false);
                    CreateBounceFill(modGo.transform, Vector3.up * 2.3f, bounceSlate, 4.0f, 7.6f);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, rightW * 2.55f - fwdW * 1.5f + Vector3.up * 0.36f, -rightW, kickAmber, 10.0f, 6.2f, kickId++));
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, -rightW * 2.55f + fwdW * 1.5f + Vector3.up * 0.36f, rightW, kickGreen, 10.0f, 6.2f, kickId++));
                }
                else if (p.Kind == ChunkKind.LowPipeGallery)
                {
                    // Low ceiling (2.85m!) + hanging rusted overhead pipes -> showcases Hunter ceiling-scraping hunch!
                    for (int k = -1; k <= 1; k += 2)
                    {
                        TagAsMetal(MakeCyl($"LowPipe_{k}", modGo.transform, rightW * (k * 1.15f) + Vector3.up * (roomH - 0.24f), new Vector3(0.16f, 2.95f, 0.16f), Quaternion.Euler(90f, facingYaw, 0f), rustPipeMat, false));
                    }

                    BuildRibbedArch(modGo.transform, wc - fwdW * 1.8f, facingYaw, 5.2f, roomH);
                    BuildRibbedArch(modGo.transform, wc + fwdW * 1.8f, facingYaw, 5.2f, roomH);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.16f), sterileBulb, 42f, 7.6f, 62f, lightId++, true, false);
                    CreateBounceFill(modGo.transform, Vector3.up * 1.9f, bounceSlate, 3.6f, 6.4f);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, -rightW * 2.55f + Vector3.up * 0.36f, rightW, kickGreen, 10.2f, 6.2f, kickId++));
                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                }
                else if (p.Kind == ChunkKind.CornerBendLeft || p.Kind == ChunkKind.CornerBendRight)
                {
                    // Wide open sweeping corner bay (>= 5.2m inner clearance)
                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                    CreateRedKlaxonBeacon(modGo.transform, Vector3.up * (roomH - 0.18f), p.SpineOrderIndex * 110f, 38f);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.18f), sterileBulb, 52f, 9.2f, 70f, lightId++, true, false);
                    CreateBounceFill(modGo.transform, Vector3.up * 2.3f, bounceSlate, 4.2f, 7.8f);
                    Vector3 outerDir = BunkerGenerator.DirToWorld(p.EntryDir);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, outerDir * 2.55f + Vector3.up * 0.36f, -outerDir, kickAmber, 10.2f, 6.2f, kickId++));
                }
                else if (p.Kind == ChunkKind.JunctionBay)
                {
                    BuildRibbedArch(modGo.transform, wc, facingYaw, 5.4f, roomH);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.18f), sterileBulb, 52f, 9.0f, 68f, lightId++, true, false);
                    CreateBounceFill(modGo.transform, Vector3.up * 2.2f, bounceSlate, 4.0f, 7.5f);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, rightW * 2.55f - fwdW * 2.0f + Vector3.up * 0.36f, -rightW, kickBlue, 9.8f, 6.0f, kickId++));
                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                    SpawnAmbientDustMotes(modGo.transform, new Vector3(0f, 2.2f, 0f), new Vector3(3.4f, 1.8f, 3.4f), 14);
                }
                else if (p.Kind == ChunkKind.OctagonalTurbineChamber)
                {
                    // Soaring 5.8m octagonal turbine room with central pillar ring to loop around & juke monsters!
                    MakeCyl("TurbineCore", modGo.transform, Vector3.up * (roomH * 0.5f), new Vector3(1.15f, roomH * 0.5f, 1.15f), Quaternion.identity, darkIronMat, true);
                    TagAsMetal(MakeCyl("TurbinePipeRing", modGo.transform, Vector3.up * 2.2f, new Vector3(1.65f, 0.18f, 1.65f), Quaternion.identity, rustPipeMat, false));
                    for (int k = 0; k < 4; k++)
                    {
                        float ang = (k * 90f + 45f) * Mathf.Deg2Rad;
                        MakeBox($"TurbineRib_{k}", modGo.transform, new Vector3(Mathf.Cos(ang) * 2.65f, roomH * 0.5f, Mathf.Sin(ang) * 2.65f), new Vector3(0.55f, roomH, 0.55f), wallDarkMat, false, k * 90f + 45f);
                    }
                    CreateRedKlaxonBeacon(modGo.transform, new Vector3(0f, roomH - 0.22f, 2.1f), p.SpineOrderIndex * 70f, 48f);
                    CreateMineShaftBulkheadLight(modGo.transform, new Vector3(0f, roomH - 0.18f, -1.6f), sterileBulb, 68f, 12.5f, 76f, lightId++, true, false);
                    CreateBounceFill(modGo.transform, Vector3.up * 3.0f, bounceSlate, 5.2f, 10f);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, -rightW * 2.55f + Vector3.up * 0.36f, rightW, kickBlue, 10.5f, 6.8f, kickId++));
                    SpawnAmbientDustMotes(modGo.transform, new Vector3(0f, 3.0f, 0f), new Vector3(4.2f, 2.4f, 4.2f), 14);
                }
                else if (p.Kind == ChunkKind.FloodedPipeTrench)
                {
                    // Ankle-deep dark reflective water across entire corridor floor (low caster grip 0.48x + splash footsteps!)
                    GameObject trenchWater = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    trenchWater.name = $"WetPuddle_Trench_{p.SpineOrderIndex}";
                    trenchWater.transform.SetParent(modGo.transform, false);
                    trenchWater.transform.localPosition = new Vector3(0f, 0.045f, 0f);
                    trenchWater.transform.localScale = new Vector3(5.6f, 0.06f, 5.8f);
                    trenchWater.GetComponent<Collider>().isTrigger = true;
                    trenchWater.GetComponent<Renderer>().sharedMaterial = puddleMat;
                    trenchWater.AddComponent<WaterPuddle>().Initialize(2.9f, GameConstants.PUDDLE_LATERAL_FRICTION_MULT, 0f);
                    TagAsMetal(MakeCyl("TrenchPipeL", modGo.transform, -rightW * 2.15f + Vector3.up * 1.15f, new Vector3(0.18f, 2.95f, 0.18f), Quaternion.Euler(90f, facingYaw, 0f), rustPipeMat, false));
                    TagAsMetal(MakeCyl("TrenchPipeR", modGo.transform, rightW * 2.15f + Vector3.up * 1.15f, new Vector3(0.18f, 2.95f, 0.18f), Quaternion.Euler(90f, facingYaw, 0f), rustPipeMat, false));
                    CreateRedKlaxonBeacon(modGo.transform, Vector3.up * (roomH - 0.18f), p.SpineOrderIndex * 60f, 42f);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.18f), new Color(0.74f, 0.90f, 0.94f, 1f), 46f, 9.0f, 68f, lightId++, true, false);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, rightW * 2.48f + Vector3.up * 0.44f, -rightW, kickBlue, 9.5f, 6.2f, kickId++));
                    SpawnWaterDripOverPuddle(modGo.transform, Vector3.up * (roomH - 0.18f), roomH - 0.2f);
                }
                else if (p.Kind == ChunkKind.SlopedRampHall)
                {
                    // Gentle beveled deck speed-ramp (~8° <= 10°!) with steel safety curbs for heavy 360kg dolly fun!
                    CreateBeveledBump(modGo.transform, $"SlopeRamp_{p.SpineOrderIndex}", wc, facingYaw, 4.2f, 0.30f, 1.95f);
                    TagAsMetal(MakeBox("RampRailL", modGo.transform, -rightW * 2.25f + Vector3.up * 0.52f, new Vector3(0.08f, 1.04f, 5.2f), hazardMat, true, facingYaw));
                    TagAsMetal(MakeBox("RampRailR", modGo.transform, rightW * 2.25f + Vector3.up * 0.52f, new Vector3(0.08f, 1.04f, 5.2f), hazardMat, true, facingYaw));
                    CreateRedKlaxonBeacon(modGo.transform, Vector3.up * (roomH - 0.18f), p.SpineOrderIndex * 115f, 42f);
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.18f), sterileBulb, 50f, 9.2f, 70f, lightId++, true, false);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, -rightW * 2.52f + Vector3.up * 0.36f, rightW, kickAmber, 10f, 6.2f, kickId++));
                }
                else if (p.Kind == ChunkKind.CatwalkOverlookBay)
                {
                    // Elevated side steel walkway overlooking the lower bomb lane (scout/cover/flare toss!)
                    TagAsMetal(MakeBox("CatwalkDeck", modGo.transform, -rightW * 1.95f + Vector3.up * 1.88f, new Vector3(1.55f, 0.10f, 5.6f), steelMat, true, facingYaw));
                    TagAsMetal(MakeBox("CatwalkRail", modGo.transform, -rightW * 1.22f + Vector3.up * 2.38f, new Vector3(0.06f, 0.90f, 5.6f), hazardMat, true, facingYaw));
                    TagAsMetal(MakeBox("CatwalkRamp", modGo.transform, -rightW * 1.95f - fwdW * 2.1f + Vector3.up * 0.95f, new Vector3(1.30f, 0.08f, 2.8f), steelMat, true, facingYaw));
                    CreateRedKlaxonBeacon(modGo.transform, Vector3.up * (roomH - 0.18f), p.SpineOrderIndex * 85f, 46f);
                    CreateMineShaftBulkheadLight(modGo.transform, rightW * 0.6f + Vector3.up * (roomH - 0.18f), sterileBulb, 58f, 11.2f, 72f, lightId++, true, false);
                    CreateBounceFill(modGo.transform, Vector3.up * 2.5f, bounceSlate, 4.4f, 8.8f);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, rightW * 2.52f + Vector3.up * 0.36f, -rightW, kickGreen, 10f, 6.2f, kickId++));
                }
                else if (p.Kind == ChunkKind.BypassCorridor)
                {
                    // Narrow maintenance bypass shortcut (player flanking & Act 3 escape loop!)
                    TagAsMetal(MakeCyl("BypassPipe_Top", modGo.transform, new Vector3(0f, roomH - 0.25f, 0f), new Vector3(0.14f, 2.85f, 0.14f), Quaternion.Euler(90f, facingYaw, 0f), rustPipeMat, false));
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.16f), new Color(1.0f, 0.78f, 0.44f, 1f), 28f, 6.8f, 62f, lightId++, false, false);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, rightW * 2.45f + Vector3.up * 0.36f, -rightW, kickAmber, 8.2f, 5.6f, kickId++));
                }
                else if (p.Kind == ChunkKind.SpineStraight)
                {
                    BuildRibbedArch(modGo.transform, wc - fwdW * 2.0f, facingYaw, 5.2f, roomH);
                    BuildRibbedArch(modGo.transform, wc + fwdW * 2.0f, facingYaw, 5.2f, roomH);
                    TagAsMetal(MakeBox("CableTray", modGo.transform, -rightW * 2.0f + Vector3.up * (roomH - 0.18f), new Vector3(0.24f, 0.05f, 5.8f), darkIronMat, false, facingYaw));
                    CreateMineShaftBulkheadLight(modGo.transform, Vector3.up * (roomH - 0.18f), sterileBulb, 48f, 8.6f, 64f, lightId++, true, false);
                    CreateBounceFill(modGo.transform, Vector3.up * 2.2f, bounceSlate, 3.8f, 7.0f);
                    kickInfos.Add(CreateAmbientKickLight(modGo.transform, -rightW * 2.55f + Vector3.up * 0.36f, rightW, kickBlue, 9.8f, 6.0f, kickId++));
                    BuildLaneStripeAndArrow(modGo.transform, wc, facingYaw);
                }
                else
                {
                    // Branching Dead-End Side Loot Rooms (populated cleanly inside LootContainers!)
                    BuildSideLootRoomInterior(modGo.transform, p, wc, facingYaw, ref lightId, ref kickId, kickInfos, rng, kickAmber, kickBlue, kickGreen);
                }

                // Optional beveled expansion bump, puddle strip, and guaranteed leaking pipe station!
                if (p.HasBump && p.SpineOrderIndex > 0 && p.Kind != ChunkKind.DoubleDoorThreshold && p.Kind != ChunkKind.ShelvingSlalom)
                {
                    CreateBeveledBump(modGo.transform, $"Bump_{p.SpineOrderIndex}", wc, facingYaw, 4.4f, 0.068f, 0.42f);
                }

                if (p.HasPuddle && p.SpineOrderIndex != -1)
                {
                    GameObject pud = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pud.name = $"WetPuddle_{p.SpineOrderIndex}_{p.GridCell.x}_{p.GridCell.y}";
                    pud.transform.SetParent(modGo.transform, false);
                    Vector3 pLocal = new Vector3((float)(rng.NextDouble() - 0.5) * 0.8f, 0.015f, (float)(rng.NextDouble() - 0.5) * 0.8f);
                    pud.transform.position = wc + pLocal;
                    pud.transform.localScale = new Vector3(2.4f, 0.02f, 2.6f);
                    pud.GetComponent<Collider>().isTrigger = true;
                    pud.GetComponent<Renderer>().sharedMaterial = puddleMat;
                    pud.AddComponent<WaterPuddle>().Initialize(1.4f, GameConstants.PUDDLE_LATERAL_FRICTION_MULT, 0f);
                    SpawnWaterDripOverPuddle(modGo.transform, pLocal + Vector3.up * (roomH - 0.18f), roomH - 0.2f);
                }

                if (p.HasLeakingPipe)
                {
                    // Mount along an unconnected wall cleanly inside this cell
                    CardinalDir pipeSide = !spineOpenings[p.GridCell].Contains(BunkerGenerator.TurnRight(p.Facing)) && !sideDoorOpenings[p.GridCell].Contains(BunkerGenerator.TurnRight(p.Facing))
                        ? BunkerGenerator.TurnRight(p.Facing)
                        : BunkerGenerator.TurnLeft(p.Facing);
                    Vector3 pOut = BunkerGenerator.DirToWorld(pipeSide);
                    BuildLeakingPipeStation(modGo.transform, wc + pOut * 2.40f + fwdW * 0.8f, BunkerGenerator.DirToYawDeg(pipeSide));
                }

                // Seeded Environmental Storytelling Vignettes + Scatterable Bunker Junk Doorstops!
                if (p.SpineOrderIndex > 0 && p.Kind != ChunkKind.DoubleDoorThreshold)
                {
                    if (p.Vignette != VignetteKind.None)
                    {
                        BuildStoryVignette(modGo.transform, p.Vignette, wc - rightW * 2.28f - fwdW * 1.15f, facingYaw);
                    }

                    if (rng.NextDouble() < 0.72)
                    {
                        WorldItemKind[] junkPool =
                        {
                            WorldItemKind.JunkCinderblock, WorldItemKind.JunkToolbox, WorldItemKind.JunkOilDrum,
                            WorldItemKind.JunkWheelChock, WorldItemKind.JunkAmmoCrate, WorldItemKind.JunkWoodPallet,
                            WorldItemKind.JunkExtinguisherShell
                        };
                        WorldItemKind jk = junkPool[rng.Next(junkPool.Length)];
                        SpawnWorldPickup(modGo.transform, wc + rightW * 2.08f + fwdW * ((float)(rng.NextDouble() - 0.5) * 2.2f) + Vector3.up * 0.35f, jk, rustPipeMat, darkIronMat);
                    }
                }
            }

            // Connect VentNode adjacency graph strictly from manifest.Vents NeighborVentIds!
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

            // Enforce Kick Light >= 1.15m Keep-Out & Uline rack clearance invariants!
            int kickBlocks = EnforceKickLightExclusion(_seedRoot.transform, kickInfos);
            bool shelvesOk = true;
            for (int i = 0; i < rackBoundsChecks.Count; i++)
            {
                if (rackBoundsChecks[i].laneClearM < BunkerGenerator.MinShelfLaneClearanceM)
                {
                    shelvesOk = false;
                    Debug.LogError($"[BunkerGen] Shelf clearance FAIL: {rackBoundsChecks[i].name} ({rackBoundsChecks[i].laneClearM:0.00}m < {BunkerGenerator.MinShelfLaneClearanceM:0.00}m)");
                }
            }

            // Resize AtmosphereZoneTrigger + ReflectionProbe to wrap the FULL generated bunker footprint!
            if (atmosphereInteriorTrigger != null)
            {
                float minZ = Mathf.Max(-3.8f, totalBounds.min.z);
                float maxZ = totalBounds.max.z + 1.0f;
                Vector3 center = new Vector3(totalBounds.center.x, 2.4f, (minZ + maxZ) * 0.5f);
                atmosphereInteriorTrigger.transform.position = center;
                atmosphereInteriorTrigger.size = new Vector3(totalBounds.size.x + 2.0f, 6.8f, Mathf.Max(6f, maxZ - minZ));
            }

            if (interiorReflectionProbe != null)
            {
                interiorReflectionProbe.transform.position = totalBounds.center;
                interiorReflectionProbe.size = totalBounds.size + new Vector3(4f, 2f, 4f);
            }

            // Dynamically rebind Hunter navigation & SectorLoopController containment stations!
            if (hunterAi == null) hunterAi = FindAnyObjectByType<GeigerHunterAI>();
            if (hunterAi != null)
            {
                // Run 3/3 (FINAL RUN) wakes Hunter slightly earlier (32% spine progress vs 38%)!
                float awakenFrac = ContractCycleState.IsFinalRun ? 0.32f : 0.38f;
                hunterAi.SetGeneratedNavigation(
                    manifest.SpineWaypoints.ToArray(),
                    startVentNode,
                    startGrate,
                    awakenFrac,
                    startShaftLight);
            }

            if (sectorLoop == null) sectorLoop = FindAnyObjectByType<SectorLoopController>();
            if (sectorLoop != null)
            {
                sectorLoop.RebindGeneratedContainment(cradleZone, stations, cradleLamp, wallBoardText);
            }

            // Activate The Watchman (Light-Locked Stalker) on Run 2/3, Run 3/3, or Reactor Annex! (F7 toggles in Run 1/3 for instant testing!)
            WatchmanAI watchman = FindAnyObjectByType<WatchmanAI>();
            if (watchman != null)
            {
                bool spawnWatchman = ContractCycleState.RunInCycle >= 2 || dest == BunkerDestination.ReactorAnnex;
                Vector3 wmPos = manifest.SpineWaypoints.Count > 2
                    ? manifest.SpineWaypoints[Mathf.Min(manifest.SpineWaypoints.Count - 2, 3)]
                    : new Vector3(0f, 0f, 22f);
                watchman.SetActiveForRun(spawnWatchman, wmPos);
            }

            string clearCheck = (kickBlocks == 0 && shelvesOk && !manifest.FallbackUsed) ? "PASS" : (shelvesOk && kickBlocks == 0 ? "PASS(FALLBACK)" : "FAIL");
            int totalDoors = doubleDoorsBuilt + sideDoorsBuilt;
            Debug.Log($"[BunkerGen] Site={ContractCycleState.FormatDestinationLabel(dest)} | Seed={seed} | Spine={manifest.SpineChunkCount} chunks (~{manifest.TotalSpineLengthM:0}m) | SideRooms={manifest.SideRoomCount} | BypassLoop={manifest.BypassCellCount} cells | Vents={manifest.Vents.Count} | Doors={totalDoors} ({doubleDoorsBuilt} double) | ClearCheck={clearCheck} | {kickBlocks} KickLightBlocks");

            OnBunkerGenerated?.Invoke(seed);
            return manifest;
        }

        private void BuildSideLootRoomInterior(
            Transform parent, ChunkPlacement p, Vector3 wc, float facingYaw,
            ref int lightId, ref int kickId, List<KickLightRecord> kickInfos, System.Random rng,
            Color kickAmber, Color kickBlue, Color kickGreen)
        {
            Vector3 fwd = BunkerGenerator.DirToWorld(p.Facing);
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Color tint = p.Kind == ChunkKind.SideElectricalCloset
                ? new Color(1.0f, 0.72f, 0.36f, 1f)
                : p.Kind == ChunkKind.SideSupplyCage
                    ? new Color(0.86f, 0.94f, 0.90f, 1f)
                    : new Color(0.76f, 0.92f, 0.96f, 1f);
            Color kick = p.Kind == ChunkKind.SideElectricalCloset ? kickAmber : (p.Kind == ChunkKind.SideSupplyCage ? kickGreen : kickBlue);

            CreateMineShaftBulkheadLight(parent, Vector3.up * (p.ClearHeightM - 0.16f), tint, 36f, 7.2f, 68f, lightId++, false, false);
            kickInfos.Add(CreateAmbientKickLight(parent, -right * 2.52f + Vector3.up * 0.36f, right, kick, 8.8f, 5.4f, kickId++));

            if (p.Kind == ChunkKind.SideElectricalCloset)
            {
                BuildLootContainer(parent, "Locker_Elec", LootContainerKind.SteelLocker, wc + fwd * 2.25f - right * 0.9f, facingYaw + 180f, oliveMat, steelMat,
                    new[] { SpawnContainedPickup(WorldItemKind.CoolantPatch, cyanEmMat, steelMat) });
                BuildLootContainer(parent, "Drawer_Elec", LootContainerKind.FilingDrawer, wc + fwd * 2.20f + right * 0.9f, facingYaw + 180f, steelMat, darkIronMat,
                    new[] { SpawnContainedPickup(WorldItemKind.WindUpTimer, brassMat, darkIronMat) });
            }
            else if (p.Kind == ChunkKind.SideSupplyCage)
            {
                // Guaranteed Canteen + rare spare SovietFlashlight inside Supply Cage!
                BuildLootContainer(parent, "Crate_SupplyA", LootContainerKind.SupplyCrate, wc + fwd * 2.10f - right * 1.0f, facingYaw + 180f, crateWoodMat, darkIronMat,
                    new[] { SpawnContainedPickup(WorldItemKind.Canteen, pipeMat, steelMat), SpawnContainedPickup(WorldItemKind.SovietFlashlight, oliveMat, brassMat) });
                WorldItemKind extra = rng.Next(2) == 0 ? WorldItemKind.WheelGrease : WorldItemKind.Co2Extinguisher;
                BuildLootContainer(parent, "Crate_SupplyB", LootContainerKind.SupplyCrate, wc + fwd * 2.10f + right * 1.0f, facingYaw + 180f, crateWoodMat, darkIronMat,
                    new[] { SpawnContainedPickup(extra, brassMat, steelMat) });
            }
            else
            {
                // High-value Aux Monitoring Room (Isotope Vial / Classified Dossier / Film Reel / rare Nagant M1895!)
                WorldItemKind lootA = rng.Next(2) == 0 ? WorldItemKind.IsotopeVial : WorldItemKind.ClassifiedDossier;
                bool bonusLoot = ContractCycleState.ActiveModifier == ContractModifier.ExtraLoot;
                var auxList = bonusLoot
                    ? new[] { SpawnContainedPickup(lootA, lootA == WorldItemKind.IsotopeVial ? greenEmMat : hazardMat, cyanEmMat), SpawnContainedPickup(WorldItemKind.NagantRevolver, darkIronMat, crateWoodMat) }
                    : new[] { SpawnContainedPickup(lootA, lootA == WorldItemKind.IsotopeVial ? greenEmMat : hazardMat, cyanEmMat), SpawnContainedPickup(WorldItemKind.RubberDoorWedge, darkIronMat, hazardMat) };
                BuildLootContainer(parent, "Locker_Aux", LootContainerKind.SteelLocker, wc + fwd * 2.25f - right * 0.9f, facingYaw + 180f, steelMat, darkIronMat, auxList);
                BuildLootContainer(parent, "Drawer_Aux", LootContainerKind.FilingDrawer, wc + fwd * 2.20f + right * 0.9f, facingYaw + 180f, oliveMat, darkIronMat,
                    new[] { SpawnContainedPickup(WorldItemKind.FilmReel, darkIronMat, brassMat) });
            }
        }

        private (ContainmentCradleZone cradle, ContainmentStationInteractable[] stations, Renderer lamp, TextMesh board)
            BuildContainmentRoom(
                Transform parent, ChunkPlacement p, Vector3 center, ref int lightId, ref int kickId,
                List<KickLightRecord> kickInfos, Color sterileBulb, Color bounceSlate, Color kickBlue, Color kickAmber)
        {
            GameObject room = new GameObject("Chunk_ContainmentRoom");
            room.transform.SetParent(parent, false);
            room.transform.position = center;
            float yaw = BunkerGenerator.DirToYawDeg(p.Facing);
            room.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            const float w = 10.0f;
            const float d = 10.0f;
            const float h = 4.6f;

            // Shell (back wall has centered 4.0m open portal aligned directly to incoming spine seam!)
            MakeBox("Floor_Containment", room.transform, new Vector3(0f, -0.25f, 0f), new Vector3(w + 0.4f, 0.50f, d + 0.4f), floorMat);
            MakeBox("Ceil_Containment", room.transform, new Vector3(0f, h + 0.25f, 0f), new Vector3(w + 0.4f, 0.50f, d + 0.4f), wallDarkMat);
            MakeBox("Wall_Front", room.transform, new Vector3(0f, h * 0.5f, +d * 0.5f), new Vector3(w + 0.4f, h, 0.42f), wallDarkMat);
            MakeBox("Wall_Left", room.transform, new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(0.42f, h, d + 0.4f), wallMat);
            MakeBox("Wall_Right", room.transform, new Vector3(+w * 0.5f, h * 0.5f, 0f), new Vector3(0.42f, h, d + 0.4f), wallMat);
            MakeBox("Wall_BackL", room.transform, new Vector3(-3.5f, h * 0.5f, -d * 0.5f), new Vector3(3.0f, h, 0.42f), wallDarkMat);
            MakeBox("Wall_BackR", room.transform, new Vector3(+3.5f, h * 0.5f, -d * 0.5f), new Vector3(3.0f, h, 0.42f), wallDarkMat);
            MakeBox("Wall_BackTop", room.transform, new Vector3(0f, 3.86f, -d * 0.5f), new Vector3(4.2f, 1.48f, 0.44f), wallDarkMat);

            // Final Containment Room Hydraulic Blast Door ("CONTAINMENT — SEALED", Hold E 0.9s -> 4.4m clear opening!)
            BuildContainmentEntryBlastDoor(room.transform, new Vector3(0f, 0f, -d * 0.5f));

            // Overhead sterile spotlights + red emergency klaxons + kick lights + ambient dust
            CreateMineShaftBulkheadLight(room.transform, new Vector3(0f, h - 0.16f, 0.5f), sterileBulb, 76f, 14f, 74f, lightId++, true, false);
            SpawnAmbientDustMotes(room.transform, new Vector3(0f, 2.8f, 0.5f), new Vector3(6.5f, 2.6f, 6.5f), 14);
            CreateBounceFill(room.transform, new Vector3(0f, 2.8f, 0.5f), bounceSlate, 5.2f, 11f);
            CreateRedKlaxonBeacon(room.transform, new Vector3(-3.6f, h - 0.18f, -2.6f), 0f, 44f);
            CreateRedKlaxonBeacon(room.transform, new Vector3(+3.6f, h - 0.18f, +2.6f), 180f, 44f);
            kickInfos.Add(CreateAmbientKickLight(room.transform, new Vector3(-4.68f, 0.36f, -2.0f), room.transform.right, kickBlue, 11f, 7f, kickId++));
            kickInfos.Add(CreateAmbientKickLight(room.transform, new Vector3(+4.68f, 0.36f, +2.0f), -room.transform.right, kickAmber, 11f, 7f, kickId++));

            // Act 2 Bomb Cradle Zone
            GameObject cradleGo = new GameObject("Act2_BombCradleZone");
            cradleGo.transform.SetParent(room.transform, false);
            cradleGo.transform.localPosition = new Vector3(0f, 0f, 0.6f);
            MakeBox("CradlePad", cradleGo.transform, new Vector3(0f, 0.03f, 0f), new Vector3(2.8f, 0.06f, 3.2f), hazardMat, false);
            MakeBox("CradleRimL", cradleGo.transform, new Vector3(-1.35f, 0.14f, 0f), new Vector3(0.14f, 0.24f, 3.2f), darkIronMat, false);
            MakeBox("CradleRimR", cradleGo.transform, new Vector3(+1.35f, 0.14f, 0f), new Vector3(0.14f, 0.24f, 3.2f), darkIronMat, false);
            BoxCollider trig = cradleGo.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0f, 0.9f, 0f);
            trig.size = new Vector3(2.6f, 1.8f, 3.0f);
            ContainmentCradleZone cradleZone = cradleGo.AddComponent<ContainmentCradleZone>();

            // Cradle Status Lamp + Wall Status Board
            GameObject lampGo = MakeBox("CradleStatusLamp", room.transform, new Vector3(0f, 3.2f, 4.72f), new Vector3(0.85f, 0.24f, 0.14f), greenEmMat, false);
            Renderer lampRend = lampGo.GetComponent<Renderer>();

            GameObject boardGo = new GameObject("WallStatusBoard");
            boardGo.transform.SetParent(room.transform, false);
            boardGo.transform.localPosition = new Vector3(0f, 2.55f, 4.74f);
            boardGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            MakeBox("BoardBack", boardGo.transform, new Vector3(0f, 0f, 0.05f), new Vector3(3.4f, 0.95f, 0.08f), darkIronMat, false);
            TextMesh tm = boardGo.AddComponent<TextMesh>();
            tm.text = "AWAITING PAYLOAD\nDELIVER TO CRADLE";
            tm.characterSize = 0.048f;
            tm.fontSize = 42;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(1.0f, 0.68f, 0.22f, 1f);

            // 2 Coolant Breakers + 3 Stabilizer Rods
            var list = new List<ContainmentStationInteractable>(5);
            list.Add(BuildStation(room.transform, "CoolantBreaker_1", ContainmentStationType.CoolantBreaker, "COOLANT BREAKER A", new Vector3(-4.65f, 1.35f, -0.5f), 90f));
            list.Add(BuildStation(room.transform, "CoolantBreaker_2", ContainmentStationType.CoolantBreaker, "COOLANT BREAKER B", new Vector3(+4.65f, 1.35f, -0.5f), -90f));
            list.Add(BuildStation(room.transform, "StabilizerRod_1", ContainmentStationType.StabilizerRod, "STABILIZER ROD 1", new Vector3(-2.6f, 1.0f, 4.45f), 180f));
            list.Add(BuildStation(room.transform, "StabilizerRod_2", ContainmentStationType.StabilizerRod, "STABILIZER ROD 2", new Vector3(0.0f, 1.0f, 4.45f), 180f));
            list.Add(BuildStation(room.transform, "StabilizerRod_3", ContainmentStationType.StabilizerRod, "STABILIZER ROD 3", new Vector3(+2.6f, 1.0f, 4.45f), 180f));

            // High-value Telemetry Core on pedestal
            MakeBox("TelemetryPedestal", room.transform, new Vector3(-3.6f, 0.45f, 3.2f), new Vector3(0.75f, 0.90f, 0.75f), darkIronMat, true);
            SpawnWorldPickup(room.transform, room.transform.TransformPoint(new Vector3(-3.6f, 1.12f, 3.2f)), WorldItemKind.TelemetryCore, cyanEmMat, hazardMat);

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
            Transform parent, VentSpec spec, Vector3 wallPos, float wallRotY, Vector3 inwardWorldDir)
        {
            GameObject root = new GameObject($"VentNode_{spec.VentId}_{(spec.IsStartingBreakableGrate ? "START" : "DUCT")}");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(wallPos, Quaternion.Euler(0f, wallRotY, 0f));

            BreakableVentGrate grate = null;
            BunkerLightFixture shaftLight = null;
            Transform louverFlap = null;

            if (spec.IsStartingBreakableGrate)
            {
                // Dark recessed steel shaft extending behind the giant breakable grate for the Hunter to wait inside!
                MakeBox("ShaftFloor", root.transform, new Vector3(0f, -0.25f, 1.8f), new Vector3(2.9f, 0.5f, 3.8f), darkIronMat, true);
                MakeBox("ShaftCeil", root.transform, new Vector3(0f, 2.95f, 1.8f), new Vector3(2.9f, 0.4f, 3.8f), darkIronMat, true);
                MakeBox("ShaftBack", root.transform, new Vector3(0f, 1.40f, 3.6f), new Vector3(2.9f, 3.1f, 0.35f), darkIronMat, true);
                MakeBox("ShaftL", root.transform, new Vector3(-1.45f, 1.40f, 1.8f), new Vector3(0.28f, 3.1f, 3.8f), darkIronMat, true);
                MakeBox("ShaftR", root.transform, new Vector3(+1.45f, 1.40f, 1.8f), new Vector3(0.28f, 3.1f, 3.8f), darkIronMat, true);

                grate = BuildBreakableVentGrate(root.transform, wallPos, wallRotY);
                shaftLight = CreateMineShaftBulkheadLight(root.transform, new Vector3(0f, 2.55f, 1.9f), redEmMat != null ? new Color(0.9f, 0.25f, 0.18f) : Color.red, 14f, 5.5f, 65f, 700 + spec.VentId, false, false);
            }
            else
            {
                // Recessed regular vent housing + swinging hinged louver flap
                TagAsMetal(MakeBox("VentBack", root.transform, new Vector3(0f, 0.68f, 0.65f), new Vector3(1.38f, 1.38f, 0.18f), darkIronMat, true));
                TagAsMetal(MakeBox("VentFrameL", root.transform, new Vector3(-0.68f, 0.68f, 0f), new Vector3(0.08f, 1.40f, 0.28f), darkIronMat, false));
                TagAsMetal(MakeBox("VentFrameR", root.transform, new Vector3(+0.68f, 0.68f, 0f), new Vector3(0.08f, 1.40f, 0.28f), darkIronMat, false));
                TagAsMetal(MakeBox("VentFrameT", root.transform, new Vector3(0f, 1.36f, 0f), new Vector3(1.44f, 0.08f, 0.28f), darkIronMat, false));

                GameObject flapHinge = new GameObject("VentLouverHinge");
                flapHinge.transform.SetParent(root.transform, false);
                flapHinge.transform.localPosition = new Vector3(0f, 1.30f, -0.06f);
                TagAsMetal(MakeBox("LouverSlats", flapHinge.transform, new Vector3(0f, -0.60f, 0f), new Vector3(1.26f, 1.22f, 0.045f), rustPipeMat, false));
                louverFlap = flapHinge.transform;
            }

            VentNode vn = root.AddComponent<VentNode>();
            vn.Configure(
                spec.VentId,
                spec.GridCell,
                spec.IsStartingBreakableGrate,
                false,
                inwardWorldDir,
                new Vector3(0f, 0f, -1.45f),
                new Vector3(0f, 0f, spec.IsStartingBreakableGrate ? 1.65f : 0.45f),
                grate,
                louverFlap);
            return (vn, grate, shaftLight);
        }

        private VentNode BuildCeilingVentNode(Transform parent, VentSpec spec, Vector3 ceilingWorldPos, float roomH)
        {
            GameObject root = new GameObject($"VentNode_{spec.VentId}_CEILING");
            root.transform.SetParent(parent, false);
            root.transform.position = ceilingWorldPos;

            TagAsMetal(MakeBox("CeilVentFrame", root.transform, Vector3.zero, new Vector3(1.25f, 0.14f, 1.25f), darkIronMat, false));
            GameObject flapHinge = new GameObject("CeilLouverHinge");
            flapHinge.transform.SetParent(root.transform, false);
            flapHinge.transform.localPosition = new Vector3(0f, -0.06f, 0.56f);
            TagAsMetal(MakeBox("CeilSlats", flapHinge.transform, new Vector3(0f, 0f, -0.56f), new Vector3(1.12f, 0.04f, 1.12f), rustPipeMat, false));

            VentNode vn = root.AddComponent<VentNode>();
            vn.Configure(
                spec.VentId,
                spec.GridCell,
                false,
                true,
                Vector3.forward,
                new Vector3(0f, -roomH + 0.12f, 0f),
                new Vector3(0f, -0.45f, 0f),
                null,
                flapHinge.transform);
            return vn;
        }

        private BreakableVentGrate BuildBreakableVentGrate(Transform parent, Vector3 pos, float rotY)
        {
            GameObject root = new GameObject("BreakableVentGrate_HunterShaft");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            TagAsMetal(MakeBox("GrateFrame_L", root.transform, new Vector3(-1.32f, 1.40f, 0f), new Vector3(0.14f, 2.86f, 0.28f), darkIronMat, true));
            TagAsMetal(MakeBox("GrateFrame_R", root.transform, new Vector3(+1.32f, 1.40f, 0f), new Vector3(0.14f, 2.86f, 0.28f), darkIronMat, true));
            TagAsMetal(MakeBox("GrateFrame_T", root.transform, new Vector3(0f, 2.80f, 0f), new Vector3(2.78f, 0.14f, 0.28f), darkIronMat, true));

            GameObject sealGo = new GameObject("GrateSealBlocker");
            sealGo.transform.SetParent(root.transform, false);
            sealGo.transform.localPosition = new Vector3(0f, 1.40f, 0f);
            BoxCollider sealCol = sealGo.AddComponent<BoxCollider>();
            sealCol.size = new Vector3(2.58f, 2.76f, 0.22f);
            TagAsMetal(sealGo);

            GameObject grateLeaf = new GameObject("VentGrate_Detachable");
            grateLeaf.transform.SetParent(root.transform, false);
            grateLeaf.transform.localPosition = new Vector3(0f, 1.38f, 0f);
            BoxCollider leafCol = grateLeaf.AddComponent<BoxCollider>();
            leafCol.size = new Vector3(2.42f, 2.66f, 0.10f);
            TagAsMetal(grateLeaf);

            for (int i = -5; i <= 5; i++)
                TagAsMetal(MakeBox($"GrateBarV_{i}", grateLeaf.transform, new Vector3(i * 0.22f, 0f, 0f), new Vector3(0.055f, 2.68f, 0.06f), rustPipeMat, false));
            for (int j = -2; j <= 2; j++)
                TagAsMetal(MakeBox($"GrateBarH_{j}", grateLeaf.transform, new Vector3(0f, j * 0.56f, 0.02f), new Vector3(2.52f, 0.075f, 0.05f), darkIronMat, false));

            GameObject glowGo = new GameObject("ShaftCrimsonGlow");
            glowGo.transform.SetParent(root.transform, false);
            glowGo.transform.localPosition = new Vector3(0f, 2.0f, 2.4f);
            Light glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.95f, 0.16f, 0.12f, 1f);
            glow.intensity = 1.15f;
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
            TagAsMetal(MakeCyl("PipeCol", go.transform, new Vector3(0f, 1.4f, 0f), new Vector3(0.16f, 1.4f, 0.16f), Quaternion.identity, pipeMat, true));
            TagAsMetal(MakeBox("Valve", go.transform, new Vector3(0f, 1.1f, -0.18f), new Vector3(0.28f, 0.28f, 0.08f), redEmMat, false));
            BoxCollider trig = go.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0f, 1.1f, -0.45f);
            trig.size = new Vector3(1.1f, 1.6f, 1.1f);
            go.AddComponent<LeakingPipe>();
            SpawnPipeSteamWisp(go.transform, new Vector3(0f, 1.35f, -0.22f));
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
            ApplySoftParticleMat(psGo, new Color(0.84f, 0.90f, 0.90f, 0.18f));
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
            ApplySoftParticleMat(dripGo, new Color(0.64f, 0.80f, 0.86f, 0.55f));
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
            ApplySoftParticleMat(dmGo, new Color(0.86f, 0.90f, 0.84f, 0.12f));
        }

        private static void ApplySoftParticleMat(GameObject go, Color col)
        {
            Shader pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            if (pSh == null) return;
            Material m = new Material(pSh);
            m.SetFloat("_Surface", 1f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = 3000;
            m.color = col;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            go.GetComponent<ParticleSystemRenderer>().material = m;
        }

        private ManualDoubleDoor BuildManualDoubleDoor(Transform parent, string name, Vector3 pos, float rotY)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            TagAsMetal(MakeBox("Frame_L", root.transform, new Vector3(-0.985f, 1.32f, 0f), new Vector3(0.08f, 2.64f, 0.24f), darkIronMat, false));
            TagAsMetal(MakeBox("Frame_R", root.transform, new Vector3(+0.985f, 1.32f, 0f), new Vector3(0.08f, 2.64f, 0.24f), darkIronMat, false));
            TagAsMetal(MakeBox("Frame_Top", root.transform, new Vector3(0f, 2.62f, 0f), new Vector3(2.05f, 0.09f, 0.24f), darkIronMat, false));

            ManualDoorLeaf left = BuildManualLeaf(root.transform, "Leaf_Left", ManualDoorLeafRole.Left, -0.95f, +1f, 0.946f, "Left Door");
            ManualDoorLeaf right = BuildManualLeaf(root.transform, "Leaf_Right", ManualDoorLeafRole.Right, +0.95f, -1f, 0.946f, "Right Door");
            ManualDoubleDoor dbl = root.AddComponent<ManualDoubleDoor>();
            dbl.Configure(left, right);
            return dbl;
        }

        private ManualDoorLeaf BuildSingleManualDoor(Transform parent, string name, Vector3 pos, float rotY, float widthM, string label)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            float hw = widthM * 0.5f;
            TagAsMetal(MakeBox("Frame_L", root.transform, new Vector3(-hw - 0.03f, 1.32f, 0f), new Vector3(0.07f, 2.64f, 0.24f), darkIronMat, false));
            TagAsMetal(MakeBox("Frame_R", root.transform, new Vector3(+hw + 0.03f, 1.32f, 0f), new Vector3(0.07f, 2.64f, 0.24f), darkIronMat, false));
            TagAsMetal(MakeBox("Frame_Top", root.transform, new Vector3(0f, 2.62f, 0f), new Vector3(widthM + 0.14f, 0.09f, 0.24f), darkIronMat, false));
            return BuildManualLeaf(root.transform, "Leaf_Single", ManualDoorLeafRole.Single, -hw, +1f, widthM - 0.01f, label);
        }

        private ManualDoorLeaf BuildManualLeaf(Transform root, string objName, ManualDoorLeafRole role, float hingeX, float dir, float leafWidthM, string label)
        {
            GameObject hinge = new GameObject(objName);
            hinge.transform.SetParent(root, false);
            hinge.transform.localPosition = new Vector3(hingeX, 0f, 0f);

            GameObject blocker = new GameObject($"{objName}_Collider");
            blocker.transform.SetParent(hinge.transform, false);
            blocker.transform.localPosition = new Vector3(dir * leafWidthM * 0.5f, 1.29f, 0f);
            BoxCollider solidCol = blocker.AddComponent<BoxCollider>();
            solidCol.size = new Vector3(leafWidthM - 0.01f, 2.58f, 0.095f);
            TagAsMetal(blocker);

            GameObject proxy = new GameObject($"{objName}_BumpAndInteract");
            proxy.transform.SetParent(hinge.transform, false);
            proxy.transform.localPosition = new Vector3(dir * leafWidthM * 0.5f, 1.29f, 0f);
            BoxCollider proxyCol = proxy.AddComponent<BoxCollider>();
            proxyCol.isTrigger = true;
            proxyCol.size = new Vector3(leafWidthM, 2.52f, 0.22f);

            float halfW = leafWidthM * 0.5f;
            float holeCenter = leafWidthM * 0.62f;
            float holeHalf = Mathf.Min(0.13f, leafWidthM * 0.14f);
            MakeBox("Panel_Bottom", hinge.transform, new Vector3(dir * halfW, 0.74f, 0f), new Vector3(leafWidthM, 1.48f, 0.088f), steelMat, false);
            MakeBox("Panel_Top", hinge.transform, new Vector3(dir * halfW, 2.32f, 0f), new Vector3(leafWidthM, 0.52f, 0.088f), steelMat, false);
            float leftSegW = Mathf.Max(0.12f, holeCenter - holeHalf);
            float rightSegW = Mathf.Max(0.10f, leafWidthM - (holeCenter + holeHalf));
            MakeBox("Panel_HingeSide", hinge.transform, new Vector3(dir * leftSegW * 0.5f, 1.77f, 0f), new Vector3(leftSegW, 0.58f, 0.088f), steelMat, false);
            MakeBox("Panel_CenterSide", hinge.transform, new Vector3(dir * (leafWidthM - rightSegW * 0.5f), 1.77f, 0f), new Vector3(rightSegW, 0.58f, 0.088f), steelMat, false);
            MakeBox("Porthole_Glass", hinge.transform, new Vector3(dir * holeCenter, 1.77f, 0f), new Vector3(holeHalf * 2f, 0.58f, 0.020f), portholeGlassMat, false);
            MakeBox("Kickplate", hinge.transform, new Vector3(dir * halfW, 0.25f, 0f), new Vector3(leafWidthM - 0.01f, 0.48f, 0.108f), darkIronMat, false);
            MakeBox("PushBar_F", hinge.transform, new Vector3(dir * halfW, 1.05f, -0.074f), new Vector3(leafWidthM * 0.74f, 0.06f, 0.05f), darkIronMat, false);
            MakeBox("PushBar_B", hinge.transform, new Vector3(dir * halfW, 1.05f, +0.074f), new Vector3(leafWidthM * 0.74f, 0.06f, 0.05f), darkIronMat, false);

            ManualDoorLeaf leaf = hinge.AddComponent<ManualDoorLeaf>();
            leaf.Configure(role, hinge.transform, solidCol, proxyCol, label, openSign: 1f, openDeg: 96f, closeDegPerSec: 15f);
            return leaf;
        }

        private void BuildUlineShelvingRack(Transform parent, string name, Vector3 pos, float rotY, float lengthM, float depthM)
        {
            GameObject rack = new GameObject(name);
            rack.transform.SetParent(parent, false);
            rack.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            float h = 2.08f;
            float hx = depthM * 0.45f;
            float hz = lengthM * 0.46f;
            BoxCollider bc = rack.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, h * 0.5f, 0f);
            bc.size = new Vector3(depthM, h, lengthM);
            TagAsMetal(rack);

            MakeBox("Post_FL", rack.transform, new Vector3(-hx, h * 0.5f, -hz), new Vector3(0.055f, h, 0.055f), darkIronMat, false);
            MakeBox("Post_FR", rack.transform, new Vector3(+hx, h * 0.5f, -hz), new Vector3(0.055f, h, 0.055f), darkIronMat, false);
            MakeBox("Post_BL", rack.transform, new Vector3(-hx, h * 0.5f, +hz), new Vector3(0.055f, h, 0.055f), darkIronMat, false);
            MakeBox("Post_BR", rack.transform, new Vector3(+hx, h * 0.5f, +hz), new Vector3(0.055f, h, 0.055f), darkIronMat, false);

            float[] ys = { 0.22f, 0.90f, 1.66f };
            for (int i = 0; i < ys.Length; i++)
            {
                MakeBox($"Deck_{i}", rack.transform, new Vector3(0f, ys[i], 0f), new Vector3(depthM, 0.045f, lengthM), steelMat, false);
                MakeBox($"Lip_{i}", rack.transform, new Vector3(+depthM * 0.48f, ys[i], 0f), new Vector3(0.025f, 0.06f, lengthM), hazardMat, false);
            }

            MakeBox("Crate_A", rack.transform, new Vector3(0f, 0.46f, -lengthM * 0.22f), new Vector3(depthM * 0.72f, 0.42f, 0.44f), crateWoodMat, false);
            MakeBox("Crate_B", rack.transform, new Vector3(0f, 1.88f, lengthM * 0.14f), new Vector3(depthM * 0.65f, 0.36f, 0.48f), crateWoodMat, false);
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
            Vector3 scale = kind == WorldItemKind.TelemetryCore ? new Vector3(0.42f, 0.34f, 0.38f)
                : kind == WorldItemKind.Co2Extinguisher ? new Vector3(0.20f, 0.48f, 0.20f)
                : new Vector3(0.20f, 0.24f, 0.18f);
            GameObject vis = MakeBox("Mesh", tmp.transform, Vector3.zero, scale, mainMat, false);
            if (kind == WorldItemKind.IsotopeVial || kind == WorldItemKind.SignalFlare || kind == WorldItemKind.TelemetryCore)
            {
                MakeBox("Accent", vis.transform, new Vector3(0f, 0.32f, 0f), new Vector3(1.1f, 0.25f, 1.1f), accMat, false);
            }

            BoxCollider col = tmp.AddComponent<BoxCollider>();
            col.size = Vector3.Max(scale * 1.4f, new Vector3(0.26f, 0.26f, 0.26f));
            Rigidbody rb = tmp.AddComponent<Rigidbody>();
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
            GameObject arch = new GameObject("RibArch");
            arch.transform.SetParent(parent, false);
            arch.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, rotY, 0f));
            MakeBox("Top", arch.transform, new Vector3(0f, heightM - 0.14f, 0f), new Vector3(widthM, 0.26f, 0.32f), wallDarkMat, false);
            MakeBox("L", arch.transform, new Vector3(-widthM * 0.48f, heightM * 0.5f, 0f), new Vector3(0.22f, heightM, 0.32f), wallDarkMat, false);
            MakeBox("R", arch.transform, new Vector3(+widthM * 0.48f, heightM * 0.5f, 0f), new Vector3(0.22f, heightM, 0.32f), wallDarkMat, false);
        }

        private void BuildLaneStripeAndArrow(Transform parent, Vector3 worldPos, float rotY)
        {
            MakeBox("LaneDash", parent, parent.InverseTransformPoint(worldPos + Vector3.up * 0.008f), new Vector3(0.13f, 0.008f, 1.4f), hazardMat, false, rotY);
            BuildFloorArrow(parent, worldPos + Vector3.up * 0.012f, rotY, hazardMat, 0.85f);
        }

        private void BuildFloorArrow(Transform parent, Vector3 worldPos, float rotY, Material mat, float scale = 0.85f)
        {
            GameObject root = new GameObject("FloorArrow");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, rotY, 0f));
            GameObject l = MakeBox("ArrowL", root.transform, new Vector3(-0.18f * scale, 0f, -0.05f * scale), new Vector3(0.11f * scale, 0.008f, 0.44f * scale), mat, false);
            l.transform.localRotation = Quaternion.Euler(0f, 38f, 0f);
            GameObject r = MakeBox("ArrowR", root.transform, new Vector3(+0.18f * scale, 0f, -0.05f * scale), new Vector3(0.11f * scale, 0.008f, 0.44f * scale), mat, false);
            r.transform.localRotation = Quaternion.Euler(0f, -38f, 0f);
        }

        private void CreateBeveledBump(Transform parent, string name, Vector3 worldPos, float rotY, float widthM, float heightM, float rampRunM)
        {
            float hw = widthM * 0.5f;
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
            root.transform.localPosition = localPos;
            MakeCyl("Collar", root.transform, new Vector3(0f, 0.08f, 0f), new Vector3(0.32f, 0.06f, 0.32f), Quaternion.identity, darkIronMat, false);
            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "BulbCap";
            Destroy(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(root.transform, false);
            bulb.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            bulb.transform.localScale = new Vector3(0.24f, 0.16f, 0.24f);
            Renderer br = bulb.GetComponent<Renderer>();
            br.sharedMaterial = bulbEmMat;

            GameObject spotGo = new GameObject("SpotLight");
            spotGo.transform.SetParent(root.transform, false);
            spotGo.transform.localPosition = Vector3.down * 0.06f;
            spotGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Light l = spotGo.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = lightColor;
            l.intensity = beginDead ? 0f : intensity;
            l.range = range;
            l.spotAngle = spotAngle;
            l.innerSpotAngle = spotAngle * 0.48f;
            l.shadows = LightShadows.None; // BunkerLightManager promotes <= 2 hero shadow spots!
            l.enabled = !beginDead;

            BunkerLightFixture fix = root.AddComponent<BunkerLightFixture>();
            fix.Configure(l, br, intensity, lightColor, id, shadowCandidate, beginDead);
            if (!beginDead && id < 700 && shadowCandidate)
            {
                // Subtle swaying pendant motion on hallway mine-shaft spotlights!
                AmbientSwayProp sway = root.AddComponent<AmbientSwayProp>();
                sway.ConfigureSway(2.2f, 0.28f + (id % 5) * 0.03f, id * 0.7f);
            }
            return fix;
        }

        private KickLightRecord CreateAmbientKickLight(Transform parent, Vector3 localPos, Vector3 outwardDir, Color glowColor, float intensity, float range, int id)
        {
            GameObject root = new GameObject($"KickLight_{id}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            MakeBox("Housing", root.transform, Vector3.zero, new Vector3(0.08f, 0.14f, 0.36f), darkIronMat, false);
            GameObject bar = MakeBox("EmissiveBar", root.transform, Vector3.zero, new Vector3(0.11f, 0.08f, 0.28f), bulbEmMat, false);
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
            MakeCyl("MountBase", root.transform, new Vector3(0f, 0.10f, 0f), new Vector3(0.32f, 0.06f, 0.32f), Quaternion.identity, darkIronMat, false);
            GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "RedGlassDome";
            Destroy(dome.GetComponent<Collider>());
            dome.transform.SetParent(root.transform, false);
            dome.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            dome.transform.localScale = new Vector3(0.24f, 0.28f, 0.24f);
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
            spot.innerSpotAngle = 24f;
            spot.range = 13.5f;
            spot.intensity = 0f;
            spot.enabled = false;
            spot.shadows = LightShadows.None;

            RedKlaxonBeacon beacon = root.AddComponent<RedKlaxonBeacon>();
            beacon.Configure(rotor.transform, spot, dr, phaseDeg, intensity);
            return beacon;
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
                    n.StartsWith("Drawer_") || n.StartsWith("Shelf_Entry") || n.StartsWith("TelemetryPedestal"))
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

        private void BuildContainmentEntryBlastDoor(Transform roomRoot, Vector3 localPos)
        {
            GameObject root = new GameObject("BlastDoor_CONTAINMENT_FINAL");
            root.transform.SetParent(roomRoot, false);
            root.transform.localPosition = localPos;

            TagAsMetal(MakeBox("HeaderStencil", root.transform, new Vector3(0f, 3.30f, -0.24f), new Vector3(4.4f, 0.28f, 0.14f), hazardMat, false));
            GameObject stTxt = new GameObject("ContainmentStencil");
            stTxt.transform.SetParent(root.transform, false);
            stTxt.transform.localPosition = new Vector3(0f, 3.30f, -0.34f);
            TextMesh stm = stTxt.AddComponent<TextMesh>();
            stm.text = "CONTAINMENT — SEALED";
            stm.characterSize = 0.036f;
            stm.fontSize = 36;
            stm.anchor = TextAnchor.MiddleCenter;
            stm.alignment = TextAlignment.Center;
            stm.color = new Color(1f, 0.34f, 0.18f, 1f);

            GameObject left = TagAsMetal(MakeBox("Leaf_Left", root.transform, new Vector3(-1.12f, 1.56f, 0f), new Vector3(2.24f, 3.12f, 0.24f), steelMat, true));
            GameObject right = TagAsMetal(MakeBox("Leaf_Right", root.transform, new Vector3(+1.12f, 1.56f, 0f), new Vector3(2.24f, 3.12f, 0.24f), steelMat, true));

            // Dual-sided wheel interact triggers (outside & inside!)
            BoxCollider trigOut = root.AddComponent<BoxCollider>();
            trigOut.isTrigger = true;
            trigOut.center = new Vector3(0f, 1.35f, -0.65f);
            trigOut.size = new Vector3(4.2f, 2.2f, 1.0f);
            BoxCollider trigIn = root.AddComponent<BoxCollider>();
            trigIn.isTrigger = true;
            trigIn.center = new Vector3(0f, 1.35f, +0.65f);
            trigIn.size = new Vector3(4.2f, 2.2f, 1.0f);

            GameObject beaconGo = MakeBox("ContainmentDoorBeacon", root.transform, new Vector3(0f, 3.55f, -0.35f), new Vector3(0.32f, 0.24f, 0.24f), redEmMat, false);
            Light bLight = beaconGo.AddComponent<Light>();
            bLight.type = LightType.Point;
            bLight.color = new Color(1f, 0.25f, 0.10f, 1f);
            bLight.range = 6.5f;
            bLight.intensity = 2.8f;
            bLight.shadows = LightShadows.None;

            BlastDoorBulkhead door = root.AddComponent<BlastDoorBulkhead>();
            door.Configure(left.transform, right.transform, "CONTAINMENT BLAST DOOR", 2.2f, 0.9f, false, false, bLight, beaconGo.GetComponent<Renderer>(), canReopen: true, permanentSeal: false);
            // Synced cleanly via KlaxonSectorNetSync (never add un-spawned FishNet NetworkObject dynamically at runtime!).
        }

        private void BuildStoryVignette(Transform parent, VignetteKind kind, Vector3 worldPos, float rotY)
        {
            GameObject v = new GameObject($"Vignette_{kind}");
            v.transform.SetParent(parent, false);
            v.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, rotY, 0f));

            switch (kind)
            {
                case VignetteKind.TippedStretcher:
                    MakeBox("StretcherFrame", v.transform, new Vector3(0f, 0.20f, 0f), new Vector3(0.55f, 0.08f, 1.45f), steelMat, false).transform.localRotation = Quaternion.Euler(0f, 12f, 68f);
                    break;
                case VignetteKind.SpilledBarrel:
                    MakeCyl("BarrelSide", v.transform, new Vector3(0f, 0.26f, 0f), new Vector3(0.52f, 0.42f, 0.52f), Quaternion.Euler(90f, 22f, 0f), rustPipeMat, false);
                    MakeBox("SpillPool", v.transform, new Vector3(0.32f, 0.015f, 0f), new Vector3(0.65f, 0.01f, 0.55f), greenEmMat, false);
                    break;
                case VignetteKind.DeadRadioDesk:
                    MakeBox("Desk", v.transform, new Vector3(0f, 0.42f, 0f), new Vector3(0.55f, 0.84f, 0.95f), oliveMat, false);
                    MakeBox("TubeGlow", v.transform, new Vector3(0f, 0.92f, 0f), new Vector3(0.24f, 0.18f, 0.28f), redEmMat, false);
                    break;
                case VignetteKind.WarningPlacards:
                    MakeBox("PlacardA", v.transform, new Vector3(-0.34f, 1.42f, 0f), new Vector3(0.04f, 0.52f, 0.40f), hazardMat, false);
                    MakeBox("PlacardB", v.transform, new Vector3(-0.34f, 1.48f, 0.44f), new Vector3(0.04f, 0.36f, 0.28f), redEmMat, false);
                    break;
                case VignetteKind.SwingingCables:
                    GameObject cab = MakeCyl("DangleCable", v.transform, new Vector3(0f, 2.75f, 0f), new Vector3(0.05f, 0.72f, 0.05f), Quaternion.identity, darkIronMat, false);
                    AmbientSwayProp sp = cab.AddComponent<AmbientSwayProp>();
                    sp.ConfigureSway(7.5f, 0.42f, rotY * 0.1f);
                    break;
            }
        }

        private static GameObject TagAsMetal(GameObject go)
        {
            if (go == null) return null;
            try { go.tag = "Metal"; } catch (UnityException) { }
            return go;
        }
    }
}
