using Klaxon.Acoustics;
using Klaxon.AI;
using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.DebugTools;
using Klaxon.Input;
using Klaxon.Items;
using Klaxon.Player;
using Klaxon.Settings;
using Klaxon.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Klaxon.Editor
{
    /// <summary>
    /// Builds the dark, claustrophobic Soviet brutalist underground bunker tunnel for Phase 1:
    /// Exterior Approach Pad (truck parked 6.0m clear) -> Closed Dual-Sided Entry Blast Door
    /// -> Cramped Entry Vestibule -> Ribbed Concrete Tunnel w/ Cable Trays &amp; Pipes
    /// -> West Side Alcove (loot shelves + leaking pipe) -> Tense 90° Bend + S-Curve
    /// -> Narrow 1.62m Pinch Doorframe (~0.26m margin/side!) -> High-Ceiling Containment Room.
    /// Zero starting canteen — discoverable items placed physically on crates &amp; shelves!
    /// </summary>
    public static class Phase1GreyboxSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Phase1_GreyboxTest.unity";
        private const string MaterialsDir = "Assets/_Project/Art/Greybox";
        private const string PanelSettingsPath = "Assets/_Project/UI/KlaxonPanelSettings.asset";
        private const string HudUxmlPath = "Assets/_Project/UI/HUD/KlaxonHud.uxml";
        private const string DebugUxmlPath = "Assets/_Project/UI/Debug/DebugOverlay.uxml";
        private const string InputActionsPath = "Assets/_Project/Input/KlaxonInputActions.inputactions";
        private const string DollyConfigPath = "Assets/_Project/Config/Game/BombDollyConfig.asset";

        [MenuItem("KLAXON/Build Phase 1 Greybox Scene")]
        public static void BuildScene()
        {
            EnsureFolders();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Oppressive dark subterranean ambient & tight slate-green fog (native resolution, crisp shadows!)
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.032f, 0.042f, 0.038f, 1f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.045f, 0.068f, 0.060f, 1f);
            RenderSettings.fogStartDistance = 4.5f;
            RenderSettings.fogEndDistance = 24.5f;

            Material concreteMat = GetOrCreateLitMaterial("Greybox_Concrete", new Color(0.24f, 0.26f, 0.25f));
            Material concreteDarkMat = GetOrCreateLitMaterial("Greybox_ConcreteDark", new Color(0.16f, 0.17f, 0.17f));
            Material floorMat = GetOrCreateLitMaterial("Greybox_Floor", new Color(0.18f, 0.19f, 0.19f));
            Material steelMat = GetOrCreateLitMaterial("Greybox_Steel", new Color(0.22f, 0.24f, 0.26f), 0.72f, 0.44f);
            Material rustPipeMat = GetOrCreateLitMaterial("Greybox_RustPipe", new Color(0.32f, 0.19f, 0.14f), 0.65f, 0.32f);
            Material warheadMat = GetOrCreateLitMaterial("Greybox_Warhead", new Color(0.30f, 0.35f, 0.25f), 0.45f, 0.35f);
            Material lampMat = GetOrCreateLitMaterial("Greybox_StatusLamp", new Color(0.24f, 0.85f, 0.32f), 0.1f, 0.7f, true);
            Material handleBarMat = GetOrCreateLitMaterial("Greybox_HandleBar", new Color(0.26f, 0.28f, 0.30f), 0.75f, 0.50f);
            Material pipeMat = GetOrCreateLitMaterial("Greybox_Pipe", new Color(0.32f, 0.46f, 0.54f), 0.8f, 0.50f);
            Material hazardMat = GetOrCreateLitMaterial("Greybox_Hazard", new Color(0.72f, 0.54f, 0.16f), 0.08f, 0.25f);
            Material darkIronMat = GetOrCreateLitMaterial("Greybox_DarkIron", new Color(0.13f, 0.14f, 0.15f), 0.78f, 0.36f);
            Material brassMat = GetOrCreateLitMaterial("Greybox_Brass", new Color(0.68f, 0.56f, 0.24f), 0.85f, 0.52f);
            Material oliveTruckMat = GetOrCreateLitMaterial("Greybox_SovietOlive", new Color(0.22f, 0.27f, 0.19f), 0.25f, 0.28f);
            Material tireMat = GetOrCreateLitMaterial("Greybox_Tire", new Color(0.08f, 0.08f, 0.08f), 0.05f, 0.18f);
            Material glassMat = GetOrCreateLitMaterial("Greybox_CabGlass", new Color(0.14f, 0.22f, 0.24f), 0.3f, 0.85f);
            Material crateWoodMat = GetOrCreateLitMaterial("Greybox_WoodCrate", new Color(0.32f, 0.24f, 0.16f), 0.05f, 0.2f);
            Material redEmMat = GetOrCreateLitMaterial("Greybox_RedEmissive", new Color(0.95f, 0.14f, 0.10f), 0.1f, 0.65f, true);
            Material cyanEmMat = GetOrCreateLitMaterial("Greybox_CyanEmissive", new Color(0.22f, 0.82f, 0.94f), 0.1f, 0.7f, true);
            Material fluorEmMat = GetOrCreateLitMaterial("Greybox_FluorTube", new Color(0.72f, 0.94f, 0.82f), 0.05f, 0.8f, true);
            Material headlightMat = GetOrCreateLitMaterial("Greybox_Headlight", new Color(1.0f, 0.94f, 0.72f), 0.05f, 0.9f, true);
            Material steamMat = GetOrCreateTransparentMaterial("Greybox_Steam", new Color(0.86f, 0.90f, 0.92f, 0.35f));
            Material puddleMat = GetOrCreateTransparentMaterial("Greybox_Puddle", new Color(0.12f, 0.32f, 0.44f, 0.68f));

            // 1. Dark Winding Claustrophobic Soviet Bunker Tunnel
            BlastDoorBulkhead entryDoor = BuildSovietBunkerTunnel(
                floorMat, concreteMat, concreteDarkMat, hazardMat, steelMat, darkIronMat, rustPipeMat, redEmMat, fluorEmMat, puddleMat, pipeMat, crateWoodMat, cyanEmMat, lampMat, oliveTruckMat, brassMat);

            // 2. Audio Mixer + Deep Metallic Klaxon Siren Hook
            GameObject audioObj = new GameObject("KlaxonAudioSystem");
            audioObj.AddComponent<KlaxonAudioMixerHook>();

            // 3. Demo-active GeigerHunter AI lurking in the dark high-ceiling Containment Room
            GameObject hunterObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            hunterObj.name = "GeigerHunter_Greybox";
            hunterObj.transform.position = new Vector3(13.8f, 1.05f, 35.8f);
            hunterObj.transform.localScale = new Vector3(0.85f, 1.05f, 0.85f);
            hunterObj.GetComponent<Renderer>().sharedMaterial = darkIronMat;
            GameObject eyeObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eyeObj.name = "SensorEye";
            Object.DestroyImmediate(eyeObj.GetComponent<Collider>());
            eyeObj.transform.SetParent(hunterObj.transform, false);
            eyeObj.transform.localPosition = new Vector3(0f, 0.48f, 0.36f);
            eyeObj.transform.localScale = Vector3.one * 0.28f;
            eyeObj.GetComponent<Renderer>().sharedMaterial = redEmMat;
            GeigerHunterAI hunter = hunterObj.AddComponent<GeigerHunterAI>();
            GameObject wp1 = new GameObject("HunterWP_1"); wp1.transform.position = new Vector3(7.6f, 0.1f, 35.8f);
            GameObject wp2 = new GameObject("HunterWP_2"); wp2.transform.position = new Vector3(14.6f, 0.1f, 35.8f);
            hunter.SetPatrolWaypoints(new[] { wp1.transform, wp2.transform });

            // 4. Shared Settings UI + Pause & Detonation Debrief UI Toolkit Document
            PanelSettings sharedPs = GetOrCreatePanelSettings();
            VisualTreeAsset settingsUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Menu/SettingsScreen.uxml");
            SettingsScreenController sharedSettings = null;
            if (settingsUxml != null)
            {
                UIDocument settingsDoc = CreateDebugDocument("SettingsScreen_UI", sharedPs, settingsUxml, 50);
                sharedSettings = settingsDoc.gameObject.AddComponent<SettingsScreenController>();
                sharedSettings.SetReferences(settingsDoc, AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath));
            }

            PauseAndSummaryController pauseCtrl = null;
            VisualTreeAsset pauseUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Menu/PauseAndSummary.uxml");
            if (pauseUxml != null)
            {
                pauseCtrl = CreateUiDocument<PauseAndSummaryController>("PauseSummary_UI", sharedPs, pauseUxml, 20);
                pauseCtrl.SetSettingsScreen(sharedSettings);
            }

            // 5. Non-destructive URP Post-Processing Atmosphere Controller (base 10, alert 50)
            GameObject atmosObj = new GameObject("BunkerAtmosphereController");
            BunkerAtmosphereController atmos = atmosObj.AddComponent<BunkerAtmosphereController>();

            // 6. 4-Handle Spring-Physics Bomb Dolly with Real Atomic Bomb Silhouette + Diegetic Handlebar Panel
            BombDollyController dolly = BuildBombDolly(steelMat, warheadMat, lampMat, handleBarMat, brassMat, hazardMat, darkIronMat, redEmMat, cyanEmMat);
            SimulatedHandAnchor simHands = dolly.gameObject.AddComponent<SimulatedHandAnchor>();
            simHands.SetDolly(dolly);

            // 7. Player Rig (EMPTY-HANDED SPAWN + 4-slot inventory + F flashlight + Sprint/Jump overhaul)
            GreyboxPlayerController player = BuildPlayer(dolly, simHands, steamMat, puddleMat);

            // 8. Soviet-Era Flatbed Cargo Truck parked 6.0m back from closed blast door!
            SovietTruckIntro truckIntro = BombAndTruckVisualBuilder.BuildSovietTruck(
                null,
                dolly,
                player.transform,
                oliveTruckMat,
                darkIronMat,
                steelMat,
                tireMat,
                glassMat,
                headlightMat,
                redEmMat,
                hazardMat);

            if (truckIntro.DollyBedAnchor != null)
            {
                dolly.transform.SetPositionAndRotation(truckIntro.DollyBedAnchor.position, truckIntro.DollyBedAnchor.rotation);
            }

            if (truckIntro.PlayerBedAnchor != null)
            {
                player.transform.SetPositionAndRotation(truckIntro.PlayerBedAnchor.position, Quaternion.identity);
            }

            // 9. 4-Stage Detonation Sequence & Intro Skip Coordinator
            GameObject detObj = new GameObject("DetonationSequenceController");
            DetonationSequenceController detCtrl = detObj.AddComponent<DetonationSequenceController>();
            detCtrl.SetReferences(dolly, player, pauseCtrl, truckIntro, entryDoor, atmos);

            // 10. Minimalist UI Toolkit HUD & Debug Harness (stats strictly gated behind F3!)
            PanelSettings panelSettings = GetOrCreatePanelSettings();
            KlaxonHudController hudController = CreateUiDocument<KlaxonHudController>(
                "KlaxonHud_UI",
                panelSettings,
                AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath),
                0);
            hudController.BindInventory(player.Inventory);

            UIDocument debugDoc = CreateDebugDocument(
                "DebugOverlay_UI",
                panelSettings,
                AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DebugUxmlPath),
                10);

            GameObject harnessObj = new GameObject("DebugCheatHarness");
            DebugCheatHarness harness = harnessObj.AddComponent<DebugCheatHarness>();
            harness.SetReferences(debugDoc, hudController, player, player.InputReader, dolly, simHands, player.Canteen);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Built claustrophobic bunker tunnel scene at {ScenePath}.");
        }

        private static BlastDoorBulkhead BuildSovietBunkerTunnel(
            Material floorMat,
            Material wallMat,
            Material wallDarkMat,
            Material hazardMat,
            Material steelMat,
            Material darkIronMat,
            Material rustPipeMat,
            Material redEmMat,
            Material fluorEmMat,
            Material puddleMat,
            Material pipeMat,
            Material crateWoodMat,
            Material cyanEmMat,
            Material greenEmMat,
            Material oliveTruckMat,
            Material brassMat)
        {
            GameObject root = new GameObject("SovietBunker_TunnelComplex");

            // ===== ZONE 1: Exterior Concrete Approach Pad (truck stops at z=-15.4, ramp toe -10.82 => 6.0m clearance!) =====
            CreateBox("Floor_ExteriorPad", root.transform, new Vector3(0f, -0.25f, -18.0f), new Vector3(24f, 0.5f, 26.8f), floorMat);
            CreateBox("ExteriorLane_L", root.transform, new Vector3(-1.85f, 0.012f, -17.5f), new Vector3(0.14f, 0.01f, 22f), hazardMat, false);
            CreateBox("ExteriorLane_R", root.transform, new Vector3(+1.85f, 0.012f, -17.5f), new Vector3(0.14f, 0.01f, 22f), hazardMat, false);
            CreateBox("ExteriorWall_Back", root.transform, new Vector3(0f, 2.0f, -31.2f), new Vector3(24f, 4.0f, 0.6f), wallDarkMat);
            CreateBox("ExteriorWall_Left", root.transform, new Vector3(-11.8f, 2.0f, -18.0f), new Vector3(0.6f, 4.0f, 26.8f), wallDarkMat);
            CreateBox("ExteriorWall_Right", root.transform, new Vector3(+11.8f, 2.0f, -18.0f), new Vector3(0.6f, 4.0f, 26.8f), wallDarkMat);
            // Exterior pole floodlight w/ arm & lamp head (1 of 4 key shadow lights)
            CreateBox("ExteriorFloodPole", root.transform, new Vector3(-5.8f, 3.0f, -10.2f), new Vector3(0.18f, 6.0f, 0.18f), darkIronMat, true);
            CreateBox("ExteriorFloodArm", root.transform, new Vector3(-4.95f, 5.85f, -10.2f), new Vector3(1.8f, 0.14f, 0.16f), darkIronMat, false);
            CreateBox("ExteriorFloodHead", root.transform, new Vector3(-4.2f, 5.68f, -10.2f), new Vector3(0.65f, 0.22f, 0.48f), fluorEmMat, false);
            CreateOverheadLight("Light_ExteriorPad", new Vector3(-4.2f, 5.4f, -10.6f), new Color(0.76f, 0.86f, 0.84f), 11.5f, 26f, LightShadows.Soft);

            // Supply crate beside the lowered truck ramp holding starter discoverable Canteen & Signal Flare!
            GameObject crate = CreateBox("SupplyCrate_TruckSide", root.transform, new Vector3(-2.45f, 0.36f, -11.4f), new Vector3(0.95f, 0.72f, 1.35f), crateWoodMat, true);
            SpawnWorldPickup(root.transform, new Vector3(-2.45f, 0.84f, -11.05f), WorldItemKind.Canteen, pipeMat, steelMat);
            SpawnWorldPickup(root.transform, new Vector3(-2.45f, 0.86f, -11.75f), WorldItemKind.SignalFlare, redEmMat, hazardMat);

            // ===== ZONE 2: Bunker Facade & Dual-Sided Entry Blast Door Airlock (z=-4.5, 4.4m clear width!) =====
            CreateBox("Facade_Left", root.transform, new Vector3(-7.0f, 2.4f, -4.5f), new Vector3(9.6f, 4.8f, 0.7f), wallDarkMat);
            CreateBox("Facade_Right", root.transform, new Vector3(+7.0f, 2.4f, -4.5f), new Vector3(9.6f, 4.8f, 0.7f), wallDarkMat);
            CreateBox("Facade_Top", root.transform, new Vector3(0f, 4.1f, -4.5f), new Vector3(4.8f, 1.4f, 0.75f), wallDarkMat);
            CreateBox("AirlockHeader", root.transform, new Vector3(0f, 3.45f, -4.5f), new Vector3(4.6f, 0.25f, 0.82f), hazardMat, false);
            BlastDoorBulkhead entryDoor = BuildReusableBlastDoor(
                root.transform, new Vector3(0f, 0f, -4.5f), "ENTRY BLAST DOOR",
                steelMat, darkIronMat, hazardMat, redEmMat, startOpen: false, isAirlock: false, canReopen: true);

            // ===== ZONE 3: Cramped Entry Vestibule (z = -4.2 .. +2.0, width 4.8m, ceiling 3.35m) =====
            CreateBox("Floor_Vestibule", root.transform, new Vector3(0f, -0.25f, -1.1f), new Vector3(5.2f, 0.5f, 6.8f), floorMat);
            CreateBox("Ceil_Vestibule", root.transform, new Vector3(0f, 3.60f, -1.1f), new Vector3(5.4f, 0.5f, 6.8f), wallDarkMat);
            CreateBox("Vest_WallL", root.transform, new Vector3(-2.55f, 1.75f, -1.1f), new Vector3(0.4f, 3.5f, 6.8f), wallMat);
            CreateBox("Vest_WallR", root.transform, new Vector3(+2.55f, 1.75f, -1.1f), new Vector3(0.4f, 3.5f, 6.8f), wallMat);
            CreateCagedFluorescent(root.transform, new Vector3(0f, 3.24f, -1.2f), fluorEmMat, darkIronMat, 3.6f, 11f, 0.25f, 101, LightShadows.Soft);

            // Entry vestibule wall shelf with discoverable Grease, Coolant Patch & Dossier!
            CreateBox("Shelf_Entry", root.transform, new Vector3(2.05f, 0.90f, -1.2f), new Vector3(0.55f, 0.08f, 2.2f), steelMat, true);
            CreateBox("Shelf_Entry_Leg1", root.transform, new Vector3(2.05f, 0.45f, -2.1f), new Vector3(0.45f, 0.90f, 0.08f), darkIronMat, false);
            CreateBox("Shelf_Entry_Leg2", root.transform, new Vector3(2.05f, 0.45f, -0.3f), new Vector3(0.45f, 0.90f, 0.08f), darkIronMat, false);
            SpawnWorldPickup(root.transform, new Vector3(2.02f, 1.04f, -1.85f), WorldItemKind.WheelGrease, oliveTruckMat, hazardMat);
            SpawnWorldPickup(root.transform, new Vector3(2.02f, 1.02f, -1.20f), WorldItemKind.CoolantPatch, cyanEmMat, steelMat);
            SpawnWorldPickup(root.transform, new Vector3(2.02f, 0.99f, -0.55f), WorldItemKind.ClassifiedDossier, crateWoodMat, redEmMat);

            // ===== ZONE 4: Ribbed Claustrophobic Main Tunnel (z = +2.0 .. +14.0, width 3.9m, ceiling 3.55m) =====
            CreateBox("Floor_MainTunnel", root.transform, new Vector3(0f, -0.25f, 8.0f), new Vector3(4.5f, 0.5f, 12.6f), floorMat);
            CreateBox("Ceil_MainTunnel", root.transform, new Vector3(0f, 3.80f, 8.0f), new Vector3(4.8f, 0.5f, 12.8f), wallDarkMat);
            CreateBox("Main_WallR", root.transform, new Vector3(+2.15f, 1.85f, 8.0f), new Vector3(0.4f, 3.7f, 12.4f), wallMat);
            // West wall split for the Side Alcove opening (z = 5.6 .. 9.8 open!)
            CreateBox("Main_WallL_South", root.transform, new Vector3(-2.15f, 1.85f, 3.8f), new Vector3(0.4f, 3.7f, 3.8f), wallMat);
            CreateBox("Main_WallL_North", root.transform, new Vector3(-2.15f, 1.85f, 11.9f), new Vector3(0.4f, 3.7f, 4.4f), wallMat);

            // Ribbed concrete ceiling arches + exposed overhead cable tray + rusted bulkhead pipes!
            float[] archZs = { 2.6f, 5.2f, 7.8f, 10.4f, 13.0f };
            for (int i = 0; i < archZs.Length; i++)
            {
                float az = archZs[i];
                CreateBox($"ArchTop_{i}", root.transform, new Vector3(0f, 3.40f, az), new Vector3(4.0f, 0.28f, 0.34f), wallDarkMat, false);
                CreateBox($"ArchR_{i}", root.transform, new Vector3(+1.86f, 1.75f, az), new Vector3(0.22f, 3.3f, 0.34f), wallDarkMat, true);
                if (az < 5.4f || az > 10.0f)
                {
                    CreateBox($"ArchL_{i}", root.transform, new Vector3(-1.86f, 1.75f, az), new Vector3(0.22f, 3.3f, 0.34f), wallDarkMat, true);
                }
            }

            // Overhead cable tray offset cleanly clear of ceiling fluorescent fixtures!
            CreateBox("CableTray_Main", root.transform, new Vector3(-1.12f, 3.12f, 8.0f), new Vector3(0.46f, 0.08f, 15.0f), darkIronMat, false);
            // Rusted bulkhead pipes bolted along upper walls
            CreateCyl("BulkheadPipe_R1", root.transform, new Vector3(+1.82f, 2.55f, 8.0f), new Vector3(0.16f, 7.5f, 0.16f), Quaternion.Euler(90f, 0f, 0f), rustPipeMat, false);
            CreateCyl("BulkheadPipe_R2", root.transform, new Vector3(+1.82f, 2.84f, 8.0f), new Vector3(0.12f, 7.5f, 0.12f), Quaternion.Euler(90f, 0f, 0f), pipeMat, false);

            // Faded yellow dashed lane stripe guiding into the dark
            for (float lz = -2.2f; lz <= 15.5f; lz += 2.2f)
            {
                CreateBox($"LaneDash_{lz:0}", root.transform, new Vector3(0f, 0.008f, lz), new Vector3(0.13f, 0.008f, 1.15f), hazardMat, false);
            }

            // Expansion-joint concrete speed bumps (trigger unmistakable bomb jolt/needle/spark/audio!)
            CreateBox("ExpansionBump_1", root.transform, new Vector3(0f, 0.042f, 4.6f), new Vector3(3.8f, 0.084f, 0.34f), hazardMat, true);
            CreateBox("ExpansionBump_2", root.transform, new Vector3(0f, 0.050f, 8.8f), new Vector3(3.8f, 0.100f, 0.36f), hazardMat, true);

            // Wet puddle strip in dark tunnel stretch (0.55x lateral friction!)
            GameObject puddleStrip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            puddleStrip.name = "WetPuddleStrip";
            puddleStrip.transform.SetParent(root.transform, false);
            puddleStrip.transform.position = new Vector3(-0.35f, 0.015f, 11.4f);
            puddleStrip.transform.localScale = new Vector3(2.8f, 0.02f, 3.2f);
            puddleStrip.GetComponent<Collider>().isTrigger = true;
            puddleStrip.GetComponent<Renderer>().sharedMaterial = puddleMat;
            puddleStrip.AddComponent<WaterPuddle>().Initialize(1.6f, GameConstants.PUDDLE_LATERAL_FRICTION_MULT, 0f);

            // Sparse unevenly spaced flickering fluorescent fixtures (deep pools of darkness between!)
            CreateCagedFluorescent(root.transform, new Vector3(0f, 3.30f, 4.2f), fluorEmMat, darkIronMat, 2.9f, 9.0f, 0.72f, 202, LightShadows.None);
            CreateCagedFluorescent(root.transform, new Vector3(0f, 3.30f, 12.6f), fluorEmMat, darkIronMat, 2.2f, 8.5f, 0.88f, 303, LightShadows.None);

            // ===== WEST SIDE ALCOVE: Loot Shelves + Leaking Pipe Refill Station (x=-6.2..-2.1, z=5.6..9.8) =====
            CreateBox("Floor_Alcove", root.transform, new Vector3(-4.2f, -0.25f, 7.7f), new Vector3(4.4f, 0.5f, 4.6f), floorMat);
            CreateBox("Ceil_Alcove", root.transform, new Vector3(-4.2f, 3.45f, 7.7f), new Vector3(4.6f, 0.5f, 4.8f), wallDarkMat);
            CreateBox("Alcove_WallW", root.transform, new Vector3(-6.25f, 1.65f, 7.7f), new Vector3(0.4f, 3.4f, 4.6f), wallMat);
            CreateBox("Alcove_WallS", root.transform, new Vector3(-4.2f, 1.65f, 5.45f), new Vector3(4.5f, 3.4f, 0.4f), wallMat);
            CreateBox("Alcove_WallN", root.transform, new Vector3(-4.2f, 1.65f, 9.95f), new Vector3(4.5f, 3.4f, 0.4f), wallMat);
            CreateCagedFluorescent(root.transform, new Vector3(-4.4f, 3.12f, 7.7f), fluorEmMat, darkIronMat, 1.9f, 7.0f, 0.92f, 404, LightShadows.None);

            BuildLeakingPipe(root.transform, new Vector3(-5.6f, 0f, 7.7f), pipeMat, puddleMat);

            // Alcove loot shelves
            CreateBox("Shelf_AlcoveS", root.transform, new Vector3(-4.1f, 0.90f, 6.0f), new Vector3(2.2f, 0.08f, 0.55f), steelMat, true);
            SpawnWorldPickup(root.transform, new Vector3(-4.7f, 1.03f, 6.0f), WorldItemKind.WindUpTimer, brassMat, darkIronMat);
            SpawnWorldPickup(root.transform, new Vector3(-4.0f, 1.06f, 6.0f), WorldItemKind.IsotopeVial, greenEmMat, darkIronMat);
            SpawnWorldPickup(root.transform, new Vector3(-3.3f, 1.03f, 6.0f), WorldItemKind.FilmReel, darkIronMat, hazardMat);

            CreateBox("Shelf_AlcoveN", root.transform, new Vector3(-4.1f, 0.90f, 9.4f), new Vector3(2.2f, 0.08f, 0.55f), steelMat, true);
            SpawnWorldPickup(root.transform, new Vector3(-4.5f, 1.04f, 9.4f), WorldItemKind.Canteen, pipeMat, steelMat);
            SpawnWorldPickup(root.transform, new Vector3(-3.6f, 1.15f, 9.4f), WorldItemKind.Co2Extinguisher, redEmMat, darkIronMat);

            // ===== ZONE 5: Tense 90° Bend East + Short S-Curve (z=14.0..19.5, x=-2.0..13.5) =====
            CreateBox("Floor_Bend", root.transform, new Vector3(5.8f, -0.25f, 16.75f), new Vector3(16.0f, 0.5f, 6.0f), floorMat);
            CreateBox("Ceil_Bend", root.transform, new Vector3(5.8f, 3.80f, 16.75f), new Vector3(16.2f, 0.5f, 6.2f), wallDarkMat);
            CreateBox("Bend_WallWest", root.transform, new Vector3(-2.15f, 1.85f, 16.75f), new Vector3(0.4f, 3.7f, 5.8f), wallMat);
            CreateBox("Bend_WallNorthL", root.transform, new Vector3(3.1f, 1.85f, 19.6f), new Vector3(11.0f, 3.7f, 0.4f), wallMat);
            CreateBox("Bend_WallSouth", root.transform, new Vector3(7.8f, 1.85f, 14.0f), new Vector3(12.2f, 3.7f, 0.4f), wallMat);
            CreateBox("Bend_WallEast", root.transform, new Vector3(13.7f, 1.85f, 19.5f), new Vector3(0.4f, 3.7f, 11.4f), wallMat);
            CreateBox("SCurve_WallWest", root.transform, new Vector3(8.4f, 1.85f, 22.3f), new Vector3(0.4f, 3.7f, 5.6f), wallMat);
            CreateBox("Floor_SCurve", root.transform, new Vector3(11.0f, -0.25f, 22.2f), new Vector3(5.6f, 0.5f, 5.8f), floorMat);
            CreateBox("Ceil_SCurve", root.transform, new Vector3(11.0f, 3.80f, 22.2f), new Vector3(5.8f, 0.5f, 6.0f), wallDarkMat);
            CreateBox("ExpansionBump_Bend", root.transform, new Vector3(6.2f, 0.048f, 16.75f), new Vector3(0.36f, 0.096f, 5.0f), hazardMat, true);
            CreateCagedFluorescent(root.transform, new Vector3(6.2f, 3.30f, 16.75f), fluorEmMat, darkIronMat, 2.8f, 11f, 0.55f, 505, LightShadows.None);

            // Lane stripe turning east through bend
            for (float bx = 1.0f; bx <= 10.5f; bx += 2.2f)
            {
                CreateBox($"BendDash_{bx:0}", root.transform, new Vector3(bx, 0.008f, 16.75f), new Vector3(1.1f, 0.008f, 0.13f), hazardMat, false);
            }

            // ===== ZONE 6: Narrow Pinch Doorframe (1.62m clear opening => ~0.26m margin per side on 1.10m dolly!) =====
            CreateBox("PinchBulkhead_L", root.transform, new Vector3(9.345f, 1.80f, 24.8f), new Vector3(1.69f, 3.6f, 0.55f), rustPipeMat, true);
            CreateBox("PinchBulkhead_R", root.transform, new Vector3(12.655f, 1.80f, 24.8f), new Vector3(1.69f, 3.6f, 0.55f), rustPipeMat, true);
            CreateBox("PinchBulkhead_Top", root.transform, new Vector3(11.0f, 3.10f, 24.8f), new Vector3(1.80f, 1.0f, 0.60f), hazardMat, true);

            // ===== ZONE 7: High-Ceilinged Dark Containment Room (x=4..18, z=25..38.5, height 5.8m!) =====
            CreateBox("Floor_Containment", root.transform, new Vector3(11.0f, -0.25f, 31.8f), new Vector3(14.6f, 0.5f, 13.8f), floorMat);
            CreateBox("Ceil_Containment", root.transform, new Vector3(11.0f, 6.05f, 31.8f), new Vector3(15.0f, 0.5f, 14.2f), wallDarkMat);
            CreateBox("Cont_WallW", root.transform, new Vector3(3.8f, 3.0f, 31.8f), new Vector3(0.5f, 6.0f, 13.8f), wallMat);
            CreateBox("Cont_WallE", root.transform, new Vector3(18.2f, 3.0f, 31.8f), new Vector3(0.5f, 6.0f, 13.8f), wallMat);
            CreateBox("Cont_WallN", root.transform, new Vector3(11.0f, 3.0f, 38.6f), new Vector3(14.8f, 6.0f, 0.5f), wallMat);
            // Front walls flanking pinch doorway
            CreateBox("Cont_WallS_L", root.transform, new Vector3(6.2f, 3.0f, 24.8f), new Vector3(4.8f, 6.0f, 0.5f), wallMat);
            CreateBox("Cont_WallS_R", root.transform, new Vector3(15.8f, 3.0f, 24.8f), new Vector3(4.8f, 6.0f, 0.5f), wallMat);
            // Overhead steel crane girder & corner buttresses
            CreateBox("Cont_CraneBeam", root.transform, new Vector3(11.0f, 4.95f, 32.5f), new Vector3(14.2f, 0.45f, 0.52f), darkIronMat, false);
            CreateOverheadLight("Light_ContainmentCore", new Vector3(11.0f, 5.2f, 32.5f), new Color(1.0f, 0.62f, 0.24f), 14.0f, 22f, LightShadows.Soft);

            // Act 2 Bomb Cradle Zone + 2 Coolant Breakers + 3 Stabilizer Rods + 2-Hand Telemetry Core Pedestal
            GameObject cradle = CreateBox("Act2_BombCradleZone", root.transform, new Vector3(11.0f, 0.02f, 32.5f), new Vector3(3.6f, 0.04f, 4.2f), hazardMat);
            cradle.GetComponent<Collider>().isTrigger = true;
            cradle.AddComponent<ContainmentCradleZone>();

            CreateContainmentStation(root.transform, new Vector3(4.4f, 1.2f, 30.5f), ContainmentStationType.CoolantBreaker, "BREAKER A", steelMat, hazardMat);
            CreateContainmentStation(root.transform, new Vector3(4.4f, 1.2f, 33.0f), ContainmentStationType.CoolantBreaker, "BREAKER B", steelMat, hazardMat);
            CreateContainmentStation(root.transform, new Vector3(17.6f, 1.1f, 30.0f), ContainmentStationType.StabilizerRod, "STABILIZER ROD 1", steelMat, pipeMat);
            CreateContainmentStation(root.transform, new Vector3(17.6f, 1.1f, 32.5f), ContainmentStationType.StabilizerRod, "STABILIZER ROD 2", steelMat, pipeMat);
            CreateContainmentStation(root.transform, new Vector3(17.6f, 1.1f, 35.0f), ContainmentStationType.StabilizerRod, "STABILIZER ROD 3", steelMat, pipeMat);

            CreateBox("TelemetryPedestal", root.transform, new Vector3(6.2f, 0.45f, 34.8f), new Vector3(0.85f, 0.90f, 0.85f), darkIronMat, true);
            SpawnWorldPickup(root.transform, new Vector3(6.2f, 1.12f, 34.8f), WorldItemKind.TelemetryCore, hazardMat, darkIronMat);

            return entryDoor;
        }

        private static void CreateCagedFluorescent(
            Transform parent, Vector3 localPos, Material tubeMat, Material cageMat,
            float intensity, float range, float flicker, int seed, LightShadows shadows)
        {
            GameObject root = new GameObject($"FluorescentFixture_{seed}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;

            CreateBox("Housing", root.transform, new Vector3(0f, 0.14f, 0f), new Vector3(1.15f, 0.08f, 0.24f), cageMat, false);
            GameObject tube = CreateBox("Tube", root.transform, Vector3.zero, new Vector3(1.05f, 0.06f, 0.12f), tubeMat, false);
            CreateBox("CageGuard_L", root.transform, new Vector3(0f, -0.02f, -0.11f), new Vector3(1.10f, 0.12f, 0.02f), cageMat, false);
            CreateBox("CageGuard_R", root.transform, new Vector3(0f, -0.02f, +0.11f), new Vector3(1.10f, 0.12f, 0.02f), cageMat, false);

            GameObject lGo = new GameObject("FixtureLight");
            lGo.transform.SetParent(root.transform, false);
            lGo.transform.localPosition = Vector3.down * 0.12f;
            Light l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.70f, 0.92f, 0.80f, 1f);
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows;

            root.AddComponent<FlickeringFixture>().Configure(l, tube.GetComponent<Renderer>(), intensity, flicker, seed, l.color);
        }

        private static void SpawnWorldPickup(Transform parent, Vector3 worldPos, WorldItemKind kind, Material mainMat, Material accMat)
        {
            GameObject root = new GameObject($"Pickup_{kind}");
            root.transform.SetParent(parent, false);
            root.transform.position = worldPos;

            Vector3 scale = kind switch
            {
                WorldItemKind.Canteen => new Vector3(0.18f, 0.24f, 0.12f),
                WorldItemKind.SignalFlare => new Vector3(0.08f, 0.34f, 0.08f),
                WorldItemKind.WindUpTimer => new Vector3(0.16f, 0.18f, 0.10f),
                WorldItemKind.WheelGrease => new Vector3(0.18f, 0.22f, 0.18f),
                WorldItemKind.CoolantPatch => new Vector3(0.22f, 0.18f, 0.06f),
                WorldItemKind.Co2Extinguisher => new Vector3(0.20f, 0.48f, 0.20f),
                WorldItemKind.FilmReel => new Vector3(0.24f, 0.24f, 0.06f),
                WorldItemKind.ClassifiedDossier => new Vector3(0.24f, 0.04f, 0.30f),
                WorldItemKind.IsotopeVial => new Vector3(0.10f, 0.28f, 0.10f),
                WorldItemKind.TelemetryCore => new Vector3(0.42f, 0.34f, 0.38f),
                _ => Vector3.one * 0.22f
            };

            GameObject vis = CreateBox("Mesh", root.transform, Vector3.zero, scale, mainMat, false);
            if (kind == WorldItemKind.IsotopeVial || kind == WorldItemKind.SignalFlare || kind == WorldItemKind.TelemetryCore)
            {
                CreateBox("Accent", vis.transform, new Vector3(0f, 0.32f, 0f), new Vector3(1.1f, 0.25f, 1.1f), accMat, false);
            }

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.size = Vector3.Max(scale * 1.4f, new Vector3(0.26f, 0.26f, 0.26f));

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;

            root.AddComponent<WorldItemPickup>().Configure(kind, 100 + (int)kind);
        }

        private static BlastDoorBulkhead BuildReusableBlastDoor(
            Transform parent, Vector3 pos, string label,
            Material steelMat, Material darkIronMat, Material hazardMat, Material redEmMat,
            bool startOpen, bool isAirlock, bool canReopen)
        {
            GameObject doorRoot = new GameObject($"BlastDoor_{label.Replace(' ', '_')}");
            doorRoot.transform.SetParent(parent, false);
            doorRoot.transform.position = pos;

            GameObject leftLeaf = CreateBox("DoorLeaf_Left", doorRoot.transform, new Vector3(-1.12f, 1.7f, 0f), new Vector3(2.24f, 3.4f, 0.36f), steelMat);
            GameObject rightLeaf = CreateBox("DoorLeaf_Right", doorRoot.transform, new Vector3(1.12f, 1.7f, 0f), new Vector3(2.24f, 3.4f, 0.36f), steelMat);

            GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            beacon.name = "WarningBeacon";
            Object.DestroyImmediate(beacon.GetComponent<Collider>());
            beacon.transform.SetParent(doorRoot.transform, false);
            beacon.transform.localPosition = new Vector3(0f, 3.25f, -0.45f);
            beacon.transform.localScale = Vector3.one * 0.34f;
            Light bLight = beacon.AddComponent<Light>();
            bLight.type = LightType.Point;
            bLight.range = 10f;

            BuildDoorWheelPanel(doorRoot.transform, "DoorWheel_Exterior", new Vector3(-2.65f, 1.25f, -0.50f), darkIronMat, hazardMat, redEmMat);
            BuildDoorWheelPanel(doorRoot.transform, "DoorWheel_Interior", new Vector3(-2.05f, 1.25f, +0.55f), darkIronMat, hazardMat, redEmMat);

            BlastDoorBulkhead door = doorRoot.AddComponent<BlastDoorBulkhead>();
            door.Configure(leftLeaf.transform, rightLeaf.transform, label, 2.2f, canReopen ? 0.85f : 2.0f, startOpen, isAirlock, bLight, beacon.GetComponent<Renderer>(), canReopen, !canReopen);
            return door;
        }

        private static void BuildDoorWheelPanel(Transform doorRoot, string name, Vector3 localPos, Material darkIronMat, Material hazardMat, Material redEmMat)
        {
            GameObject panel = new GameObject(name);
            panel.transform.SetParent(doorRoot, false);
            panel.transform.localPosition = localPos;
            CreateBox("ConsoleBox", panel.transform, Vector3.zero, new Vector3(0.46f, 0.72f, 0.22f), darkIronMat, false);

            GameObject wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = "WheelVisual";
            Object.DestroyImmediate(wheel.GetComponent<Collider>());
            wheel.transform.SetParent(panel.transform, false);
            float faceDir = localPos.z < 0f ? -0.14f : 0.14f;
            float spokeZ = localPos.z < 0f ? -0.185f : 0.185f;
            wheel.transform.localPosition = new Vector3(0f, 0.04f, faceDir);
            wheel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            wheel.transform.localScale = new Vector3(0.48f, 0.045f, 0.48f);
            wheel.GetComponent<Renderer>().sharedMaterial = redEmMat;

            CreateBox("WheelSpoke_H", panel.transform, new Vector3(0f, 0.04f, spokeZ), new Vector3(0.46f, 0.055f, 0.04f), hazardMat, false);
            CreateBox("WheelSpoke_V", panel.transform, new Vector3(0f, 0.04f, spokeZ), new Vector3(0.055f, 0.46f, 0.04f), hazardMat, false);
            CreateBox("WheelHub", panel.transform, new Vector3(0f, 0.04f, spokeZ + (localPos.z < 0f ? -0.02f : 0.02f)), new Vector3(0.12f, 0.12f, 0.05f), darkIronMat, false);

            BoxCollider hit = panel.AddComponent<BoxCollider>();
            hit.isTrigger = true;
            hit.center = new Vector3(0f, 0.04f, faceDir * 0.5f);
            hit.size = new Vector3(0.95f, 1.15f, 0.65f);
        }

        private static void CreateContainmentStation(Transform parent, Vector3 pos, ContainmentStationType type, string label, Material steelMat, Material indicatorMat)
        {
            GameObject go = CreateBox($"Station_{label.Replace(' ', '_')}", parent, pos, new Vector3(0.55f, 0.9f, 0.40f), steelMat);
            go.GetComponent<Collider>().isTrigger = true;
            GameObject indicator = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(indicator.GetComponent<Collider>());
            indicator.transform.SetParent(go.transform, false);
            indicator.transform.localPosition = new Vector3(0f, 0.35f, -0.55f);
            indicator.transform.localScale = new Vector3(0.5f, 0.35f, 0.25f);
            Renderer r = indicator.GetComponent<Renderer>();
            r.sharedMaterial = indicatorMat;
            go.AddComponent<ContainmentStationInteractable>().Configure(type, label, r);
        }

        private static BombDollyController BuildBombDolly(
            Material steelMat, Material warheadMat, Material lampMat, Material handleMat,
            Material brassMat, Material hazardMat, Material darkIronMat, Material redEmMat, Material cyanEmMat)
        {
            BombDollyConfigSO config = GetOrCreateDollyConfig();

            GameObject dollyObj = new GameObject("BombDolly");
            dollyObj.transform.position = new Vector3(0f, 0.10f, 0f);

            Rigidbody rb = dollyObj.AddComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.constraints = RigidbodyConstraints.None;
            rb.mass = config.massKg;
            rb.linearDamping = config.linearAirDamping;
            rb.angularDamping = config.angularAirDamping;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.centerOfMass = config.centerOfMassOffset;

            BombDollyController controller = dollyObj.AddComponent<BombDollyController>();
            controller.SetConfig(config);

            CreateBox("Chassis", dollyObj.transform, new Vector3(0f, 0.34f, 0f),
                new Vector3(GameConstants.DOLLY_WIDTH_M - 0.04f, 0.20f, GameConstants.DOLLY_LENGTH_M - 0.08f), steelMat, true);

            Transform[] wheelVisuals = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                GameObject wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wheel.name = $"WheelVisual_{i}";
                Object.DestroyImmediate(wheel.GetComponent<Collider>());
                wheel.transform.SetParent(dollyObj.transform, false);
                Vector3 mount = config.wheelMountLocalPositions[i];
                wheel.transform.localPosition = mount + Vector3.down * config.suspensionRestLengthM;
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                wheel.transform.localScale = new Vector3(config.wheelRadiusM * 2f, 0.09f, config.wheelRadiusM * 2f);
                wheel.GetComponent<Renderer>().sharedMaterial = steelMat;
                wheelVisuals[i] = wheel.transform;
            }

            GameObject casingPivot = new GameObject("WarheadCradlePivot");
            casingPivot.transform.SetParent(dollyObj.transform, false);
            casingPivot.transform.localPosition = new Vector3(0f, 0.44f, 0f);

            BombAndTruckVisualBuilder.BuildAtomicBombAndPanel(
                dollyObj.transform, casingPivot.transform, controller, null,
                steelMat, warheadMat, brassMat, hazardMat, darkIronMat, redEmMat, lampMat, cyanEmMat);

            DollyHandleAnchor[] handles = new DollyHandleAnchor[4];
            for (int i = 0; i < 4; i++)
            {
                HandleId id = (HandleId)i;
                Vector3 localPos = DollyHandleAnchor.CanonicalLocalPositions[i];
                Vector3 strutCenter = new Vector3(localPos.x * 0.85f, (0.40f + localPos.y) * 0.5f, localPos.z * 0.96f);
                CreateBox($"HandleStrut_{id}", dollyObj.transform, strutCenter, new Vector3(0.065f, localPos.y - 0.36f, 0.065f), steelMat, false);

                GameObject anchorObj = new GameObject($"HandleAnchor_{id}");
                anchorObj.transform.SetParent(dollyObj.transform, false);
                anchorObj.transform.localPosition = localPos;
                DollyHandleAnchor anchor = anchorObj.AddComponent<DollyHandleAnchor>();
                anchor.Configure(controller, id);
                handles[i] = anchor;
            }

            BuildHandleBar(dollyObj.transform, controller, "HandleBar_Front", "FRONT HANDLE BAR",
                new Vector3(0f, 0.92f, 1.08f), new Vector3(1.24f, 0.065f, 0.065f), true, 0.58f, handleMat);
            BuildHandleBar(dollyObj.transform, controller, "HandleBar_Rear", "REAR HANDLE BAR",
                new Vector3(0f, 0.92f, -1.08f), new Vector3(1.24f, 0.065f, 0.065f), false, 0.58f, handleMat);

            controller.SetVisualRefs(handles, wheelVisuals, casingPivot.transform, null, null);
            return controller;
        }

        private static BombDollyConfigSO GetOrCreateDollyConfig()
        {
            BombDollyConfigSO existing = AssetDatabase.LoadAssetAtPath<BombDollyConfigSO>(DollyConfigPath);
            if (existing != null) return existing;
            BombDollyConfigSO cfg = ScriptableObject.CreateInstance<BombDollyConfigSO>();
            AssetDatabase.CreateAsset(cfg, DollyConfigPath);
            return cfg;
        }

        private static void BuildHandleBar(Transform parent, BombDollyController dolly, string objName, string label, Vector3 localPos, Vector3 visualScale, bool isFront, float usableHalfLength, Material barMat)
        {
            GameObject barObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barObj.name = objName;
            barObj.transform.SetParent(parent, false);
            barObj.transform.localPosition = localPos;
            barObj.transform.localScale = visualScale;
            Renderer rend = barObj.GetComponent<Renderer>();
            rend.sharedMaterial = barMat;

            BoxCollider col = barObj.GetComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(1.06f, 5.2f, 5.2f);
            barObj.AddComponent<DollyHandleBar>().Configure(dolly, label, isFront, usableHalfLength, 0.24f, rend);
        }

        private static void BuildLeakingPipe(Transform parent, Vector3 pos, Material pipeMat, Material puddleMat)
        {
            GameObject pipeObj = new GameObject("LeakingPipe_Station");
            pipeObj.transform.SetParent(parent, false);
            pipeObj.transform.position = pos;

            GameObject column = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            column.name = "PipeColumn";
            column.transform.SetParent(pipeObj.transform, false);
            column.transform.localPosition = new Vector3(0f, 1.7f, 0f);
            column.transform.localScale = new Vector3(0.28f, 1.7f, 0.28f);
            column.GetComponent<Renderer>().sharedMaterial = pipeMat;

            GameObject valve = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            valve.name = "PipeRefillNode";
            valve.transform.SetParent(pipeObj.transform, false);
            valve.transform.localPosition = new Vector3(0.32f, 1.2f, 0f);
            valve.transform.localScale = Vector3.one * 0.36f;
            valve.GetComponent<Renderer>().sharedMaterial = puddleMat;
            SphereCollider trigger = valve.GetComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 1.25f;

            GameObject puddle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            puddle.name = "PipePuddle";
            puddle.transform.SetParent(pipeObj.transform, false);
            puddle.transform.localPosition = new Vector3(0.4f, 0.015f, 0f);
            puddle.transform.localScale = new Vector3(2.2f, 0.02f, 2.2f);
            puddle.GetComponent<Collider>().isTrigger = true;
            puddle.GetComponent<Renderer>().sharedMaterial = puddleMat;
            puddle.AddComponent<WaterPuddle>().Initialize(1.1f, GameConstants.PUDDLE_LATERAL_FRICTION_MULT, 0f);

            pipeObj.AddComponent<LeakingPipe>();
        }

        private static GreyboxPlayerController BuildPlayer(BombDollyController dolly, SimulatedHandAnchor simHands, Material steamMat, Material puddleMat)
        {
            GameObject playerObj = new GameObject("Player_Greybox");
            playerObj.tag = "Player";
            playerObj.transform.position = new Vector3(0f, 0.05f, -2.6f);

            CharacterController cc = playerObj.AddComponent<CharacterController>();
            cc.radius = 0.38f;
            cc.height = 1.85f;
            cc.center = new Vector3(0f, 0.925f, 0f);

            KlaxonInputReader reader = playerObj.AddComponent<KlaxonInputReader>();
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (inputAsset != null) reader.SetInputActionAsset(inputAsset);

            PlayerInventory inv = playerObj.AddComponent<PlayerInventory>();
            inv.SetGreyboxMaterials(steamMat, puddleMat);

            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.transform.SetParent(playerObj.transform, false);
            camObj.transform.localPosition = new Vector3(0f, 1.58f, 0f);
            Camera cam = camObj.AddComponent<Camera>();
            cam.nearClipPlane = 0.08f;
            cam.fieldOfView = 82f;
            camObj.AddComponent<AudioListener>();

            GreyboxPlayerArms arms = playerObj.AddComponent<GreyboxPlayerArms>();
            arms.SetCamera(cam);

            GreyboxPlayerController player = playerObj.AddComponent<GreyboxPlayerController>();
            player.SetReferences(dolly, simHands, null, cam, reader, arms, inv);
            return player;
        }

        private static T CreateUiDocument<T>(string name, PanelSettings settings, VisualTreeAsset uxml, int sortOrder) where T : MonoBehaviour
        {
            GameObject go = new GameObject(name);
            UIDocument doc = go.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            doc.visualTreeAsset = uxml;
            doc.sortingOrder = sortOrder;
            return go.AddComponent<T>();
        }

        private static UIDocument CreateDebugDocument(string name, PanelSettings settings, VisualTreeAsset uxml, int sortOrder)
        {
            GameObject go = new GameObject(name);
            UIDocument doc = go.AddComponent<UIDocument>();
            doc.panelSettings = settings;
            doc.visualTreeAsset = uxml;
            doc.sortingOrder = sortOrder;
            return doc;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider = true)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = scale;
            box.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(box.GetComponent<Collider>());
            return box;
        }

        private static GameObject CreateCyl(string name, Transform parent, Vector3 localPos, Vector3 scale, Quaternion rot, Material mat, bool keepCollider)
        {
            GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = name;
            cyl.transform.SetParent(parent, false);
            cyl.transform.localPosition = localPos;
            cyl.transform.localRotation = rot;
            cyl.transform.localScale = scale;
            cyl.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(cyl.GetComponent<Collider>());
            return cyl;
        }

        private static void CreateOverheadLight(string name, Vector3 pos, Color color, float intensity, float range, LightShadows shadows)
        {
            GameObject go = new GameObject(name);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows;
        }

        private static PanelSettings GetOrCreatePanelSettings()
        {
            PanelSettings existing = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (existing != null) return existing;
            PanelSettings ps = ScriptableObject.CreateInstance<PanelSettings>();
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.match = 0.5f;
            AssetDatabase.CreateAsset(ps, PanelSettingsPath);
            return ps;
        }

        private static Material GetOrCreateLitMaterial(string name, Color color, float metallic = 0.0f, float smoothness = 0.25f, bool emissive = false)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * 1.8f);
            }

            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static Material GetOrCreateTransparentMaterial(string name, Color color)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(shader);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetColor("_BaseColor", color);
            mat.renderQueue = 3000;
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Scenes")) AssetDatabase.CreateFolder("Assets/_Project", "Scenes");
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Art/Greybox")) AssetDatabase.CreateFolder("Assets/_Project/Art", "Greybox");
            if (!AssetDatabase.IsValidFolder("Assets/_Project/UI")) AssetDatabase.CreateFolder("Assets/_Project", "UI");
        }

        private static void AddSceneToBuildSettings(string path)
        {
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (EditorBuildSettingsScene s in scenes)
            {
                if (s.path == path) return;
            }

            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
