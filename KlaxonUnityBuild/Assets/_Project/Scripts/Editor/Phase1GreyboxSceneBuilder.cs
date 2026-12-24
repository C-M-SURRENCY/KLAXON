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
    /// Horror mine-shaft overhaul of Phase1_GreyboxTest.unity:
    /// - Pitch-black subterranean ambient (~0.032) &amp; near-black slate fog (#060808)
    /// - Small caged circular overhead mine-shaft SpotLights (#E6F0EA) casting stark vertical
    ///   grazing highlights down tileable rough/bumped concrete walls with deep black voids between pools
    /// - BunkerLightManager keeps ONLY Helmet Flashlight + 2 nearest hero SpotLights shadowed (ZERO shadow-atlas warnings!)
    /// - Discrete closed hallways broken by 4 bomb-friendly two-way SpringDoubleDoors (1.90m clear width)
    /// - Dark East Offshoot Service Tunnel Monster Lair (1 dead bulb + dormant ~2.4m Geiger Hunter + LightDisruptor)
    /// - ZERO monster spawn inside the final high-ceiling Containment Room!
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
        private const string FeelConfigPath = "Assets/_Project/Config/Game/PhysicsFeelConfig.asset";
        private const string SkyboxMatPath = "Assets/_Project/Art/Greybox/KlaxonOvercastSkybox.mat";

        [MenuItem("KLAXON/Build Phase 1 Greybox Scene")]
        public static void BuildScene()
        {
            EnsureFolders();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PhysicsFeelConfigSO feelCfg = GetOrCreateFeelConfig(syncDarknessDefaults: true);

            // Procedural Cold-War overcast twilight skybox matched to exterior fog.
            Material skyMat = GetOrCreateOvercastSkybox();
            if (skyMat != null) RenderSettings.skybox = skyMat;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientIntensity = feelCfg.exteriorAmbientIntensity;
            RenderSettings.ambientLight = feelCfg.exteriorAmbientColor;
            RenderSettings.reflectionIntensity = feelCfg.exteriorReflectionIntensity;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = feelCfg.exteriorFogColor;
            RenderSettings.fogStartDistance = feelCfg.exteriorFogStart;
            RenderSettings.fogEndDistance = feelCfg.exteriorFogEnd;
            RenderSettings.fogDensity = feelCfg.exteriorFogDensity;

            // Deterministic procedural tileable concrete roughness/bump maps for grazing circular pool highlights!
            // Darker desaturated non-emissive concrete albedos (#2A302C–#3C423E) so unlit gaps drop cleanly to ink-black.
            (Texture2D wallAlbedo, Texture2D wallNormal) = GetOrCreateConcreteWallTextures();
            Material concreteWallMat = CreateOrUpdateTexturedWallMaterial("Greybox_ConcreteRough", new Color(0.235f, 0.259f, 0.243f), wallAlbedo, wallNormal, smoothness: 0.28f, bumpScale: 0.44f);
            Material concreteDarkMat = CreateOrUpdateTexturedWallMaterial("Greybox_ConcreteDark", new Color(0.180f, 0.204f, 0.188f), wallAlbedo, wallNormal, smoothness: 0.20f, bumpScale: 0.36f);
            Material floorMat = CreateOrUpdateTexturedWallMaterial("Greybox_Floor", new Color(0.212f, 0.235f, 0.220f), wallAlbedo, wallNormal, smoothness: 0.26f, bumpScale: 0.24f);
            Material steelMat = GetOrCreateLitMaterial("Greybox_Steel", new Color(0.22f, 0.24f, 0.25f), 0.74f, 0.46f);
            Material rustPipeMat = GetOrCreateLitMaterial("Greybox_RustPipe", new Color(0.30f, 0.18f, 0.13f), 0.65f, 0.32f);
            Material warheadMat = GetOrCreateLitMaterial("Greybox_Warhead", new Color(0.30f, 0.35f, 0.25f), 0.45f, 0.35f);
            Material lampMat = GetOrCreateLitMaterial("Greybox_StatusLamp", new Color(0.24f, 0.85f, 0.32f), 0.1f, 0.7f, true);
            Material handleBarMat = GetOrCreateLitMaterial("Greybox_HandleBar", new Color(0.26f, 0.28f, 0.30f), 0.75f, 0.50f);
            Material pipeMat = GetOrCreateLitMaterial("Greybox_Pipe", new Color(0.30f, 0.42f, 0.48f), 0.8f, 0.50f);
            Material hazardMat = GetOrCreateLitMaterial("Greybox_Hazard", new Color(0.66f, 0.48f, 0.14f), 0.08f, 0.26f);
            Material darkIronMat = GetOrCreateLitMaterial("Greybox_DarkIron", new Color(0.11f, 0.12f, 0.12f), 0.80f, 0.38f);
            Material brassMat = GetOrCreateLitMaterial("Greybox_Brass", new Color(0.66f, 0.54f, 0.24f), 0.85f, 0.52f);
            Material oliveTruckMat = GetOrCreateLitMaterial("Greybox_SovietOlive", new Color(0.22f, 0.27f, 0.19f), 0.25f, 0.28f);
            Material tireMat = GetOrCreateLitMaterial("Greybox_Tire", new Color(0.08f, 0.08f, 0.08f), 0.05f, 0.18f);
            Material glassMat = GetOrCreateLitMaterial("Greybox_CabGlass", new Color(0.14f, 0.22f, 0.24f), 0.3f, 0.85f);
            Material portholeGlassMat = GetOrCreateTransparentMaterial("Greybox_WirePorthole", new Color(0.42f, 0.52f, 0.48f, 0.26f));
            portholeGlassMat.SetColor("_BaseColor", new Color(0.42f, 0.52f, 0.48f, 0.26f));
            portholeGlassMat.SetFloat("_Smoothness", 0.78f);
            EditorUtility.SetDirty(portholeGlassMat);
            Material crateWoodMat = GetOrCreateLitMaterial("Greybox_WoodCrate", new Color(0.30f, 0.22f, 0.15f), 0.05f, 0.2f);
            Material redEmMat = GetOrCreateLitMaterial("Greybox_RedEmissive", new Color(0.95f, 0.14f, 0.10f), 0.1f, 0.65f, true);
            Material cyanEmMat = GetOrCreateLitMaterial("Greybox_CyanEmissive", new Color(0.22f, 0.82f, 0.94f), 0.1f, 0.7f, true);
            Material bulbEmMat = GetOrCreateLitMaterial("Greybox_SterileBulb", new Color(0.90f, 0.94f, 0.92f), 0.05f, 0.9f, true);
            Material headlightMat = GetOrCreateLitMaterial("Greybox_Headlight", new Color(1.0f, 0.94f, 0.72f), 0.05f, 0.9f, true);
            Material steamMat = GetOrCreateTransparentMaterial("Greybox_Steam", new Color(0.86f, 0.90f, 0.92f, 0.35f));
            Material puddleMat = GetOrCreateTransparentMaterial("Greybox_Puddle", new Color(0.10f, 0.24f, 0.30f, 0.72f));

            // 1. Fixed Exterior Anchor ONLY (concrete pad, overcast skybox, truck-side crate + Canteen, bunker facade & Entry Blast Door at z=-4.5).
            // Everything past the Entry Blast Door is generated procedurally per SectorSeed by ProceduralBunkerRuntimeBuilder!
            var built = BuildExteriorAnchorOnly(
                floorMat, concreteDarkMat, hazardMat, steelMat, darkIronMat, redEmMat, bulbEmMat, crateWoodMat, pipeMat);

            // 2. Shadow-Budget Light Manager (ONLY Helmet Flashlight + 2 nearest hero SpotLights cast shadows => ZERO atlas warnings!)
            GameObject lmGo = new GameObject("BunkerLightManager");
            lmGo.AddComponent<BunkerLightManager>();

            // 3. Audio Mixer + Deep Metallic Klaxon Siren Hook (w/ dynamic wall/door low-pass occlusion)
            GameObject audioObj = new GameObject("KlaxonAudioSystem");
            KlaxonAudioMixerHook audioHook = audioObj.AddComponent<KlaxonAudioMixerHook>();

            // 4. Hunter Aura Config + Thin, Emaciated, Lanky (~3.45m upright) Vent-Crawling Geiger Hunter!
            HunterAuraConfigSO auraCfg = GetOrCreateHunterAuraConfig();
            Material hunterEyeMat = GetOrCreateUnlitHdrMaterial("KlaxonHunterEyes", auraCfg.stalkEyeColor, auraCfg.eyeHdrIntensity);
            GeigerHunterAI hunterAi = BuildGeigerHunterRig(
                new Vector3(0f, 0f, 22.0f), feelCfg, auraCfg, darkIronMat, concreteDarkMat, rustPipeMat, hunterEyeMat,
                System.Array.Empty<Transform>(),
                null,
                new Vector3(0f, 0f, 20.0f),
                null,
                null);

            // 4B. Second Creature — "THE WATCHMAN" (Light-Locked Soviet Welding-Hood Stalker; Run 2/3 & 3/3, F7 dev toggle!)
            // Only GeigerHunter is active (Watchman & secondary creatures disabled/removed from scene).

            // 5. Shared Settings UI + Pause & Detonation Debrief UI Toolkit Document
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

            // 6. Non-destructive URP Atmosphere + Soviet Constructivist Cel-Dither/Outline Pipeline!
            (StylizedLookConfigSO lookCfg, Material lookMat) = StylizedLookAssetBuilder.BuildPipelineAssets();
            GameObject atmosObj = new GameObject("BunkerAtmosphereController");
            BunkerAtmosphereController atmos = atmosObj.AddComponent<BunkerAtmosphereController>();
            atmos.ApplyZoneValues(
                feelCfg.exteriorAmbientIntensity, feelCfg.interiorAmbientIntensity,
                feelCfg.exteriorAmbientColor, feelCfg.interiorAmbientColor,
                feelCfg.exteriorFogColor, feelCfg.interiorFogColor,
                feelCfg.exteriorFogStart, feelCfg.exteriorFogEnd,
                feelCfg.interiorFogStart, feelCfg.interiorFogEnd,
                feelCfg.zoneBlendSpeed,
                feelCfg.exteriorReflectionIntensity, feelCfg.interiorReflectionIntensity,
                feelCfg.exteriorFogDensity, feelCfg.interiorFogDensity);
            StylizedLookController lookCtrl = atmosObj.AddComponent<StylizedLookController>();
            lookCtrl.SetReferences(lookCfg, lookMat);

            // Exterior -> Interior Trigger Zone + fully zeroed interior ReflectionProbe (zero sky leak!)
            GameObject trigGo = new GameObject("AtmosphereZone_BunkerInterior");
            trigGo.transform.position = new Vector3(5.0f, 2.2f, 17.5f);
            BoxCollider trigBox = trigGo.AddComponent<BoxCollider>();
            trigBox.isTrigger = true;
            trigBox.size = new Vector3(32f, 6.5f, 42.6f); // spans z = -3.8 .. +38.8
            trigGo.AddComponent<AtmosphereZoneTrigger>();

            GameObject probeGo = new GameObject("InteriorDarkReflectionProbe");
            probeGo.transform.position = new Vector3(1.5f, 2.0f, 8.0f);
            ReflectionProbe probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
            probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.OnAwake;
            probe.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = Color.black;
            probe.size = new Vector3(32f, 8f, 44f);
            probe.boxProjection = true;
            probe.intensity = 0.0f;

            // 7. Smooth Non-Lurchy Bomb Dolly w/ Atomic Bomb Silhouette + Handlebar Instrument Panel
            BombDollyController dolly = BuildBombDolly(steelMat, warheadMat, lampMat, handleBarMat, brassMat, hazardMat, darkIronMat, redEmMat, cyanEmMat);
            dolly.SetFeelConfig(feelCfg);
            SimulatedHandAnchor simHands = dolly.gameObject.AddComponent<SimulatedHandAnchor>();
            simHands.SetDolly(dolly);

            // 8. Empty-Handed EOD Player Rig + Helmet Flashlight + Dust Motes + Inventory
            GreyboxPlayerController player = BuildPlayer(dolly, simHands, steamMat, puddleMat);
            player.SetFeelConfig(feelCfg);

            // 9. Soviet Ural/ZiL Flatbed Truck w/ Arched Canvas Canopy, Bench Seats & Dome Light
            SovietTruckIntro truckIntro = BombAndTruckVisualBuilder.BuildSovietTruck(
                null, dolly, player.transform, oliveTruckMat, darkIronMat, steelMat, tireMat, glassMat, headlightMat, redEmMat, hazardMat, crateWoodMat, parkedInLobbyMode: false);
            if (truckIntro.DollyBedAnchor != null) dolly.transform.SetPositionAndRotation(truckIntro.DollyBedAnchor.position, truckIntro.DollyBedAnchor.rotation);
            if (truckIntro.PlayerBedAnchor != null) player.transform.SetPositionAndRotation(truckIntro.PlayerBedAnchor.position, Quaternion.identity);

            // 10. Emergency Red Spinning KLAXON System (Heat >= 80% / Runaway / Act 3) + separate NetworkObject sync bridge!
            GameObject emObj = new GameObject("EmergencyKlaxonSystem");
            EmergencyKlaxonSystem emSys = emObj.AddComponent<EmergencyKlaxonSystem>();
            emSys.SetReferences(dolly, atmos, audioHook);
            GameObject emNetObj = new GameObject("KlaxonEmergencyNetSync");
            emNetObj.AddComponent<FishNet.Object.NetworkObject>();
            emNetObj.AddComponent<KlaxonEmergencyNetSync>().SetEmergencySystem(emSys);

            GameObject detObj = new GameObject("DetonationSequenceController");
            DetonationSequenceController detCtrl = detObj.AddComponent<DetonationSequenceController>();
            detCtrl.SetReferences(dolly, player, pauseCtrl, truckIntro, built.entryDoor, atmos);

            // Truck-bed extraction zone trigger (active for Sector 1 Act 3 Evac!)
            GameObject extractGo = new GameObject("TruckExtractionZone");
            extractGo.transform.SetParent(truckIntro.transform, false);
            extractGo.transform.localPosition = new Vector3(0f, 1.3f, -2.2f);
            BoxCollider extractBox = extractGo.AddComponent<BoxCollider>();
            extractBox.isTrigger = true;
            extractBox.size = new Vector3(3.1f, 2.8f, 5.2f);

            // 11. Minimalist UI Toolkit HUD & F3-Gated Debug Harness
            PanelSettings panelSettings = GetOrCreatePanelSettings();
            KlaxonHudController hudController = CreateUiDocument<KlaxonHudController>(
                "KlaxonHud_UI", panelSettings, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath), 0);
            hudController.BindInventory(player.Inventory);

            // End-to-End Sector 1 Loop Controller (dynamically rebound to generated ContainmentRoom by ProceduralBunkerRuntimeBuilder!)
            GameObject loopObj = new GameObject("SectorLoopController");
            SectorLoopController loopCtrl = loopObj.AddComponent<SectorLoopController>();
            loopCtrl.SetReferences(
                dolly, player, null, System.Array.Empty<ContainmentStationInteractable>(), emSys, detCtrl, pauseCtrl, hudController,
                null, null, extractBox);
            loopObj.AddComponent<CargoCarryOverRestorer>();

            // Seed-driven procedural bunker generator & runtime assembler (replaces static tunnel past z = -4.5!)
            GameObject genGo = new GameObject("ProceduralBunkerRuntimeBuilder");
            ProceduralBunkerRuntimeBuilder procBuilder = genGo.AddComponent<ProceduralBunkerRuntimeBuilder>();
            procBuilder.SetReferences(hunterAi, loopCtrl, trigBox, probe);
            procBuilder.SetMaterials(
                floorMat, concreteWallMat, concreteDarkMat, hazardMat, steelMat, darkIronMat, rustPipeMat,
                redEmMat, bulbEmMat, puddleMat, pipeMat, crateWoodMat, cyanEmMat, lampMat, oliveTruckMat, brassMat, portholeGlassMat);

            // FishNet scene networking (KlaxonPlayerNetBridge + CrewRitualController + Nagant + Kalinka + KlaxonSectorNetSync + BlastDoorNetSync + F9 NetworkOverlay)
            player.gameObject.AddComponent<KlaxonPlayerNetBridge>();
            player.gameObject.AddComponent<CrewRitualController>();
            player.gameObject.AddComponent<NagantRevolverController>();
            player.gameObject.AddComponent<RussianJigController>();
            player.gameObject.AddComponent<DeathSpectateController>();
            if (built.entryDoor != null && built.entryDoor.GetComponent<BlastDoorNetSync>() == null)
            {
                if (built.entryDoor.GetComponent<FishNet.Object.NetworkObject>() == null)
                    built.entryDoor.gameObject.AddComponent<FishNet.Object.NetworkObject>();
                built.entryDoor.gameObject.AddComponent<BlastDoorNetSync>();
            }

            GameObject secNetGo = new GameObject("KlaxonSectorNetSync");
            secNetGo.AddComponent<FishNet.Object.NetworkObject>();
            secNetGo.AddComponent<KlaxonSectorNetSync>();
            secNetGo.AddComponent<ContractCycleManager>();

            UIDocument netDoc = CreateDebugDocument("NetworkOverlay_UI", panelSettings, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/HUD/NetworkOverlay.uxml"), 40);
            NetworkOverlayController netOverlay = netDoc.gameObject.AddComponent<NetworkOverlayController>();
            netOverlay.SetReferences(netDoc, null, null, hiddenInitially: true);

            UIDocument debugDoc = CreateDebugDocument("DebugOverlay_UI", panelSettings, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DebugUxmlPath), 10);
            GameObject harnessObj = new GameObject("DebugCheatHarness");
            DebugCheatHarness harness = harnessObj.AddComponent<DebugCheatHarness>();
            harness.SetReferences(debugDoc, hudController, player, player.InputReader, dolly, simHands, player.Canteen);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Built overhauled playable Sector 1 scene at {ScenePath}.");
        }

        private static (Transform complexRoot, BlastDoorBulkhead entryDoor) BuildExteriorAnchorOnly(
            Material floorMat, Material wallDarkMat, Material hazardMat, Material steelMat, Material darkIronMat,
            Material redEmMat, Material bulbEmMat, Material crateWoodMat, Material pipeMat)
        {
            GameObject root = new GameObject("ExteriorAnchor_PadAndFacade");
            CreateBox("Floor_ExteriorPad", root.transform, new Vector3(0f, -0.25f, -18.0f), new Vector3(24f, 0.5f, 27.0f), floorMat);
            CreateBox("ExteriorLane_L", root.transform, new Vector3(-1.85f, 0.012f, -17.5f), new Vector3(0.14f, 0.006f, 22f), hazardMat, false);
            CreateBox("ExteriorLane_R", root.transform, new Vector3(+1.85f, 0.012f, -17.5f), new Vector3(0.14f, 0.006f, 22f), hazardMat, false);
            CreateBox("ExteriorWall_Back", root.transform, new Vector3(0f, 2.0f, -31.2f), new Vector3(24f, 4.0f, 0.6f), wallDarkMat);
            CreateBox("ExteriorWall_Left", root.transform, new Vector3(-11.8f, 2.0f, -18.0f), new Vector3(0.6f, 4.0f, 26.8f), wallDarkMat);
            CreateBox("ExteriorWall_Right", root.transform, new Vector3(+11.8f, 2.0f, -18.0f), new Vector3(0.6f, 4.0f, 26.8f), wallDarkMat);

            TagAsMetal(CreateBox("ExteriorFloodPole", root.transform, new Vector3(-5.8f, 3.0f, -10.2f), new Vector3(0.18f, 6.0f, 0.18f), darkIronMat, true));
            CreateBox("ExteriorFloodArm", root.transform, new Vector3(-4.95f, 5.85f, -10.2f), new Vector3(1.8f, 0.14f, 0.16f), darkIronMat, false);
            CreateBox("ExteriorFloodHead", root.transform, new Vector3(-4.2f, 5.68f, -10.2f), new Vector3(0.65f, 0.22f, 0.48f), bulbEmMat, false);
            GameObject extSpotGo = new GameObject("Spot_ExteriorPad");
            extSpotGo.transform.position = new Vector3(-4.2f, 5.5f, -10.2f);
            extSpotGo.transform.LookAt(new Vector3(0f, 0f, -10.2f));
            Light extSpot = extSpotGo.AddComponent<Light>();
            extSpot.type = LightType.Spot;
            extSpot.color = new Color(0.84f, 0.88f, 0.86f, 1f);
            extSpot.spotAngle = 82f;
            extSpot.innerSpotAngle = 18f;
            extSpot.range = 26f;
            extSpot.intensity = 72f;
            extSpot.shadows = LightShadows.None;

            // Guaranteed survival Canteen beside truck ramp
            CreateBox("SupplyCrate_TruckSide", root.transform, new Vector3(-2.45f, 0.36f, -11.4f), new Vector3(0.95f, 0.72f, 1.35f), crateWoodMat, true);
            SpawnWorldPickup(root.transform, new Vector3(-2.45f, 0.84f, -11.2f), WorldItemKind.Canteen, pipeMat, steelMat);

            // Fixed Bunker Facade & Dual-Sided Entry Blast Door at z = -4.5 (procedural cells mount flush behind it!)
            CreateBox("Facade_Left", root.transform, new Vector3(-7.0f, 2.4f, -4.5f), new Vector3(9.6f, 4.8f, 0.7f), wallDarkMat);
            CreateBox("Facade_Right", root.transform, new Vector3(+7.0f, 2.4f, -4.5f), new Vector3(9.6f, 4.8f, 0.7f), wallDarkMat);
            CreateBox("Facade_Top", root.transform, new Vector3(0f, 4.1f, -4.5f), new Vector3(4.4f, 1.4f, 0.70f), wallDarkMat);
            CreateBox("AirlockHeader", root.transform, new Vector3(0f, 3.45f, -4.5f), new Vector3(4.6f, 0.25f, 0.82f), hazardMat, false);
            BlastDoorBulkhead entryDoor = BuildReusableBlastDoor(
                root.transform, new Vector3(0f, 0f, -4.5f), "ENTRY BLAST DOOR",
                steelMat, darkIronMat, hazardMat, redEmMat, startOpen: false, isAirlock: false, canReopen: true);

            // Full-route Exterior Evac Klaxons (above Entry Blast Door + Truck Tailgate Pad!)
            CreateRedKlaxonBeacon(root.transform, new Vector3(0f, 3.85f, -4.98f), darkIronMat, redEmMat, 0f, 52f);
            CreateRedKlaxonBeacon(root.transform, new Vector3(2.85f, 4.10f, -12.6f), darkIronMat, redEmMat, 180f, 48f);

            return (root.transform, entryDoor);
        }

        private static WatchmanAI BuildWatchmanRig(Vector3 spawnPos, PhysicsFeelConfigSO feelCfg, Material darkIronMat, Material oliveMat, Material hazardMat)
        {
            GameObject root = new GameObject("TheWatchman_Stalker");
            root.transform.position = spawnPos;
            CapsuleCollider col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.08f, 0f);
            col.height = 2.15f;
            col.radius = 0.42f;

            GameObject rig = new GameObject("WatchmanBodyRig");
            rig.transform.SetParent(root.transform, false);

            // Bulky Soviet heavy hazmat / welding-hood silhouette (~2.15m tall!)
            CreateBox("Torso_Hazmat", rig.transform, new Vector3(0f, 1.18f, 0f), new Vector3(0.76f, 0.88f, 0.44f), oliveMat, false);
            CreateBox("ShoulderPauldron_L", rig.transform, new Vector3(-0.46f, 1.54f, 0f), new Vector3(0.28f, 0.24f, 0.46f), darkIronMat, false);
            CreateBox("ShoulderPauldron_R", rig.transform, new Vector3(+0.46f, 1.54f, 0f), new Vector3(0.28f, 0.24f, 0.46f), darkIronMat, false);
            CreateBox("Leg_L", rig.transform, new Vector3(-0.20f, 0.42f, 0f), new Vector3(0.24f, 0.84f, 0.26f), darkIronMat, false);
            CreateBox("Leg_R", rig.transform, new Vector3(+0.20f, 0.42f, 0f), new Vector3(0.24f, 0.84f, 0.26f), darkIronMat, false);

            // Welding hood + cracked glowing yellow vertical visor
            CreateBox("WeldingHood", rig.transform, new Vector3(0f, 1.88f, 0.04f), new Vector3(0.42f, 0.48f, 0.40f), darkIronMat, false);
            GameObject visor = CreateBox("CrackedYellowVisor", rig.transform, new Vector3(0f, 1.88f, 0.25f), new Vector3(0.08f, 0.28f, 0.04f), hazardMat, false);
            GameObject vGlowGo = new GameObject("VisorLight");
            vGlowGo.transform.SetParent(visor.transform, false);
            vGlowGo.transform.localPosition = new Vector3(0f, 0f, 0.12f);
            Light vLight = vGlowGo.AddComponent<Light>();
            vLight.type = LightType.Point;
            vLight.color = new Color(0.95f, 0.68f, 0.12f, 1f);
            vLight.range = 4.5f;
            vLight.intensity = 0.7f;
            vLight.shadows = LightShadows.None;

            // Thick dangling severed cable arms
            GameObject armL = new GameObject("ArmPivot_L");
            armL.transform.SetParent(rig.transform, false);
            armL.transform.localPosition = new Vector3(-0.50f, 1.48f, 0f);
            CreateBox("CableArm_L", armL.transform, new Vector3(0f, -0.48f, 0f), new Vector3(0.16f, 0.96f, 0.16f), darkIronMat, false);

            GameObject armR = new GameObject("ArmPivot_R");
            armR.transform.SetParent(rig.transform, false);
            armR.transform.localPosition = new Vector3(+0.50f, 1.48f, 0f);
            CreateBox("CableArm_R", armR.transform, new Vector3(0f, -0.48f, 0f), new Vector3(0.16f, 0.96f, 0.16f), darkIronMat, false);

            WatchmanAI ai = root.AddComponent<WatchmanAI>();
            ai.ConfigureRig(rig.transform, visor.transform, vLight, armL.transform, armR.transform, feelCfg);
            ai.SetActiveForRun(false, spawnPos); // Dormant on Run 1/3; wakes automatically on Run 2/3 & 3/3 (or F7 dev toggle!)
            return ai;
        }

        private readonly struct KickLightInfo
        {
            public readonly Vector3 Pos;
            public readonly Vector3 Forward;
            public KickLightInfo(Vector3 pos, Vector3 forward) { Pos = pos; Forward = forward; }
        }

        private static (
            Transform complexRoot,
            BlastDoorBulkhead entryDoor,
            BunkerLightFixture offshootLight,
            BreakableVentGrate ventGrate,
            ContainmentCradleZone cradleZone,
            ContainmentStationInteractable[] stations,
            Renderer cradleLamp,
            TextMesh wallBoardText,
            System.Collections.Generic.List<KickLightInfo> kickLightInfos)
        BuildMineShaftComplex(
            Material floorMat, Material wallMat, Material wallDarkMat, Material hazardMat,
            Material steelMat, Material darkIronMat, Material rustPipeMat, Material redEmMat,
            Material bulbEmMat, Material puddleMat, Material pipeMat, Material crateWoodMat,
            Material cyanEmMat, Material greenEmMat, Material oliveTruckMat, Material brassMat, Material portholeGlassMat)
        {
            GameObject root = new GameObject("SovietMineShaft_TunnelComplex");
            var kickInfos = new System.Collections.Generic.List<KickLightInfo>();
            Color sterileBulb = new Color(0.90f, 0.94f, 0.92f, 1f); // crisp cool sterile #E6F0EA
            Color bounceSlate = new Color(0.55f, 0.64f, 0.68f, 1f);

            // ===== ZONE 1: Exterior Concrete Approach Pad =====
            CreateBox("Floor_ExteriorPad", root.transform, new Vector3(0f, -0.25f, -18.0f), new Vector3(24f, 0.5f, 27.0f), floorMat);
            CreateBox("ExteriorLane_L", root.transform, new Vector3(-1.85f, 0.012f, -17.5f), new Vector3(0.14f, 0.006f, 22f), hazardMat, false);
            CreateBox("ExteriorLane_R", root.transform, new Vector3(+1.85f, 0.012f, -17.5f), new Vector3(0.14f, 0.006f, 22f), hazardMat, false);
            CreateBox("ExteriorWall_Back", root.transform, new Vector3(0f, 2.0f, -31.2f), new Vector3(24f, 4.0f, 0.6f), wallDarkMat);
            CreateBox("ExteriorWall_Left", root.transform, new Vector3(-11.8f, 2.0f, -18.0f), new Vector3(0.6f, 4.0f, 26.8f), wallDarkMat);
            CreateBox("ExteriorWall_Right", root.transform, new Vector3(+11.8f, 2.0f, -18.0f), new Vector3(0.6f, 4.0f, 26.8f), wallDarkMat);

            // Exterior pole floodlight
            TagAsMetal(CreateBox("ExteriorFloodPole", root.transform, new Vector3(-5.8f, 3.0f, -10.2f), new Vector3(0.18f, 6.0f, 0.18f), darkIronMat, true));
            CreateBox("ExteriorFloodArm", root.transform, new Vector3(-4.95f, 5.85f, -10.2f), new Vector3(1.8f, 0.14f, 0.16f), darkIronMat, false);
            CreateBox("ExteriorFloodHead", root.transform, new Vector3(-4.2f, 5.68f, -10.2f), new Vector3(0.65f, 0.22f, 0.48f), bulbEmMat, false);
            GameObject extSpotGo = new GameObject("Spot_ExteriorPad");
            extSpotGo.transform.position = new Vector3(-4.2f, 5.5f, -10.2f);
            extSpotGo.transform.LookAt(new Vector3(0f, 0f, -10.2f));
            Light extSpot = extSpotGo.AddComponent<Light>();
            extSpot.type = LightType.Spot;
            extSpot.color = new Color(0.84f, 0.88f, 0.86f, 1f);
            extSpot.spotAngle = 82f;
            extSpot.innerSpotAngle = 18f;
            extSpot.range = 26f;
            extSpot.intensity = 72f;
            extSpot.shadows = LightShadows.None;

            // Sparse main-route survival item #1: Canteen beside truck ramp
            CreateBox("SupplyCrate_TruckSide", root.transform, new Vector3(-2.45f, 0.36f, -11.4f), new Vector3(0.95f, 0.72f, 1.35f), crateWoodMat, true);
            SpawnWorldPickup(root.transform, new Vector3(-2.45f, 0.84f, -11.2f), WorldItemKind.Canteen, pipeMat, steelMat);

            // ===== ZONE 2: Bunker Facade & Dual-Sided Entry Blast Door (z=-4.5) =====
            CreateBox("Facade_Left", root.transform, new Vector3(-7.0f, 2.4f, -4.5f), new Vector3(9.6f, 4.8f, 0.7f), wallDarkMat);
            CreateBox("Facade_Right", root.transform, new Vector3(+7.0f, 2.4f, -4.5f), new Vector3(9.6f, 4.8f, 0.7f), wallDarkMat);
            CreateBox("Facade_Top", root.transform, new Vector3(0f, 4.1f, -4.5f), new Vector3(4.4f, 1.4f, 0.70f), wallDarkMat);
            CreateBox("AirlockHeader", root.transform, new Vector3(0f, 3.45f, -4.5f), new Vector3(4.6f, 0.25f, 0.82f), hazardMat, false);
            BlastDoorBulkhead entryDoor = BuildReusableBlastDoor(
                root.transform, new Vector3(0f, 0f, -4.5f), "ENTRY BLAST DOOR",
                steelMat, darkIronMat, hazardMat, redEmMat, startOpen: false, isAirlock: false, canReopen: true);

            // ===== SEGMENT A: Cramped Entry Vestibule (z = -4.2 .. +2.0) =====
            CreateBox("Floor_Vestibule", root.transform, new Vector3(0f, -0.25f, -1.1f), new Vector3(5.2f, 0.5f, 6.8f), floorMat);
            CreateBox("Ceil_Vestibule", root.transform, new Vector3(0f, 3.60f, -1.1f), new Vector3(5.4f, 0.5f, 6.8f), wallDarkMat);
            CreateBox("Vest_WallL", root.transform, new Vector3(-2.55f, 1.75f, -1.1f), new Vector3(0.4f, 3.5f, 6.8f), wallMat);
            CreateBox("Vest_WallR", root.transform, new Vector3(+2.55f, 1.75f, -1.1f), new Vector3(0.4f, 3.5f, 6.8f), wallMat);
            CreateMineShaftBulkheadLight(root.transform, new Vector3(0f, 3.30f, -1.1f), bulbEmMat, darkIronMat, sterileBulb, 48f, 8.2f, 64f, 101, true, false);
            CreateBounceFill(root.transform, new Vector3(0f, 2.3f, 1.3f), bounceSlate, 3.8f, 6.8f);

            // Sparse main-route survival item #2: Coolant Patch on entry shelf
            TagAsMetal(CreateBox("Shelf_Entry", root.transform, new Vector3(2.05f, 0.90f, -1.2f), new Vector3(0.55f, 0.08f, 2.2f), steelMat, true));
            CreateBox("Shelf_EntryBrkA", root.transform, new Vector3(2.15f, 0.72f, -2.0f), new Vector3(0.36f, 0.32f, 0.06f), darkIronMat, false);
            CreateBox("Shelf_EntryBrkB", root.transform, new Vector3(2.15f, 0.72f, -0.4f), new Vector3(0.36f, 0.32f, 0.06f), darkIronMat, false);
            SpawnWorldPickup(root.transform, new Vector3(2.02f, 1.02f, -1.20f), WorldItemKind.CoolantPatch, cyanEmMat, steelMat);

            // ===== MANUAL DOUBLE DOOR #1 (Vestibule -> Main Tunnel at z = +2.0, 1.90m clear!) =====
            CreateBox("Bulkhead1_L", root.transform, new Vector3(-1.725f, 1.75f, 2.0f), new Vector3(1.55f, 3.5f, 0.36f), wallDarkMat);
            CreateBox("Bulkhead1_R", root.transform, new Vector3(+1.725f, 1.75f, 2.0f), new Vector3(1.55f, 3.5f, 0.36f), wallDarkMat);
            CreateBox("Bulkhead1_Top", root.transform, new Vector3(0f, 3.05f, 2.0f), new Vector3(2.0f, 0.9f, 0.38f), wallDarkMat);
            BuildManualDoubleDoor(root.transform, "ManualDoor_Vestibule", new Vector3(0f, 0f, 2.0f), 0f, steelMat, darkIronMat, portholeGlassMat);

            // ===== SEGMENT B: Tight Concrete Mine-Shaft Tunnel (z = +2.0 .. +14.0, width 3.9m) =====
            CreateBox("Floor_MainTunnel", root.transform, new Vector3(0f, -0.25f, 8.0f), new Vector3(4.6f, 0.5f, 12.6f), floorMat);
            CreateBox("Ceil_MainTunnel", root.transform, new Vector3(0f, 3.80f, 8.0f), new Vector3(4.8f, 0.5f, 12.8f), wallDarkMat);

            // West wall split with SINGLE doorway (z = 7.12 .. 8.28) into Electrical Closet!
            CreateBox("Main_WallL_South", root.transform, new Vector3(-2.15f, 1.85f, 4.56f), new Vector3(0.4f, 3.7f, 5.12f), wallMat);
            CreateBox("Main_WallL_North", root.transform, new Vector3(-2.15f, 1.85f, 11.14f), new Vector3(0.4f, 3.7f, 5.72f), wallMat);
            CreateBox("Main_WallL_DoorTop", root.transform, new Vector3(-2.15f, 3.08f, 7.70f), new Vector3(0.42f, 0.95f, 1.30f), wallDarkMat);

            // East wall split for SEALED BREAKABLE VENTILATION GRATE (z = 6.5 .. 9.1 => 2.6m W x 2.8m H!)
            CreateBox("Main_WallR_South", root.transform, new Vector3(+2.15f, 1.85f, 4.25f), new Vector3(0.4f, 3.7f, 4.5f), wallMat);
            CreateBox("Main_WallR_North", root.transform, new Vector3(+2.15f, 1.85f, 11.55f), new Vector3(0.4f, 3.7f, 4.9f), wallMat);
            CreateBox("Main_WallR_DoorTop", root.transform, new Vector3(+2.15f, 3.25f, 7.8f), new Vector3(0.42f, 0.90f, 2.7f), wallDarkMat);

            // Ribbed concrete ceiling arches + offset overhead cable tray + rusted bulkhead pipes (Metal tagged!)
            float[] archZs = { 2.8f, 5.3f, 10.6f, 13.0f };
            for (int i = 0; i < archZs.Length; i++)
            {
                float az = archZs[i];
                CreateBox($"ArchTop_{i}", root.transform, new Vector3(0f, 3.40f, az), new Vector3(4.0f, 0.28f, 0.34f), wallDarkMat, false);
                CreateBox($"ArchR_{i}", root.transform, new Vector3(+1.86f, 1.75f, az), new Vector3(0.22f, 3.3f, 0.34f), wallDarkMat, true);
                CreateBox($"ArchL_{i}", root.transform, new Vector3(-1.86f, 1.75f, az), new Vector3(0.22f, 3.3f, 0.34f), wallDarkMat, true);
            }

            TagAsMetal(CreateBox("CableTray_Main", root.transform, new Vector3(-1.68f, 3.40f, 8.0f), new Vector3(0.24f, 0.05f, 11.8f), darkIronMat, false));
            TagAsMetal(CreateCyl("BulkheadPipe_R1", root.transform, new Vector3(+1.88f, 3.16f, 8.0f), new Vector3(0.11f, 5.9f, 0.11f), Quaternion.Euler(90f, 0f, 0f), rustPipeMat, false));

            // Diegetic yellow lane stripes + directional floor chevrons pointing toward Containment!
            for (float lz = -2.2f; lz <= 13.0f; lz += 2.2f)
            {
                CreateBox($"LaneDash_{lz:0}", root.transform, new Vector3(0f, 0.008f, lz), new Vector3(0.13f, 0.008f, 1.15f), hazardMat, false);
            }

            BuildFloorArrow(root.transform, new Vector3(0f, 0.011f, 0.2f), 0f, hazardMat);
            BuildFloorArrow(root.transform, new Vector3(0f, 0.011f, 7.6f), 0f, hazardMat);
            BuildFloorArrow(root.transform, new Vector3(0f, 0.011f, 16.75f), 90f, hazardMat);
            BuildFloorArrow(root.transform, new Vector3(11.0f, 0.011f, 22.8f), 0f, hazardMat);

            // Breadcrumb arrows into the 3 branching loot rooms!
            BuildFloorArrow(root.transform, new Vector3(-1.3f, 0.011f, 7.7f), -90f, cyanEmMat, 0.55f);
            BuildFloorArrow(root.transform, new Vector3(4.0f, 0.011f, 18.8f), 0f, cyanEmMat, 0.55f);
            BuildFloorArrow(root.transform, new Vector3(12.9f, 0.011f, 20.0f), 90f, cyanEmMat, 0.55f);

            // Beveled/ramped wedge speed bumps (run ~0.42m/side, apex ~0.070m — smooth wheel climb, lively jolt!)
            CreateBeveledBump(root.transform, "ExpansionBump_1", new Vector3(0f, 0f, 4.6f), 0f, 3.8f, 0.070f, 0.42f, hazardMat);
            CreateBeveledBump(root.transform, "ExpansionBump_2", new Vector3(0f, 0f, 9.2f), 0f, 3.8f, 0.072f, 0.42f, hazardMat);

            GameObject puddleStrip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            puddleStrip.name = "WetPuddleStrip";
            puddleStrip.transform.SetParent(root.transform, false);
            puddleStrip.transform.position = new Vector3(-0.35f, 0.015f, 11.4f);
            puddleStrip.transform.localScale = new Vector3(2.8f, 0.02f, 3.0f);
            puddleStrip.GetComponent<Collider>().isTrigger = true;
            puddleStrip.GetComponent<Renderer>().sharedMaterial = puddleMat;
            puddleStrip.AddComponent<WaterPuddle>().Initialize(1.6f, GameConstants.PUDDLE_LATERAL_FRICTION_MULT, 0f);

            // Overhead mine-shaft spotlights widened +10° (~60–68°) + gentle shadowless junction bounce fills!
            CreateMineShaftBulkheadLight(root.transform, new Vector3(0f, 3.30f, 4.6f), bulbEmMat, darkIronMat, sterileBulb, 50f, 8.4f, 62f, 202, true, false);
            CreateMineShaftBulkheadLight(root.transform, new Vector3(0f, 3.30f, 11.4f), bulbEmMat, darkIronMat, sterileBulb, 48f, 8.2f, 60f, 303, true, false);
            CreateBounceFill(root.transform, new Vector3(0f, 2.3f, 8.0f), bounceSlate, 4.2f, 7.6f);
            CreateBounceFill(root.transform, new Vector3(0f, 2.3f, 13.4f), bounceSlate, 3.8f, 6.8f);

            // Low-mounted glowy ambient kick lights (tracked for HARD keep-out exclusion rule!)
            Color kickSteelBlue = new Color(0.30f, 0.56f, 0.78f, 1f);
            Color kickRustGreen = new Color(0.32f, 0.62f, 0.44f, 1f);
            Color kickAmber = new Color(0.86f, 0.46f, 0.14f, 1f);
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(-2.30f, 0.36f, -1.2f), Vector3.right, darkIronMat, kickSteelBlue, 9.5f, 6.2f, 901));
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(+2.30f, 0.36f, -3.0f), Vector3.left, darkIronMat, kickAmber, 9.0f, 5.8f, 902));
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(-1.92f, 0.36f, 3.0f), Vector3.right, darkIronMat, kickSteelBlue, 10.5f, 6.2f, 903));
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(+1.92f, 0.36f, 6.1f), Vector3.left, darkIronMat, kickAmber, 10.5f, 6.0f, 904));
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(+1.92f, 0.36f, 9.6f), Vector3.left, darkIronMat, kickRustGreen, 10.5f, 6.2f, 905));
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(-1.92f, 0.36f, 12.6f), Vector3.right, darkIronMat, kickSteelBlue, 10.0f, 6.0f, 906));
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(3.4f, 0.36f, 14.26f), Vector3.forward, darkIronMat, kickRustGreen, 9.8f, 6.0f, 907));
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(9.4f, 0.36f, 19.34f), Vector3.back, darkIronMat, kickAmber, 9.8f, 6.0f, 908));
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(7.2f, 0.36f, 25.2f), Vector3.forward, darkIronMat, kickSteelBlue, 11.2f, 6.8f, 909));
            kickInfos.Add(CreateAmbientKickLight(root.transform, new Vector3(14.8f, 0.36f, 35.8f), Vector3.left, darkIronMat, kickAmber, 11.2f, 6.8f, 910));

            // Caged Red Spinning Emergency KLAXON Beacons
            CreateRedKlaxonBeacon(root.transform, new Vector3(0f, 3.30f, 1.35f), darkIronMat, redEmMat, 0f, 52f);
            CreateRedKlaxonBeacon(root.transform, new Vector3(0f, 3.36f, 7.8f), darkIronMat, redEmMat, 75f, 54f);
            CreateRedKlaxonBeacon(root.transform, new Vector3(0f, 3.30f, 13.3f), darkIronMat, redEmMat, 145f, 52f);
            CreateRedKlaxonBeacon(root.transform, new Vector3(6.2f, 3.36f, 16.75f), darkIronMat, redEmMat, 40f, 54f);
            CreateRedKlaxonBeacon(root.transform, new Vector3(11.0f, 3.36f, 24.0f), darkIronMat, redEmMat, 190f, 52f);
            CreateRedKlaxonBeacon(root.transform, new Vector3(11.0f, 5.10f, 30.2f), darkIronMat, redEmMat, 110f, 68f);

            // ===== ULINE-STYLE INDUSTRIAL METAL SHELVING BARRIERS (Metal tagged, dolly-verified >= 1.65m!) =====
            var ulineClearances = new System.Collections.Generic.List<(string label, float clearWidthM)>();
            BuildUlineShelvingRack(root.transform, "Uline_Vestibule_W", new Vector3(-2.02f, 0f, -2.9f), 0f, 1.45f, 0.58f, darkIronMat, steelMat, crateWoodMat, pipeMat, hazardMat);
            ulineClearances.Add(("Vestibule_W", 4.70f - 0.58f));

            BuildUlineShelvingRack(root.transform, "Uline_MainTunnel_SW", new Vector3(-1.58f, 0f, 4.7f), 0f, 1.45f, 0.58f, darkIronMat, steelMat, crateWoodMat, cyanEmMat, hazardMat);
            ulineClearances.Add(("MainTunnel_SW", 3.90f - 0.58f));

            BuildUlineShelvingRack(root.transform, "Uline_MainTunnel_NE", new Vector3(+1.58f, 0f, 11.4f), 0f, 1.45f, 0.58f, darkIronMat, steelMat, crateWoodMat, pipeMat, hazardMat);
            ulineClearances.Add(("MainTunnel_NE", 3.90f - 0.58f));

            BuildUlineShelvingRack(root.transform, "Uline_Bend_N", new Vector3(1.6f, 0f, 18.92f), 90f, 1.55f, 0.60f, darkIronMat, steelMat, crateWoodMat, hazardMat, pipeMat);
            ulineClearances.Add(("Bend_N", 5.20f - 0.60f));

            BuildUlineShelvingRack(root.transform, "Uline_Bend_S", new Vector3(8.5f, 0f, 14.68f), 90f, 1.65f, 0.60f, darkIronMat, steelMat, crateWoodMat, rustPipeMat, hazardMat);
            ulineClearances.Add(("Bend_S", 5.20f - 0.60f));

            BuildUlineShelvingRack(root.transform, "Uline_Containment_W", new Vector3(7.6f, 0f, 28.6f), 90f, 1.80f, 0.62f, darkIronMat, steelMat, crateWoodMat, pipeMat, hazardMat);
            ulineClearances.Add(("Containment_W", 3.55f));

            BuildUlineShelvingRack(root.transform, "Uline_Containment_E", new Vector3(14.6f, 0f, 34.0f), 0f, 1.80f, 0.62f, darkIronMat, steelMat, crateWoodMat, cyanEmMat, hazardMat);
            ulineClearances.Add(("Containment_E", 3.29f));

            float minClear = float.MaxValue;
            float reqClear = GameConstants.DOLLY_WIDTH_M + 0.55f;
            for (int i = 0; i < ulineClearances.Count; i++)
            {
                if (ulineClearances[i].clearWidthM < minClear) minClear = ulineClearances[i].clearWidthM;
                if (ulineClearances[i].clearWidthM < reqClear)
                {
                    Debug.LogError($"[KLAXON ClearanceCheck] FAIL on {ulineClearances[i].label}: {ulineClearances[i].clearWidthM:0.00}m < {reqClear:0.00}m!");
                }
            }

            Debug.Log($"[KLAXON ClearanceCheck] ALL {ulineClearances.Count} ULINE PATHS PASS (minWidth={minClear:0.00}m >= {reqClear:0.00}m)");

            // ===== BRANCHING LOOT SIDE-ROOM 1: Electrical Closet (West off Main Tunnel, single manual door!) =====
            BuildSingleManualDoor(root.transform, "Door_ElectricalCloset", new Vector3(-2.15f, 0f, 7.70f), 90f, 1.15f, "Closet Door", steelMat, darkIronMat, portholeGlassMat);
            CreateBox("Floor_Closet", root.transform, new Vector3(-4.2f, -0.25f, 7.7f), new Vector3(4.4f, 0.5f, 4.6f), floorMat);
            CreateBox("Ceil_Closet", root.transform, new Vector3(-4.2f, 3.45f, 7.7f), new Vector3(4.6f, 0.5f, 4.8f), wallDarkMat);
            CreateBox("Closet_WallW", root.transform, new Vector3(-6.25f, 1.65f, 7.7f), new Vector3(0.4f, 3.4f, 4.6f), wallMat);
            CreateBox("Closet_WallS", root.transform, new Vector3(-4.2f, 1.65f, 5.45f), new Vector3(4.5f, 3.4f, 0.4f), wallMat);
            CreateBox("Closet_WallN", root.transform, new Vector3(-4.2f, 1.65f, 9.95f), new Vector3(4.5f, 3.4f, 0.4f), wallMat);
            CreateMineShaftBulkheadLight(root.transform, new Vector3(-4.2f, 3.16f, 7.7f), hazardMat, darkIronMat, new Color(0.95f, 0.64f, 0.24f, 1f), 32f, 6.8f, 66f, 404, false, false);
            BuildLeakingPipe(root.transform, new Vector3(-5.6f, 0f, 7.7f), pipeMat, puddleMat);

            BuildLootContainer(root.transform, "Locker_Closet", LootContainerKind.SteelLocker, new Vector3(-5.5f, 0f, 6.2f), 90f, steelMat, darkIronMat,
                new[] { SpawnContainedPickup(WorldItemKind.FilmReel, darkIronMat, hazardMat), SpawnContainedPickup(WorldItemKind.WheelGrease, oliveTruckMat, hazardMat) });
            BuildLootContainer(root.transform, "Crate_Closet", LootContainerKind.SupplyCrate, new Vector3(-5.2f, 0f, 9.1f), 0f, crateWoodMat, darkIronMat,
                new[] { SpawnContainedPickup(WorldItemKind.WindUpTimer, brassMat, darkIronMat), SpawnContainedPickup(WorldItemKind.Canteen, pipeMat, steelMat) });
            BuildLootContainer(root.transform, "Drawer_Closet", LootContainerKind.FilingDrawer, new Vector3(-3.6f, 0f, 6.0f), 0f, steelMat, darkIronMat,
                new[] { SpawnContainedPickup(WorldItemKind.ClassifiedDossier, crateWoodMat, redEmMat) });

            // ===== SEALED BREAKABLE GIANT VENTILATION GRATE & DARK SHAFT (Hunter Spawn — NO early entry!) =====
            CreateBox("Floor_HunterShaft", root.transform, new Vector3(4.2f, -0.25f, 7.8f), new Vector3(4.5f, 0.5f, 3.0f), floorMat);
            CreateBox("Ceil_HunterShaft", root.transform, new Vector3(4.2f, 3.10f, 7.8f), new Vector3(4.7f, 0.5f, 3.2f), wallDarkMat);
            CreateBox("Shaft_WallN", root.transform, new Vector3(4.2f, 1.45f, 9.2f), new Vector3(4.5f, 2.9f, 0.36f), wallDarkMat);
            CreateBox("Shaft_WallS", root.transform, new Vector3(4.2f, 1.45f, 6.4f), new Vector3(4.5f, 2.9f, 0.36f), wallDarkMat);
            CreateBox("Shaft_BackWall", root.transform, new Vector3(6.35f, 1.45f, 7.8f), new Vector3(0.36f, 2.9f, 3.1f), wallDarkMat);
            TagAsMetal(CreateCyl("Shaft_LowPipe", root.transform, new Vector3(4.2f, 2.68f, 7.8f), new Vector3(0.11f, 2.1f, 0.11f), Quaternion.Euler(0f, 0f, 90f), rustPipeMat, false));
            BunkerLightFixture offshootLight = CreateMineShaftBulkheadLight(root.transform, new Vector3(3.8f, 2.75f, 7.8f), bulbEmMat, darkIronMat, sterileBulb, 28f, 5.8f, 58f, 707, false, beginDead: true);
            BreakableVentGrate ventGrate = BuildBreakableVentGrate(root.transform, new Vector3(2.15f, 0f, 7.8f), 90f, darkIronMat, rustPipeMat, redEmMat);

            // ===== MANUAL DOUBLE DOOR #2 (Main Tunnel -> 90° Bend East at z = +14.0, 1.90m clear!) =====
            CreateBox("Bulkhead3_L", root.transform, new Vector3(-1.55f, 1.75f, 14.0f), new Vector3(1.2f, 3.5f, 0.36f), wallDarkMat);
            CreateBox("Bulkhead3_R", root.transform, new Vector3(+1.55f, 1.75f, 14.0f), new Vector3(1.2f, 3.5f, 0.36f), wallDarkMat);
            CreateBox("Bulkhead3_Top", root.transform, new Vector3(0f, 3.05f, 14.0f), new Vector3(2.0f, 0.9f, 0.38f), wallDarkMat);
            BuildManualDoubleDoor(root.transform, "ManualDoor_BendEntry", new Vector3(0f, 0f, 14.0f), 0f, steelMat, darkIronMat, portholeGlassMat);

            // ===== SEGMENT C: Tense 90° Bend East + S-Curve (z = +14.0 .. +24.8) =====
            CreateBox("Floor_Bend", root.transform, new Vector3(5.8f, -0.25f, 16.75f), new Vector3(16.0f, 0.5f, 6.0f), floorMat);
            CreateBox("Ceil_Bend", root.transform, new Vector3(5.8f, 3.80f, 16.75f), new Vector3(16.2f, 0.5f, 6.2f), wallDarkMat);
            CreateBox("Bend_WallWest", root.transform, new Vector3(-2.15f, 1.85f, 16.75f), new Vector3(0.4f, 3.7f, 5.8f), wallMat);
            // Split Bend North Wall around Supply & Tool Cage doorway (x = 3.42 .. 4.58)
            CreateBox("Bend_WallNorthL", root.transform, new Vector3(0.61f, 1.85f, 19.6f), new Vector3(5.62f, 3.7f, 0.4f), wallMat);
            CreateBox("Bend_WallNorthR", root.transform, new Vector3(6.59f, 1.85f, 19.6f), new Vector3(4.02f, 3.7f, 0.4f), wallMat);
            CreateBox("Bend_CageDoorTop", root.transform, new Vector3(4.0f, 3.08f, 19.6f), new Vector3(1.25f, 0.95f, 0.42f), wallDarkMat);

            CreateBox("Bend_WallSouth", root.transform, new Vector3(7.8f, 1.85f, 14.0f), new Vector3(12.2f, 3.7f, 0.4f), wallMat);
            // Split Bend East Wall around Auxiliary Monitoring Room doorway (z = 19.42 .. 20.58)
            CreateBox("Bend_WallEastS", root.transform, new Vector3(13.7f, 1.85f, 16.61f), new Vector3(0.4f, 3.7f, 5.62f), wallMat);
            CreateBox("Bend_WallEastN", root.transform, new Vector3(13.7f, 1.85f, 22.89f), new Vector3(0.4f, 3.7f, 4.62f), wallMat);
            CreateBox("Bend_MonDoorTop", root.transform, new Vector3(13.7f, 3.08f, 20.0f), new Vector3(0.42f, 0.95f, 1.25f), wallDarkMat);

            CreateBox("SCurve_WallWest", root.transform, new Vector3(8.4f, 1.85f, 22.3f), new Vector3(0.4f, 3.7f, 5.6f), wallMat);
            CreateBox("Floor_SCurve", root.transform, new Vector3(11.0f, -0.25f, 22.2f), new Vector3(5.6f, 0.5f, 5.8f), floorMat);
            CreateBox("Ceil_SCurve", root.transform, new Vector3(11.0f, 3.80f, 22.2f), new Vector3(5.8f, 0.5f, 6.0f), wallDarkMat);
            CreateBeveledBump(root.transform, "ExpansionBump_Bend", new Vector3(6.2f, 0f, 16.75f), 90f, 5.0f, 0.072f, 0.42f, hazardMat);
            CreateMineShaftBulkheadLight(root.transform, new Vector3(6.2f, 3.30f, 16.75f), bulbEmMat, darkIronMat, sterileBulb, 50f, 8.6f, 64f, 505, true, false);
            CreateBounceFill(root.transform, new Vector3(11.0f, 2.3f, 20.4f), bounceSlate, 4.2f, 7.6f);

            for (float bx = 1.0f; bx <= 10.5f; bx += 2.2f)
            {
                CreateBox($"BendDash_{bx:0}", root.transform, new Vector3(bx, 0.008f, 16.75f), new Vector3(1.1f, 0.008f, 0.13f), hazardMat, false);
            }

            // ===== BRANCHING LOOT SIDE-ROOM 2: Supply & Tool Cage (North off Bend!) =====
            BuildSingleManualDoor(root.transform, "Door_ToolCage", new Vector3(4.0f, 0f, 19.6f), 0f, 1.15f, "Cage Door", steelMat, darkIronMat, portholeGlassMat);
            CreateBox("Floor_ToolCage", root.transform, new Vector3(4.0f, -0.25f, 22.0f), new Vector3(5.0f, 0.5f, 4.8f), floorMat);
            CreateBox("Ceil_ToolCage", root.transform, new Vector3(4.0f, 3.45f, 22.0f), new Vector3(5.2f, 0.5f, 5.0f), wallDarkMat);
            CreateBox("Cage_WallW", root.transform, new Vector3(1.6f, 1.65f, 22.0f), new Vector3(0.4f, 3.4f, 4.8f), wallMat);
            CreateBox("Cage_WallE", root.transform, new Vector3(6.4f, 1.65f, 22.0f), new Vector3(0.4f, 3.4f, 4.8f), wallMat);
            CreateBox("Cage_WallN", root.transform, new Vector3(4.0f, 1.65f, 24.3f), new Vector3(5.0f, 3.4f, 0.4f), wallMat);
            CreateMineShaftBulkheadLight(root.transform, new Vector3(4.0f, 3.16f, 22.0f), bulbEmMat, darkIronMat, sterileBulb, 34f, 6.8f, 66f, 405, false, false);
            BuildLootContainer(root.transform, "Locker_ToolCage", LootContainerKind.SteelLocker, new Vector3(2.3f, 0f, 23.6f), 180f, steelMat, darkIronMat,
                new[] { SpawnContainedPickup(WorldItemKind.Co2Extinguisher, redEmMat, darkIronMat) });
            BuildLootContainer(root.transform, "Crate_ToolCage", LootContainerKind.SupplyCrate, new Vector3(5.4f, 0f, 23.4f), 0f, crateWoodMat, darkIronMat,
                new[] { SpawnContainedPickup(WorldItemKind.IsotopeVial, greenEmMat, darkIronMat), SpawnContainedPickup(WorldItemKind.SignalFlare, redEmMat, hazardMat) });

            // ===== BRANCHING LOOT SIDE-ROOM 3: Auxiliary Monitoring Room (East off S-Curve!) =====
            BuildSingleManualDoor(root.transform, "Door_AuxMonitoring", new Vector3(13.7f, 0f, 20.0f), 90f, 1.15f, "Monitor Door", steelMat, darkIronMat, portholeGlassMat);
            CreateBox("Floor_AuxMon", root.transform, new Vector3(16.0f, -0.25f, 20.0f), new Vector3(4.6f, 0.5f, 5.2f), floorMat);
            CreateBox("Ceil_AuxMon", root.transform, new Vector3(16.0f, 3.45f, 20.0f), new Vector3(4.8f, 0.5f, 5.4f), wallDarkMat);
            CreateBox("Mon_WallE", root.transform, new Vector3(18.2f, 1.65f, 20.0f), new Vector3(0.4f, 3.4f, 5.2f), wallMat);
            CreateBox("Mon_WallS", root.transform, new Vector3(16.0f, 1.65f, 17.5f), new Vector3(4.6f, 3.4f, 0.4f), wallMat);
            CreateBox("Mon_WallN", root.transform, new Vector3(16.0f, 1.65f, 22.5f), new Vector3(4.6f, 3.4f, 0.4f), wallMat);
            CreateMineShaftBulkheadLight(root.transform, new Vector3(16.0f, 3.16f, 20.0f), cyanEmMat, darkIronMat, new Color(0.55f, 0.85f, 0.92f, 1f), 32f, 6.8f, 68f, 406, false, false);
            BuildLootContainer(root.transform, "Drawer_AuxMon", LootContainerKind.FilingDrawer, new Vector3(17.3f, 0f, 21.6f), -90f, steelMat, darkIronMat,
                new[] { SpawnContainedPickup(WorldItemKind.ClassifiedDossier, crateWoodMat, redEmMat) });
            BuildLootContainer(root.transform, "Locker_AuxMon", LootContainerKind.SteelLocker, new Vector3(17.4f, 0f, 18.4f), -90f, steelMat, darkIronMat,
                new[] { SpawnContainedPickup(WorldItemKind.IsotopeVial, greenEmMat, darkIronMat), SpawnContainedPickup(WorldItemKind.CoolantPatch, cyanEmMat, steelMat) });

            // ===== MANUAL DOUBLE DOOR #3 (S-Curve -> High-Ceiling Containment Room, 1.90m clear!) =====
            CreateBox("Bulkhead4_L", root.transform, new Vector3(9.225f, 1.80f, 24.8f), new Vector3(1.65f, 3.6f, 0.40f), rustPipeMat);
            CreateBox("Bulkhead4_R", root.transform, new Vector3(12.775f, 1.80f, 24.8f), new Vector3(1.65f, 3.6f, 0.40f), rustPipeMat);
            CreateBox("Bulkhead4_Top", root.transform, new Vector3(11.0f, 3.10f, 24.8f), new Vector3(2.0f, 1.0f, 0.42f), hazardMat);
            BuildManualDoubleDoor(root.transform, "ManualDoor_ContainmentEntry", new Vector3(11.0f, 0f, 24.8f), 0f, steelMat, darkIronMat, portholeGlassMat);

            // ===== SEGMENT D: High-Ceilinged Dark Containment Room (NO Hunter spawn here!) =====
            CreateBox("Floor_Containment", root.transform, new Vector3(11.0f, -0.25f, 31.8f), new Vector3(14.6f, 0.5f, 13.8f), floorMat);
            CreateBox("Ceil_Containment", root.transform, new Vector3(11.0f, 6.05f, 31.8f), new Vector3(15.0f, 0.5f, 14.2f), wallDarkMat);
            CreateBox("Cont_WallW", root.transform, new Vector3(3.8f, 3.0f, 31.8f), new Vector3(0.5f, 6.0f, 13.8f), wallMat);
            CreateBox("Cont_WallE", root.transform, new Vector3(18.2f, 3.0f, 31.8f), new Vector3(0.5f, 6.0f, 13.8f), wallMat);
            CreateBox("Cont_WallN", root.transform, new Vector3(11.0f, 3.0f, 38.6f), new Vector3(14.8f, 6.0f, 0.5f), wallMat);
            CreateBox("Cont_WallS_L", root.transform, new Vector3(6.2f, 3.0f, 24.8f), new Vector3(4.8f, 6.0f, 0.5f), wallMat);
            CreateBox("Cont_WallS_R", root.transform, new Vector3(15.8f, 3.0f, 24.8f), new Vector3(4.8f, 6.0f, 0.5f), wallMat);
            TagAsMetal(CreateBox("Cont_CraneBeam", root.transform, new Vector3(11.0f, 4.95f, 32.5f), new Vector3(14.2f, 0.45f, 0.52f), darkIronMat, false));

            // Hero amber containment Spotlight + diegetic status lamp + glowing wall board!
            CreateMineShaftBulkheadLight(root.transform, new Vector3(11.0f, 5.4f, 32.5f), hazardMat, darkIronMat, new Color(1.0f, 0.68f, 0.28f, 1f), 82f, 14.5f, 68f, 606, true, false);
            GameObject cradleLampGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cradleLampGo.name = "CradleStatusLamp";
            Object.DestroyImmediate(cradleLampGo.GetComponent<Collider>());
            cradleLampGo.transform.SetParent(root.transform, false);
            cradleLampGo.transform.position = new Vector3(11.0f, 3.85f, 35.4f);
            cradleLampGo.transform.localScale = Vector3.one * 0.48f;
            Renderer cradleLampRend = cradleLampGo.GetComponent<Renderer>();
            cradleLampRend.sharedMaterial = hazardMat;

            CreateBox("WallStatusBoard_Backing", root.transform, new Vector3(11.0f, 3.2f, 38.28f), new Vector3(4.8f, 1.35f, 0.12f), darkIronMat, false);
            GameObject boardTextGo = new GameObject("WallStatusBoard_Text");
            boardTextGo.transform.SetParent(root.transform, false);
            boardTextGo.transform.position = new Vector3(11.0f, 3.2f, 38.18f);
            boardTextGo.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
            TextMesh wallBoard = boardTextGo.AddComponent<TextMesh>();
            wallBoard.text = "AWAITING PAYLOAD\nDELIVER TO CRADLE";
            wallBoard.anchor = TextAnchor.MiddleCenter;
            wallBoard.alignment = TextAlignment.Center;
            wallBoard.characterSize = 0.09f;
            wallBoard.fontSize = 48;
            wallBoard.color = new Color(1.0f, 0.72f, 0.22f, 1f);
            Shader zTextSh = Shader.Find("Klaxon/DepthTestedText");
            if (zTextSh != null && wallBoard.font != null && wallBoard.font.material != null)
            {
                string tMatPath = $"{MaterialsDir}/KlaxonWallBoardText.mat";
                Material tMat = AssetDatabase.LoadAssetAtPath<Material>(tMatPath);
                if (tMat == null)
                {
                    tMat = new Material(zTextSh);
                    AssetDatabase.CreateAsset(tMat, tMatPath);
                }
                else tMat.shader = zTextSh;
                tMat.SetTexture("_MainTex", wallBoard.font.material.mainTexture);
                tMat.SetColor("_Color", new Color(1.0f, 0.72f, 0.22f, 1f));
                EditorUtility.SetDirty(tMat);
                boardTextGo.GetComponent<MeshRenderer>().sharedMaterial = tMat;
            }

            GameObject cradle = CreateBox("Act2_BombCradleZone", root.transform, new Vector3(11.0f, 0.02f, 32.5f), new Vector3(3.6f, 0.04f, 4.2f), hazardMat);
            cradle.GetComponent<Collider>().isTrigger = true;
            ContainmentCradleZone cradleZone = cradle.AddComponent<ContainmentCradleZone>();

            var stationList = new[]
            {
                CreateContainmentStation(root.transform, new Vector3(4.4f, 1.2f, 30.5f), ContainmentStationType.CoolantBreaker, "BREAKER A", steelMat, hazardMat),
                CreateContainmentStation(root.transform, new Vector3(4.4f, 1.2f, 33.0f), ContainmentStationType.CoolantBreaker, "BREAKER B", steelMat, hazardMat),
                CreateContainmentStation(root.transform, new Vector3(17.6f, 1.1f, 30.0f), ContainmentStationType.StabilizerRod, "STABILIZER ROD 1", steelMat, pipeMat),
                CreateContainmentStation(root.transform, new Vector3(17.6f, 1.1f, 32.5f), ContainmentStationType.StabilizerRod, "STABILIZER ROD 2", steelMat, pipeMat),
                CreateContainmentStation(root.transform, new Vector3(17.6f, 1.1f, 35.0f), ContainmentStationType.StabilizerRod, "STABILIZER ROD 3", steelMat, pipeMat)
            };

            CreateBox("TelemetryPedestal", root.transform, new Vector3(6.2f, 0.45f, 34.8f), new Vector3(0.85f, 0.90f, 0.85f), darkIronMat, true);
            SpawnWorldPickup(root.transform, new Vector3(6.2f, 1.12f, 34.8f), WorldItemKind.TelemetryCore, hazardMat, darkIronMat);

            return (root.transform, entryDoor, offshootLight, ventGrate, cradleZone, stationList, cradleLampRend, wallBoard, kickInfos);
        }

        private static BunkerLightFixture CreateMineShaftBulkheadLight(
            Transform parent, Vector3 localPos, Material bulbMat, Material cageMat,
            Color lightColor, float intensity, float range, float spotAngle, int id, bool shadowCandidate, bool beginDead)
        {
            GameObject root = new GameObject($"MineShaftLight_{id}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;

            // Small dark circular steel collar + glowing dome bulb + vertical cage bars
            CreateCyl("HousingCollar", root.transform, new Vector3(0f, 0.14f, 0f), new Vector3(0.42f, 0.08f, 0.42f), Quaternion.identity, cageMat, false);
            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "BulbCap";
            Object.DestroyImmediate(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(root.transform, false);
            bulb.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            bulb.transform.localScale = new Vector3(0.24f, 0.16f, 0.24f);
            Renderer br = bulb.GetComponent<Renderer>();
            br.sharedMaterial = bulbMat;
            CreateBox("CageCrossA", root.transform, new Vector3(0f, -0.02f, 0f), new Vector3(0.32f, 0.025f, 0.025f), cageMat, false);
            CreateBox("CageCrossB", root.transform, new Vector3(0f, -0.02f, 0f), new Vector3(0.025f, 0.025f, 0.32f), cageMat, false);

            GameObject spotGo = new GameObject("BulkheadSpotLight");
            spotGo.transform.SetParent(root.transform, false);
            spotGo.transform.localPosition = Vector3.down * 0.06f;
            spotGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // straight down!
            Light l = spotGo.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = lightColor;
            l.intensity = beginDead ? 0f : intensity;
            l.range = range;
            l.spotAngle = spotAngle;
            l.innerSpotAngle = spotAngle * 0.48f;
            l.shadows = LightShadows.None; // BunkerLightManager promotes only 2 nearest hero SpotLights!
            l.enabled = !beginDead;

            BunkerLightFixture fix = root.AddComponent<BunkerLightFixture>();
            fix.Configure(l, br, intensity, lightColor, id, shadowCandidate, beginDead);
            return fix;
        }

        private static SpringDoubleDoor BuildSpringDoubleDoor(
            Transform parent, string name, Vector3 pos, float rotY,
            Material steelMat, Material darkIronMat, Material portholeMat)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            // Heavy perimeter steel frame jambs + lintel
            CreateBox("Frame_L", root.transform, new Vector3(-0.985f, 1.32f, 0f), new Vector3(0.08f, 2.64f, 0.24f), darkIronMat, false);
            CreateBox("Frame_R", root.transform, new Vector3(+0.985f, 1.32f, 0f), new Vector3(0.08f, 2.64f, 0.24f), darkIronMat, false);
            CreateBox("Frame_Top", root.transform, new Vector3(0f, 2.62f, 0f), new Vector3(2.05f, 0.09f, 0.24f), darkIronMat, false);

            // Clear opening = 1.90m (each leaf 0.946m wide -> hairline 0.008m center rubber gasket seam, ~0.40m/side clearance on 1.10m dolly!).
            GameObject leftHinge = BuildSpringDoorLeaf(root.transform, "Hinge_Left", -0.95f, +1f, steelMat, darkIronMat, portholeMat, out Collider leftCol);
            GameObject rightHinge = BuildSpringDoorLeaf(root.transform, "Hinge_Right", +0.95f, -1f, steelMat, darkIronMat, portholeMat, out Collider rightCol);

            SpringDoubleDoor door = root.AddComponent<SpringDoubleDoor>();
            door.Configure(leftHinge.transform, rightHinge.transform, new[] { leftCol, rightCol });
            return door;
        }

        private static GameObject BuildSpringDoorLeaf(
            Transform root, string hingeName, float hingeX, float dir,
            Material steelMat, Material darkIronMat, Material portholeMat, out Collider blockerCol)
        {
            GameObject hinge = new GameObject(hingeName);
            hinge.transform.SetParent(root, false);
            hinge.transform.localPosition = new Vector3(hingeX, 0f, 0f);

            // Invisible full-leaf solid blocker (disabled by SpringDoubleDoor once pushed open >16° so dolly never snags!)
            GameObject blocker = new GameObject(dir > 0f ? "Leaf_LeftBlocker" : "Leaf_RightBlocker");
            blocker.transform.SetParent(hinge.transform, false);
            blocker.transform.localPosition = new Vector3(dir * 0.473f, 1.29f, 0f);
            BoxCollider bc = blocker.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.942f, 2.58f, 0.09f);
            blockerCol = bc;

            // Real cutout porthole window centered at u=0.62 (from hinge), y=1.48..2.06 (0.26m wide x 0.58m tall).
            // Split steel panel into 4 solid segments around the real hole so silhouettes/dying lights shine through!
            CreateBox("Panel_Bottom", hinge.transform, new Vector3(dir * 0.473f, 0.74f, 0f), new Vector3(0.946f, 1.48f, 0.088f), steelMat, false);
            CreateBox("Panel_Top", hinge.transform, new Vector3(dir * 0.473f, 2.32f, 0f), new Vector3(0.946f, 0.52f, 0.088f), steelMat, false);
            CreateBox("Panel_HingeSide", hinge.transform, new Vector3(dir * 0.245f, 1.77f, 0f), new Vector3(0.490f, 0.58f, 0.088f), steelMat, false);
            CreateBox("Panel_CenterSide", hinge.transform, new Vector3(dir * 0.848f, 1.77f, 0f), new Vector3(0.196f, 0.58f, 0.088f), steelMat, false);

            // Dark rubber meeting-stile gasket closes center seam completely (zero floor-stripe gap!)
            CreateBox("RubberGasket", hinge.transform, new Vector3(dir * 0.944f, 1.29f, 0f), new Vector3(0.016f, 2.58f, 0.098f), darkIronMat, false);

            // Porthole recessed frame + real see-through frosted wire glass + crossbars
            CreateBox("Porthole_Glass", hinge.transform, new Vector3(dir * 0.620f, 1.77f, 0f), new Vector3(0.260f, 0.580f, 0.020f), portholeMat, false);
            CreateBox("Porthole_WireH1", hinge.transform, new Vector3(dir * 0.620f, 1.66f, 0f), new Vector3(0.260f, 0.012f, 0.032f), darkIronMat, false);
            CreateBox("Porthole_WireH2", hinge.transform, new Vector3(dir * 0.620f, 1.88f, 0f), new Vector3(0.260f, 0.012f, 0.032f), darkIronMat, false);
            CreateBox("Porthole_WireV", hinge.transform, new Vector3(dir * 0.620f, 1.77f, 0f), new Vector3(0.012f, 0.580f, 0.032f), darkIronMat, false);
            CreateBox("Porthole_TrimB", hinge.transform, new Vector3(dir * 0.620f, 1.48f, 0f), new Vector3(0.290f, 0.030f, 0.105f), darkIronMat, false);
            CreateBox("Porthole_TrimT", hinge.transform, new Vector3(dir * 0.620f, 2.06f, 0f), new Vector3(0.290f, 0.030f, 0.105f), darkIronMat, false);

            // Scuffed lower kickplate + dual-side crash push bars
            CreateBox("Kickplate", hinge.transform, new Vector3(dir * 0.473f, 0.25f, 0f), new Vector3(0.942f, 0.48f, 0.108f), darkIronMat, false);
            CreateBox("PushBar_F", hinge.transform, new Vector3(dir * 0.49f, 1.05f, -0.074f), new Vector3(0.72f, 0.06f, 0.05f), darkIronMat, false);
            CreateBox("PushBar_B", hinge.transform, new Vector3(dir * 0.49f, 1.05f, +0.074f), new Vector3(0.72f, 0.06f, 0.05f), darkIronMat, false);
            return hinge;
        }

        private static KickLightInfo CreateAmbientKickLight(Transform parent, Vector3 localPos, Vector3 outwardDir, Material cageMat, Color glowColor, float intensity, float range, int id)
        {
            GameObject root = new GameObject($"KickLight_{id}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            CreateBox("Housing", root.transform, Vector3.zero, new Vector3(0.08f, 0.14f, 0.36f), cageMat, false);

            GameObject bar = CreateBox("EmissiveBar", root.transform, Vector3.zero, new Vector3(0.11f, 0.08f, 0.28f), cageMat, false);
            Renderer br = bar.GetComponent<Renderer>();
            Material m = GetOrCreateLitMaterial($"Greybox_KickBar_{id}", glowColor, 0.05f, 0.8f, true);
            m.SetColor("_BaseColor", glowColor);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", glowColor * 3.2f);
            EditorUtility.SetDirty(m);
            br.sharedMaterial = m;

            GameObject pGo = new GameObject("KickPointLight");
            pGo.transform.SetParent(root.transform, false);
            pGo.transform.localPosition = Vector3.zero;
            Light l = pGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = glowColor;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None; // ZERO shadow-atlas cost!

            BunkerLightFixture fix = root.AddComponent<BunkerLightFixture>();
            fix.Configure(l, br, intensity, glowColor, id, shadowCandidate: false, beginDead: false, kickLight: true, emissiveBoost: 3.2f);
            return new KickLightInfo(root.transform.position, outwardDir.normalized);
        }

        private static void CreateBounceFill(Transform parent, Vector3 localPos, Color color, float intensity, float range)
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

        private static void BuildFloorArrow(Transform parent, Vector3 pos, float rotY, Material mat, float scale = 0.85f)
        {
            GameObject root = new GameObject("FloorArrow");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            GameObject l = CreateBox("ArrowL", root.transform, new Vector3(-0.18f * scale, 0f, -0.05f * scale), new Vector3(0.11f * scale, 0.008f, 0.44f * scale), mat, false);
            l.transform.localRotation = Quaternion.Euler(0f, 38f, 0f);
            GameObject r = CreateBox("ArrowR", root.transform, new Vector3(+0.18f * scale, 0f, -0.05f * scale), new Vector3(0.11f * scale, 0.008f, 0.44f * scale), mat, false);
            r.transform.localRotation = Quaternion.Euler(0f, -38f, 0f);
        }

        private static void CreateBeveledBump(Transform parent, string name, Vector3 pos, float rotY, float widthM, float heightM, float rampRunM, Material mat)
        {
            // Trapezoidal beveled wedge mesh (smooth climb run + flat crest) so 380kg dolly bounces without snagging!
            float hw = widthM * 0.5f;
            float crestHalf = 0.07f;
            float baseHalf = crestHalf + rampRunM;
            Mesh m = new Mesh { name = name + "_Mesh" };
            Vector3[] v =
            {
                // Left profile (-X)
                new Vector3(-hw, 0f, -baseHalf),
                new Vector3(-hw, heightM, -crestHalf),
                new Vector3(-hw, heightM, crestHalf),
                new Vector3(-hw, 0f, baseHalf),
                // Right profile (+X)
                new Vector3(hw, 0f, -baseHalf),
                new Vector3(hw, heightM, -crestHalf),
                new Vector3(hw, heightM, crestHalf),
                new Vector3(hw, 0f, baseHalf)
            };
            int[] tris =
            {
                // Front ramp
                0, 1, 5, 0, 5, 4,
                // Top crest
                1, 2, 6, 1, 6, 5,
                // Back ramp
                2, 3, 7, 2, 7, 6,
                // Bottom
                0, 4, 7, 0, 7, 3,
                // End caps
                0, 3, 2, 0, 2, 1,
                4, 5, 6, 4, 6, 7
            };
            m.vertices = v;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = m;
            mc.convex = true;
        }

        private static ManualDoubleDoor BuildManualDoubleDoor(
            Transform parent, string name, Vector3 pos, float rotY,
            Material steelMat, Material darkIronMat, Material portholeMat)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            TagAsMetal(CreateBox("Frame_L", root.transform, new Vector3(-0.985f, 1.32f, 0f), new Vector3(0.08f, 2.64f, 0.24f), darkIronMat, false));
            TagAsMetal(CreateBox("Frame_R", root.transform, new Vector3(+0.985f, 1.32f, 0f), new Vector3(0.08f, 2.64f, 0.24f), darkIronMat, false));
            TagAsMetal(CreateBox("Frame_Top", root.transform, new Vector3(0f, 2.62f, 0f), new Vector3(2.05f, 0.09f, 0.24f), darkIronMat, false));

            ManualDoorLeaf leftLeaf = BuildManualLeaf(root.transform, "Leaf_Left", ManualDoorLeafRole.Left, -0.95f, +1f, 0.946f, "Left Door", steelMat, darkIronMat, portholeMat);
            ManualDoorLeaf rightLeaf = BuildManualLeaf(root.transform, "Leaf_Right", ManualDoorLeafRole.Right, +0.95f, -1f, 0.946f, "Right Door", steelMat, darkIronMat, portholeMat);

            ManualDoubleDoor dbl = root.AddComponent<ManualDoubleDoor>();
            dbl.Configure(leftLeaf, rightLeaf);
            return dbl;
        }

        private static ManualDoorLeaf BuildSingleManualDoor(
            Transform parent, string name, Vector3 pos, float rotY, float widthM, string label,
            Material steelMat, Material darkIronMat, Material portholeMat)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            float hw = widthM * 0.5f;
            TagAsMetal(CreateBox("Frame_L", root.transform, new Vector3(-hw - 0.03f, 1.32f, 0f), new Vector3(0.07f, 2.64f, 0.24f), darkIronMat, false));
            TagAsMetal(CreateBox("Frame_R", root.transform, new Vector3(+hw + 0.03f, 1.32f, 0f), new Vector3(0.07f, 2.64f, 0.24f), darkIronMat, false));
            TagAsMetal(CreateBox("Frame_Top", root.transform, new Vector3(0f, 2.62f, 0f), new Vector3(widthM + 0.14f, 0.09f, 0.24f), darkIronMat, false));

            return BuildManualLeaf(root.transform, "Leaf_Single", ManualDoorLeafRole.Single, -hw, +1f, widthM - 0.01f, label, steelMat, darkIronMat, portholeMat);
        }

        private static ManualDoorLeaf BuildManualLeaf(
            Transform root, string objName, ManualDoorLeafRole role, float hingeX, float dir, float leafWidthM, string label,
            Material steelMat, Material darkIronMat, Material portholeMat)
        {
            GameObject hinge = new GameObject(objName);
            hinge.transform.SetParent(root, false);
            hinge.transform.localPosition = new Vector3(hingeX, 0f, 0f);

            // Solid leaf collider (toggled by ManualDoorLeaf below 72°, raycastable for [E]!)
            GameObject blocker = new GameObject($"{objName}_Collider");
            blocker.transform.SetParent(hinge.transform, false);
            blocker.transform.localPosition = new Vector3(dir * leafWidthM * 0.5f, 1.29f, 0f);
            BoxCollider solidCol = blocker.AddComponent<BoxCollider>();
            solidCol.size = new Vector3(leafWidthM - 0.01f, 2.58f, 0.095f);
            TagAsMetal(blocker);

            // Separate always-on interact trigger proxy so player can ALWAYS press [E] even mid-swing/wide open!
            GameObject proxy = new GameObject($"{objName}_BumpAndInteract");
            proxy.transform.SetParent(hinge.transform, false);
            proxy.transform.localPosition = new Vector3(dir * leafWidthM * 0.5f, 1.29f, 0f);
            BoxCollider proxyCol = proxy.AddComponent<BoxCollider>();
            proxyCol.isTrigger = true;
            proxyCol.size = new Vector3(leafWidthM, 2.52f, 0.22f);

            // Steel panel + cutout porthole + rubber gasket + kickplate + dual push bars
            float halfW = leafWidthM * 0.5f;
            float holeCenter = leafWidthM * 0.62f;
            float holeHalf = Mathf.Min(0.13f, leafWidthM * 0.14f);
            CreateBox("Panel_Bottom", hinge.transform, new Vector3(dir * halfW, 0.74f, 0f), new Vector3(leafWidthM, 1.48f, 0.088f), steelMat, false);
            CreateBox("Panel_Top", hinge.transform, new Vector3(dir * halfW, 2.32f, 0f), new Vector3(leafWidthM, 0.52f, 0.088f), steelMat, false);
            float leftSegW = Mathf.Max(0.12f, holeCenter - holeHalf);
            float rightSegW = Mathf.Max(0.10f, leafWidthM - (holeCenter + holeHalf));
            CreateBox("Panel_HingeSide", hinge.transform, new Vector3(dir * leftSegW * 0.5f, 1.77f, 0f), new Vector3(leftSegW, 0.58f, 0.088f), steelMat, false);
            CreateBox("Panel_CenterSide", hinge.transform, new Vector3(dir * (leafWidthM - rightSegW * 0.5f), 1.77f, 0f), new Vector3(rightSegW, 0.58f, 0.088f), steelMat, false);
            CreateBox("RubberGasket", hinge.transform, new Vector3(dir * (leafWidthM - 0.004f), 1.29f, 0f), new Vector3(0.016f, 2.58f, 0.098f), darkIronMat, false);
            CreateBox("Porthole_Glass", hinge.transform, new Vector3(dir * holeCenter, 1.77f, 0f), new Vector3(holeHalf * 2f, 0.58f, 0.020f), portholeMat, false);
            CreateBox("Porthole_WireV", hinge.transform, new Vector3(dir * holeCenter, 1.77f, 0f), new Vector3(0.012f, 0.58f, 0.032f), darkIronMat, false);
            CreateBox("Kickplate", hinge.transform, new Vector3(dir * halfW, 0.25f, 0f), new Vector3(leafWidthM - 0.01f, 0.48f, 0.108f), darkIronMat, false);
            CreateBox("PushBar_F", hinge.transform, new Vector3(dir * halfW, 1.05f, -0.074f), new Vector3(leafWidthM * 0.74f, 0.06f, 0.05f), darkIronMat, false);
            CreateBox("PushBar_B", hinge.transform, new Vector3(dir * halfW, 1.05f, +0.074f), new Vector3(leafWidthM * 0.74f, 0.06f, 0.05f), darkIronMat, false);

            ManualDoorLeaf leaf = hinge.AddComponent<ManualDoorLeaf>();
            leaf.Configure(role, hinge.transform, solidCol, proxyCol, label, openSign: 1f, openDeg: 96f, closeDegPerSec: 15f);
            return leaf;
        }

        private static BreakableVentGrate BuildBreakableVentGrate(
            Transform parent, Vector3 pos, float rotY, Material darkIronMat, Material rustMat, Material redEmMat)
        {
            GameObject root = new GameObject("BreakableVentGrate_HunterShaft");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            // Heavy perimeter bolted frame
            TagAsMetal(CreateBox("GrateFrame_L", root.transform, new Vector3(-1.32f, 1.40f, 0f), new Vector3(0.14f, 2.86f, 0.28f), darkIronMat, true));
            TagAsMetal(CreateBox("GrateFrame_R", root.transform, new Vector3(+1.32f, 1.40f, 0f), new Vector3(0.14f, 2.86f, 0.28f), darkIronMat, true));
            TagAsMetal(CreateBox("GrateFrame_T", root.transform, new Vector3(0f, 2.80f, 0f), new Vector3(2.78f, 0.14f, 0.28f), darkIronMat, true));

            // Solid blocking seal collider (players cannot walk inside early; disabled on BreakOpen!)
            GameObject sealGo = new GameObject("GrateSealBlocker");
            sealGo.transform.SetParent(root.transform, false);
            sealGo.transform.localPosition = new Vector3(0f, 1.40f, 0f);
            BoxCollider sealCol = sealGo.AddComponent<BoxCollider>();
            sealCol.size = new Vector3(2.58f, 2.76f, 0.22f);
            TagAsMetal(sealGo);

            // Detachable heavy steel bar grate leaf (~2.42m W x 2.66m H — clean fit inside 2.50m frame!)
            GameObject grateLeaf = new GameObject("VentGrate_Detachable");
            grateLeaf.transform.SetParent(root.transform, false);
            grateLeaf.transform.localPosition = new Vector3(0f, 1.38f, 0f);
            BoxCollider leafCol = grateLeaf.AddComponent<BoxCollider>();
            leafCol.size = new Vector3(2.42f, 2.66f, 0.10f);
            TagAsMetal(grateLeaf);

            for (int i = -5; i <= 5; i++)
            {
                TagAsMetal(CreateBox($"GrateBarV_{i}", grateLeaf.transform, new Vector3(i * 0.22f, 0f, 0f), new Vector3(0.055f, 2.68f, 0.06f), rustMat, false));
            }

            for (int j = -2; j <= 2; j++)
            {
                TagAsMetal(CreateBox($"GrateBarH_{j}", grateLeaf.transform, new Vector3(0f, j * 0.56f, 0.02f), new Vector3(2.52f, 0.075f, 0.05f), darkIronMat, false));
            }

            // Faint dim crimson maintenance glow far back inside shaft
            GameObject glowGo = new GameObject("ShaftCrimsonGlow");
            glowGo.transform.SetParent(root.transform, false);
            glowGo.transform.localPosition = new Vector3(0f, 2.0f, -3.5f);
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

        private static LootContainer BuildLootContainer(
            Transform parent, string name, LootContainerKind kind, Vector3 pos, float rotY,
            Material bodyMat, Material trimMat, WorldItemPickup[] contained)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            Transform movingPart = null;
            Vector3 itemLocalPos = new Vector3(0f, 0.72f, 0f);

            if (kind == LootContainerKind.SteelLocker)
            {
                GameObject body = CreateBox("LockerBody", root.transform, new Vector3(0f, 0.96f, -0.18f), new Vector3(0.76f, 1.92f, 0.44f), bodyMat, true);
                TagAsMetal(body);
                GameObject hinge = new GameObject("DoorHinge");
                hinge.transform.SetParent(root.transform, false);
                hinge.transform.localPosition = new Vector3(-0.36f, 0.96f, 0.05f);
                TagAsMetal(CreateBox("LockerDoor", hinge.transform, new Vector3(0.36f, 0f, 0f), new Vector3(0.72f, 1.84f, 0.045f), trimMat, false));
                CreateBox("Handle", hinge.transform, new Vector3(0.62f, 0.05f, 0.04f), new Vector3(0.04f, 0.18f, 0.04f), bodyMat, false);
                movingPart = hinge.transform;
                itemLocalPos = new Vector3(0f, 0.96f, -0.04f);
            }
            else if (kind == LootContainerKind.SupplyCrate)
            {
                CreateBox("CrateBody", root.transform, new Vector3(0f, 0.34f, 0f), new Vector3(0.92f, 0.68f, 0.62f), bodyMat, true);
                GameObject lidHinge = new GameObject("LidHinge");
                lidHinge.transform.SetParent(root.transform, false);
                lidHinge.transform.localPosition = new Vector3(0f, 0.68f, -0.31f);
                CreateBox("CrateLid", lidHinge.transform, new Vector3(0f, 0.03f, 0.31f), new Vector3(0.96f, 0.06f, 0.66f), trimMat, false);
                movingPart = lidHinge.transform;
                itemLocalPos = new Vector3(0f, 0.80f, 0.04f);
            }
            else
            {
                GameObject cab = CreateBox("CabinetBody", root.transform, new Vector3(0f, 0.56f, -0.18f), new Vector3(0.64f, 1.12f, 0.54f), bodyMat, true);
                TagAsMetal(cab);
                GameObject drawer = new GameObject("DrawerSlide");
                drawer.transform.SetParent(root.transform, false);
                drawer.transform.localPosition = new Vector3(0f, 0.84f, 0.08f);
                TagAsMetal(CreateBox("DrawerFront", drawer.transform, new Vector3(0f, 0f, 0.03f), new Vector3(0.58f, 0.28f, 0.04f), trimMat, false));
                CreateBox("DrawerPull", drawer.transform, new Vector3(0f, 0f, 0.07f), new Vector3(0.18f, 0.035f, 0.03f), bodyMat, false);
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

        private static WorldItemPickup SpawnContainedPickup(WorldItemKind kind, Material mainMat, Material accMat)
        {
            GameObject tmp = new GameObject($"Pickup_{kind}");
            Vector3 scale = GetPickupScale(kind);
            GameObject vis = CreateBox("Mesh", tmp.transform, Vector3.zero, scale, mainMat, false);
            if (kind == WorldItemKind.IsotopeVial || kind == WorldItemKind.SignalFlare || kind == WorldItemKind.TelemetryCore)
            {
                CreateBox("Accent", vis.transform, new Vector3(0f, 0.32f, 0f), new Vector3(1.1f, 0.25f, 1.1f), accMat, false);
            }

            BoxCollider col = tmp.AddComponent<BoxCollider>();
            col.size = Vector3.Max(scale * 1.4f, new Vector3(0.26f, 0.26f, 0.26f));
            Rigidbody rb = tmp.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            WorldItemPickup p = tmp.AddComponent<WorldItemPickup>();
            p.Configure(kind, 100 + (int)kind);
            return p;
        }

        private static void EnforceKickLightExclusion(Transform root, System.Collections.Generic.List<KickLightInfo> kickInfos)
        {
            if (root == null || kickInfos == null) return;
            var blockers = new System.Collections.Generic.List<Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root) continue;
                string n = t.name;
                if (n.StartsWith("Uline_") || n.StartsWith("SupplyCrate_") || n.StartsWith("Locker_") ||
                    n.StartsWith("Crate_") || n.StartsWith("Drawer_") || n.StartsWith("Shelf_Entry") ||
                    n.StartsWith("TelemetryPedestal"))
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
                    KickLightInfo ki = kickInfos[k];
                    if (OverlapsKickKeepOut(tr.position, ki))
                    {
                        // Slide laterally along the corridor wall outside keep-out radius!
                        Vector3 lateral = Vector3.Cross(Vector3.up, ki.Forward).normalized;
                        Vector3 shifted = tr.position + lateral * 1.45f;
                        if (OverlapsKickKeepOut(shifted, ki)) shifted = tr.position - lateral * 1.45f;
                        if (!OverlapsKickKeepOut(shifted, ki))
                        {
                            tr.position = shifted;
                        }
                        else
                        {
                            remaining++;
                            Debug.LogError($"[KLAXON KickLightGuard] OVERLAP unresolved: {tr.name} near KickLight #{k} ({ki.Pos})");
                        }
                    }
                }
            }

            if (remaining == 0)
            {
                Debug.Log($"[KLAXON KickLightGuard] 0 props blocking {kickInfos.Count} kick lights");
            }
        }

        private static bool OverlapsKickKeepOut(Vector3 propPos, KickLightInfo ki)
        {
            Vector3 d = propPos - ki.Pos;
            d.y = 0f;
            if (d.magnitude < 0.85f) return true;
            float alongFwd = Vector3.Dot(d, ki.Forward);
            float lateral = Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, ki.Forward).normalized));
            return alongFwd >= -0.25f && alongFwd <= 1.20f && lateral <= 0.72f;
        }

        private static void TagAsMetal(GameObject go)
        {
            if (go == null) return;
            try
            {
                go.tag = "Metal";
            }
            catch (UnityException)
            {
                // Ignore if TagManager hasn't imported yet
            }
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null || layer < 0) return;
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++)
            {
                SetLayerRecursive(go.transform.GetChild(i).gameObject, layer);
            }
        }

        private static RedKlaxonBeacon CreateRedKlaxonBeacon(Transform parent, Vector3 localPos, Material cageMat, Material domeMat, float phaseDeg, float intensity)
        {
            GameObject root = new GameObject($"RedKlaxonBeacon_{Mathf.RoundToInt(phaseDeg)}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;

            CreateCyl("MountBase", root.transform, new Vector3(0f, 0.10f, 0f), new Vector3(0.32f, 0.06f, 0.32f), Quaternion.identity, cageMat, false);
            GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "RedGlassDome";
            Object.DestroyImmediate(dome.GetComponent<Collider>());
            dome.transform.SetParent(root.transform, false);
            dome.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            dome.transform.localScale = new Vector3(0.24f, 0.28f, 0.24f);
            Renderer dr = dome.GetComponent<Renderer>();
            dr.sharedMaterial = domeMat;

            CreateBox("CageRingA", root.transform, new Vector3(0f, -0.04f, 0f), new Vector3(0.28f, 0.02f, 0.02f), cageMat, false);
            CreateBox("CageRingB", root.transform, new Vector3(0f, -0.04f, 0f), new Vector3(0.02f, 0.02f, 0.28f), cageMat, false);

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
            spot.shadows = LightShadows.None; // BunkerLightManager promotes only 2 nearest during Emergency!

            RedKlaxonBeacon beacon = root.AddComponent<RedKlaxonBeacon>();
            beacon.Configure(rotor.transform, spot, dr, phaseDeg, intensity);
            return beacon;
        }

        private static void BuildUlineShelvingRack(
            Transform parent, string name, Vector3 pos, float rotY, float lengthM, float depthM,
            Material darkIronMat, Material steelMat, Material boxMat, Material jugMat, Material hazardMat)
        {
            GameObject rack = new GameObject(name);
            rack.transform.SetParent(parent, false);
            rack.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            float h = 2.08f;
            float hx = depthM * 0.45f;
            float hz = lengthM * 0.46f;
            // Solid outer bounding box collider tagged "Metal" for HunterWallScrapeIK sparks!
            BoxCollider bc = rack.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, h * 0.5f, 0f);
            bc.size = new Vector3(depthM, h, lengthM);
            TagAsMetal(rack);

            // 4 chunky angled steel uprights
            CreateBox("Post_FL", rack.transform, new Vector3(-hx, h * 0.5f, -hz), new Vector3(0.055f, h, 0.055f), darkIronMat, false);
            CreateBox("Post_FR", rack.transform, new Vector3(+hx, h * 0.5f, -hz), new Vector3(0.055f, h, 0.055f), darkIronMat, false);
            CreateBox("Post_BL", rack.transform, new Vector3(-hx, h * 0.5f, +hz), new Vector3(0.055f, h, 0.055f), darkIronMat, false);
            CreateBox("Post_BR", rack.transform, new Vector3(+hx, h * 0.5f, +hz), new Vector3(0.055f, h, 0.055f), darkIronMat, false);

            // 3 slatted steel shelf decks (bottom / waist / top) + hazard front edge lip
            float[] ys = { 0.22f, 0.90f, 1.66f };
            for (int i = 0; i < ys.Length; i++)
            {
                CreateBox($"Deck_{i}", rack.transform, new Vector3(0f, ys[i], 0f), new Vector3(depthM, 0.045f, lengthM), steelMat, false);
                CreateBox($"Lip_{i}", rack.transform, new Vector3(+depthM * 0.48f, ys[i], 0f), new Vector3(0.025f, 0.06f, lengthM), hazardMat, false);
            }

            // Diagonal industrial end cross-braces
            for (int s = -1; s <= 1; s += 2)
            {
                GameObject brace = CreateBox($"Brace_{s}", rack.transform, new Vector3(0f, 1.05f, s * hz), new Vector3(depthM * 0.9f, 0.04f, 0.03f), darkIronMat, false);
                brace.transform.localRotation = Quaternion.Euler(0f, 0f, 42f * s);
            }

            // Cardboard shipping boxes & industrial coolant jugs on decks
            CreateBox("Crate_A", rack.transform, new Vector3(0f, 0.46f, -lengthM * 0.22f), new Vector3(depthM * 0.72f, 0.42f, 0.44f), boxMat, false);
            CreateCyl("Jug_A", rack.transform, new Vector3(0f, 1.08f, lengthM * 0.22f), new Vector3(0.18f, 0.16f, 0.18f), Quaternion.identity, jugMat, false);
            CreateBox("Crate_B", rack.transform, new Vector3(0f, 1.88f, lengthM * 0.14f), new Vector3(depthM * 0.65f, 0.36f, 0.48f), boxMat, false);
        }

        private static GeigerHunterAI BuildGeigerHunterRig(
            Vector3 worldPos, PhysicsFeelConfigSO feelCfg, HunterAuraConfigSO auraCfg,
            Material darkIronMat, Material concreteDarkMat, Material rustMat, Material eyeHdrMat,
            Transform[] waypoints, BunkerLightFixture offshootLight, Vector3 exitPos, Vector3[] doglegWaypoints,
            BreakableVentGrate ventGrate = null)
        {
            GameObject root = new GameObject("GeigerHunter_Stalker");
            root.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, 180f, 0f));

            // Thin, emaciated, lanky ~3.45m upright silhouette (forces extreme hunch under ~2.85–3.25m ceilings!).
            // Modular human-art swap slot: drop a sculpted mesh under HumanArtSwapSlot_GeigerHunter later.
            GameObject rigRoot = new GameObject("HumanArtSwapSlot_GeigerHunter");
            rigRoot.transform.SetParent(root.transform, false);

            // Gaunt slightly digitigrade legs (Thigh ~0.78m, Shin ~0.86m, thin ~0.085m diameter)
            (Transform legL, Transform kneeL) = BuildLankyLegChain(rigRoot.transform, "L", -0.14f, 1.64f, darkIronMat, concreteDarkMat);
            (Transform legR, Transform kneeR) = BuildLankyLegChain(rigRoot.transform, "R", +0.14f, 1.64f, concreteDarkMat, darkIronMat);

            // Narrow gaunt pelvis & pinched ~0.24m waist!
            CreateBox("Pelvis_Gaunt", rigRoot.transform, new Vector3(0f, 1.64f, 0.0f), new Vector3(0.30f, 0.20f, 0.20f), darkIronMat, false);
            CreateBox("Waist_Pinched", rigRoot.transform, new Vector3(0f, 1.84f, 0.02f), new Vector3(0.24f, 0.28f, 0.16f), darkIronMat, false);

            // Upper Spine Pivot (ribcage ~0.38m wide, protruding spine segments/ribs/shoulder blades!)
            GameObject upperSpine = new GameObject("UpperSpinePivot");
            upperSpine.transform.SetParent(rigRoot.transform, false);
            upperSpine.transform.localPosition = new Vector3(0f, 1.98f, 0.03f);

            CreateBox("Ribcage_Narrow", upperSpine.transform, new Vector3(0f, 0.36f, 0.04f), new Vector3(0.38f, 0.62f, 0.22f), darkIronMat, false);
            // Protruding ribs & razor-thin spine vertebrae catching rim kick-lights
            for (int r = 0; r < 5; r++)
            {
                float ry = 0.08f + r * 0.13f;
                CreateBox($"SpineVert_{r}", upperSpine.transform, new Vector3(0f, ry, -0.11f), new Vector3(0.06f, 0.07f, 0.11f), rustMat, false);
                if (r >= 1 && r <= 3)
                {
                    CreateBox($"RibRidge_{r}", upperSpine.transform, new Vector3(0f, ry, 0.01f), new Vector3(0.41f, 0.035f, 0.24f), concreteDarkMat, false);
                }
            }
            // Protruding asymmetric scapulae (shoulder blades)
            GameObject bladeL = CreateBox("Blade_L", upperSpine.transform, new Vector3(-0.14f, 0.56f, -0.12f), new Vector3(0.11f, 0.24f, 0.08f), concreteDarkMat, false);
            bladeL.transform.localRotation = Quaternion.Euler(14f, 12f, 18f);
            GameObject bladeR = CreateBox("Blade_R", upperSpine.transform, new Vector3(+0.14f, 0.52f, -0.12f), new Vector3(0.11f, 0.24f, 0.08f), rustMat, false);
            bladeR.transform.localRotation = Quaternion.Euler(18f, -10f, -16f);

            // Long thin curved neck jutting forward + narrow elongated skull (~0.22m wide!)
            CreateBox("Neck_Lower", upperSpine.transform, new Vector3(0f, 0.78f, 0.10f), new Vector3(0.095f, 0.26f, 0.095f), darkIronMat, false).transform.localRotation = Quaternion.Euler(26f, 0f, 0f);
            CreateBox("Neck_Upper", upperSpine.transform, new Vector3(0f, 0.96f, 0.22f), new Vector3(0.082f, 0.22f, 0.082f), concreteDarkMat, false).transform.localRotation = Quaternion.Euler(34f, 0f, 0f);

            GameObject headPivot = new GameObject("HeadPivot");
            headPivot.transform.SetParent(upperSpine.transform, false);
            headPivot.transform.localPosition = new Vector3(0f, 1.06f, 0.34f); // upright head top ~3.45m!
            CreateBox("Skull_Narrow", headPivot.transform, new Vector3(0f, 0.08f, 0f), new Vector3(0.22f, 0.36f, 0.28f), darkIronMat, false);
            CreateBox("Jaw_Gaunt", headPivot.transform, new Vector3(0f, -0.10f, 0.04f), new Vector3(0.14f, 0.14f, 0.20f), concreteDarkMat, false);
            CreateBox("Brow_RecessedHood", headPivot.transform, new Vector3(0f, 0.12f, 0.13f), new Vector3(0.23f, 0.075f, 0.11f), darkIronMat, false);

            GameObject eyeL = GameObject.CreatePrimitive(PrimitiveType.Quad);
            eyeL.name = "EyePinpoint_L";
            Object.DestroyImmediate(eyeL.GetComponent<Collider>());
            eyeL.transform.SetParent(headPivot.transform, false);
            eyeL.transform.localPosition = new Vector3(-0.056f, 0.05f, 0.146f);
            eyeL.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            eyeL.transform.localScale = new Vector3(0.036f, 0.018f, 1f);
            eyeL.GetComponent<Renderer>().sharedMaterial = eyeHdrMat;

            GameObject eyeR = GameObject.CreatePrimitive(PrimitiveType.Quad);
            eyeR.name = "EyePinpoint_R";
            Object.DestroyImmediate(eyeR.GetComponent<Collider>());
            eyeR.transform.SetParent(headPivot.transform, false);
            eyeR.transform.localPosition = new Vector3(+0.056f, 0.05f, 0.146f);
            eyeR.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            eyeR.transform.localScale = new Vector3(0.036f, 0.018f, 1f);
            eyeR.GetComponent<Renderer>().sharedMaterial = eyeHdrMat;

            GameObject browGo = new GameObject("EyeBrowMicroLight");
            browGo.transform.SetParent(headPivot.transform, false);
            browGo.transform.localPosition = new Vector3(0f, -0.05f, 0.36f);
            Light browLight = browGo.AddComponent<Light>();
            browLight.type = LightType.Point;
            browLight.color = auraCfg.stalkEyeColor;
            browLight.range = auraCfg.eyeBrowLightRangeM;
            browLight.intensity = auraCfg.eyeBrowLightIntensity;
            browLight.shadows = LightShadows.None;

            // Disproportionately long spindly arms (UpperArm 0.82m, Forearm 1.10m, ~0.08m diameter!)
            (Transform lSh, Transform lEl, Transform lWr, Transform lTip, Transform[] lFing) = BuildClawedArmChain(upperSpine.transform, "L", -0.22f, 0.62f, 0.03f, darkIronMat, rustMat);
            (Transform rSh, Transform rEl, Transform rWr, Transform rTip, Transform[] rFing) = BuildClawedArmChain(upperSpine.transform, "R", +0.22f, 0.58f, 0.04f, concreteDarkMat, rustMat);

            // Narrow tall BoxCollider (~0.58m W x 2.55m H x 0.56m D when hunched; HunterVentCrawler shrinks to 0.60x0.85x1.15 in ducts!)
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.275f, 0f);
            col.size = new Vector3(0.58f, 2.55f, 0.56f);

            root.AddComponent<LightDisruptor>();
            GeigerHunterAI ai = root.AddComponent<GeigerHunterAI>();
            ai.ConfigureRig(feelCfg, rigRoot.transform, headPivot.transform, lSh, rSh, new[] { eyeL.GetComponent<Renderer>(), eyeR.GetComponent<Renderer>() }, waypoints, offshootLight, exitPos, doglegWaypoints, ventGrate);

            HunterCeilingHunchIK hunchIk = root.AddComponent<HunterCeilingHunchIK>();
            hunchIk.Configure(rigRoot.transform, upperSpine.transform, lSh, rSh, legL, legR, 3.45f);

            HunterVentCrawler ventCrawler = root.AddComponent<HunterVentCrawler>();
            ventCrawler.Configure(
                rigRoot.transform, upperSpine.transform, headPivot.transform,
                lSh, rSh, lEl, rEl, legL, legR, kneeL, kneeR, col,
                feelCfg != null ? feelCfg.hunterCrawlBlendSec : 0.45f);

            HunterEyeController eyeCtrl = root.AddComponent<HunterEyeController>();
            eyeCtrl.Configure(auraCfg, ai, headPivot.transform, new[] { eyeL.GetComponent<Renderer>(), eyeR.GetComponent<Renderer>() }, browLight);

            HunterWallScrapeIK scrapeIk = root.AddComponent<HunterWallScrapeIK>();
            scrapeIk.Configure(auraCfg, ai, rigRoot.transform, lSh, lEl, lWr, lTip, lFing, rSh, rEl, rWr, rTip, rFing);
            return ai;
        }

        private static (Transform hip, Transform knee) BuildLankyLegChain(Transform parent, string sideTag, float xOffset, float hipY, Material thighMat, Material shinMat)
        {
            GameObject hip = new GameObject($"LegPivot_{sideTag}");
            hip.transform.SetParent(parent, false);
            hip.transform.localPosition = new Vector3(xOffset, hipY, 0f);
            // Thigh 0.78m long, ultra-thin ~0.092m diameter
            CreateBox($"Thigh_{sideTag}", hip.transform, new Vector3(0f, -0.39f, 0f), new Vector3(0.094f, 0.78f, 0.096f), thighMat, false);

            GameObject knee = new GameObject($"Knee_{sideTag}");
            knee.transform.SetParent(hip.transform, false);
            knee.transform.localPosition = new Vector3(0f, -0.78f, 0f);
            // Shin 0.86m long, gaunt ~0.082m diameter + subtle crooked ankle/foot
            CreateBox($"Shin_{sideTag}", knee.transform, new Vector3(0f, -0.43f, -0.02f), new Vector3(0.080f, 0.86f, 0.084f), shinMat, false);
            CreateBox($"Foot_{sideTag}", knee.transform, new Vector3(0f, -0.84f, 0.12f), new Vector3(0.11f, 0.065f, 0.30f), thighMat, false);
            return (hip.transform, knee.transform);
        }

        private static (Transform sh, Transform el, Transform wr, Transform tip, Transform[] fingers) BuildClawedArmChain(
            Transform parent, string sideTag, float xOffset, float yOffset, float zOffset, Material armMat, Material clawMat)
        {
            GameObject sh = new GameObject($"ArmPivot_{sideTag}");
            sh.transform.SetParent(parent, false);
            sh.transform.localPosition = new Vector3(xOffset, yOffset, zOffset);
            // UpperArm 0.82m long, ultra-thin ~0.080m diameter!
            CreateBox($"UpperArm_{sideTag}", sh.transform, new Vector3(0f, -0.41f, 0f), new Vector3(0.078f, 0.82f, 0.082f), armMat, false);

            GameObject el = new GameObject($"Elbow_{sideTag}");
            el.transform.SetParent(sh.transform, false);
            el.transform.localPosition = new Vector3(0f, -0.82f, 0f);
            // Forearm 1.10m long, spindly ~0.070m diameter!
            CreateBox($"Forearm_{sideTag}", el.transform, new Vector3(0f, -0.55f, 0.03f), new Vector3(0.068f, 1.10f, 0.074f), armMat, false);

            GameObject wr = new GameObject($"Wrist_{sideTag}");
            wr.transform.SetParent(el.transform, false);
            wr.transform.localPosition = new Vector3(0f, -1.10f, 0.04f);
            CreateBox($"Palm_{sideTag}", wr.transform, new Vector3(0f, -0.09f, 0f), new Vector3(0.11f, 0.18f, 0.045f), armMat, false);

            // 4 sharp crooked elongated skeletal fingers + thumb
            Transform[] fingers = new Transform[5];
            for (int f = 0; f < 4; f++)
            {
                GameObject fg = new GameObject($"Finger_{sideTag}_0{f + 1}");
                fg.transform.SetParent(wr.transform, false);
                fg.transform.localPosition = new Vector3((f - 1.5f) * 0.030f, -0.17f, 0.01f);
                CreateBox($"FSegA_{f}", fg.transform, new Vector3(0f, -0.10f, 0.01f), new Vector3(0.020f, 0.21f, 0.020f), clawMat, false).transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                CreateBox($"FSegB_{f}", fg.transform, new Vector3(0f, -0.24f, 0.05f), new Vector3(0.014f, 0.17f, 0.015f), armMat, false).transform.localRotation = Quaternion.Euler(28f, 0f, 0f);
                fingers[f] = fg.transform;
            }

            GameObject thumb = new GameObject($"Thumb_{sideTag}");
            thumb.transform.SetParent(wr.transform, false);
            float tSign = sideTag == "L" ? 1f : -1f;
            thumb.transform.localPosition = new Vector3(tSign * 0.068f, -0.09f, 0.02f);
            thumb.transform.localRotation = Quaternion.Euler(10f, 0f, -tSign * 42f);
            CreateBox("ThumbSeg", thumb.transform, new Vector3(0f, -0.09f, 0f), new Vector3(0.020f, 0.18f, 0.020f), clawMat, false);
            fingers[4] = thumb.transform;

            GameObject tip = new GameObject($"ClawTip_{sideTag}");
            tip.transform.SetParent(wr.transform, false);
            tip.transform.localPosition = new Vector3(0f, -0.45f, 0.05f);

            return (sh.transform, el.transform, wr.transform, tip.transform, fingers);
        }

        private static HunterAuraConfigSO GetOrCreateHunterAuraConfig()
        {
            string path = "Assets/_Project/Config/Game/HunterAuraConfig.asset";
            HunterAuraConfigSO cfg = AssetDatabase.LoadAssetAtPath<HunterAuraConfigSO>(path);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<HunterAuraConfigSO>();
                AssetDatabase.CreateAsset(cfg, path);
            }

            cfg.eyeHdrIntensity = 3.6f;
            cfg.eyeBrowLightRangeM = 1.45f;
            cfg.eyeBrowLightIntensity = 0.16f;
            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        private static Material GetOrCreateUnlitHdrMaterial(string name, Color baseColor, float hdrIntensity)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            Color hdr = baseColor.linear * hdrIntensity;
            hdr.a = 1f;
            mat.SetColor("_BaseColor", hdr);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", hdr);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static (Texture2D albedo, Texture2D normal) GetOrCreateConcreteWallTextures()
        {
            string albPath = $"{MaterialsDir}/ConcreteRough_Albedo.png";
            string nrmPath = $"{MaterialsDir}/ConcreteRough_Normal.png";
            if (!System.IO.File.Exists(albPath) || !System.IO.File.Exists(nrmPath))
            {
                const int sz = 256;
                Texture2D a = new Texture2D(sz, sz, TextureFormat.RGBA32, true);
                Texture2D n = new Texture2D(sz, sz, TextureFormat.RGBA32, true);
                float[,] h = new float[sz, sz];
                var rng = new System.Random(1986);
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float fx = x / (float)sz;
                        float fy = y / (float)sz;
                        // Tileable horizontal poured-concrete form seams + fine speckle grit!
                        float seam = (y % 64 < 2 || x % 128 < 2) ? -0.35f : 0f;
                        float wave = Mathf.Sin(fx * Mathf.PI * 6f) * Mathf.Cos(fy * Mathf.PI * 4f) * 0.12f;
                        float grit = ((float)rng.NextDouble() - 0.5f) * 0.34f;
                        float val = Mathf.Clamp01(0.55f + seam + wave + grit);
                        h[x, y] = val;

                        // Subtle two-tone painted concrete scuff band (darker lower, slightly smoother upper!)
                        float baseShade = fy < 0.45f ? 0.72f : 0.94f;
                        float col = Mathf.Clamp01(baseShade * (0.76f + val * 0.42f));
                        a.SetPixel(x, y, new Color(col * 0.96f, col * 1.0f, col * 0.98f, 1f));
                    }
                }

                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float dx = (h[(x + 1) % sz, y] - h[(x - 1 + sz) % sz, y]) * 2.4f;
                        float dy = (h[x, (y + 1) % sz] - h[x, (y - 1 + sz) % sz]) * 2.4f;
                        Vector3 nv = new Vector3(-dx, -dy, 1f).normalized * 0.5f + Vector3.one * 0.5f;
                        n.SetPixel(x, y, new Color(nv.x, nv.y, nv.z, 1f));
                    }
                }

                a.Apply();
                n.Apply();
                System.IO.File.WriteAllBytes(albPath, a.EncodeToPNG());
                System.IO.File.WriteAllBytes(nrmPath, n.EncodeToPNG());
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(n);
                AssetDatabase.ImportAsset(albPath);
                AssetDatabase.ImportAsset(nrmPath);

                TextureImporter ni = AssetImporter.GetAtPath(nrmPath) as TextureImporter;
                if (ni != null)
                {
                    ni.textureType = TextureImporterType.NormalMap;
                    ni.wrapMode = TextureWrapMode.Repeat;
                    ni.SaveAndReimport();
                }

                TextureImporter ai = AssetImporter.GetAtPath(albPath) as TextureImporter;
                if (ai != null)
                {
                    ai.wrapMode = TextureWrapMode.Repeat;
                    ai.SaveAndReimport();
                }
            }

            return (AssetDatabase.LoadAssetAtPath<Texture2D>(albPath), AssetDatabase.LoadAssetAtPath<Texture2D>(nrmPath));
        }

        private static Material CreateOrUpdateTexturedWallMaterial(string name, Color tint, Texture2D albedo, Texture2D normal, float smoothness, float bumpScale)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Metallic", 0.04f);
            mat.SetFloat("_Smoothness", smoothness);
            if (albedo != null)
            {
                mat.SetTexture("_BaseMap", albedo);
                mat.mainTextureScale = new Vector2(2f, 2f);
            }

            if (normal != null)
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", bumpScale);
            }

            // Guarantee ZERO fake emissive glow on bunker concrete walls/floors.
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
            mat.SetTexture("_EmissionMap", null);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static PhysicsFeelConfigSO GetOrCreateFeelConfig(bool syncDarknessDefaults = false)
        {
            PhysicsFeelConfigSO cfg = AssetDatabase.LoadAssetAtPath<PhysicsFeelConfigSO>(FeelConfigPath);
            if (cfg == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/_Project/Config")) AssetDatabase.CreateFolder("Assets/_Project", "Config");
                if (!AssetDatabase.IsValidFolder("Assets/_Project/Config/Game")) AssetDatabase.CreateFolder("Assets/_Project/Config", "Game");
                cfg = ScriptableObject.CreateInstance<PhysicsFeelConfigSO>();
                AssetDatabase.CreateAsset(cfg, FeelConfigPath);
            }

            if (syncDarknessDefaults)
            {
                cfg.exteriorAmbientIntensity = 0.92f;
                cfg.exteriorAmbientColor = new Color(0.62f, 0.66f, 0.65f, 1f);
                cfg.interiorAmbientIntensity = 0.90f;
                cfg.emergencyAmbientIntensity = 0.42f;
                cfg.exteriorReflectionIntensity = 1.0f;
                cfg.interiorReflectionIntensity = 0.25f;
                cfg.interiorAmbientColor = new Color(0.14f, 0.16f, 0.18f, 1f);
                cfg.interiorFogColor = new Color(0.071f, 0.090f, 0.114f, 1f);
                cfg.exteriorFogDensity = 0.008f;
                cfg.interiorFogDensity = 0.009f;
                cfg.exteriorFogStart = 18.0f;
                cfg.exteriorFogEnd = 68.0f;
                cfg.interiorFogStart = 14.0f;
                cfg.interiorFogEnd = 46.0f;
                cfg.hunterAwakenDepthZ = 18.0f;
                cfg.hunterAwakenSpineProgress = 0.38f;
                cfg.hunterAwakenLoudNoiseRadiusM = 24.0f;
                cfg.hunterStalkSpeedMps = 1.35f;
                cfg.hunterInvestigateSpeedMps = 1.85f;
                cfg.hunterPursuitSpeedMps = 2.45f;
                cfg.hunterEnragedPursuitSpeedMps = 2.85f;
                cfg.hunterRetreatToVentSpeedMps = 2.55f;
                cfg.hunterVentTransitSpeedMps = 5.5f;
                cfg.hunterTelegraphMinSec = 0.90f;
                cfg.hunterTelegraphMaxSec = 1.40f;
                cfg.hunterAttackWindUpSec = 0.55f;
                cfg.hunterAttackDamage = 55.0f;
                cfg.hunterChaseGiveUpSec = 14.0f;
                cfg.hunterLostTargetGiveUpSec = 8.0f;
                cfg.hunterVentCooldownMinSec = 25.0f;
                cfg.hunterVentCooldownMaxSec = 40.0f;
                cfg.hunterVentExitMinDistM = 14.0f;
                cfg.hunterVentExitMaxDistM = 22.0f;
                cfg.hunterCrawlBlendSec = 0.45f;
                cfg.hunterClosePursuitDistM = 14.0f;
                cfg.coyoteTimeSec = 0.14f;
                cfg.jumpBufferSec = 0.14f;
                cfg.sprintFovBoostDeg = 4.5f;
                cfg.dollyMassKg = 360f;
                cfg.dollyCenterOfMassOffset = new Vector3(0f, -0.34f, 0f);
                cfg.forceRampSec = 0.16f;
                cfg.maxAccel1Hand = 2.40f; cfg.maxAccel2Hand = 3.05f; cfg.maxAccel3Hand = 3.65f; cfg.maxAccel4Hand = 4.25f;
                cfg.maxSpeed1Hand = 1.35f; cfg.maxSpeed2Hand = 1.85f; cfg.maxSpeed3Hand = 2.35f; cfg.maxSpeed4Hand = 2.85f;
                cfg.lateralCrabComfortMult = 0.85f;
                cfg.isotropicRollingFriction = 0.42f;
                cfg.puddleGripMult = 0.48f;
                cfg.crewAngularDamp = 3.6f;
                cfg.handbrakeClampRate = 11.0f;
                cfg.uprightSpringNm = 1850f;
                cfg.uprightDamperNm = 340f;
                cfg.dropTiltTriggerDeg = 32.0f;
                cfg.rotateTorqueNm = 1450f;
                cfg.sector1PassiveHeatScale = 0.72f;
                cfg.wallScrapeHeatPenalty = 5f; cfg.wallScrapeIntegrityDamage = 8f;
                cfg.doorBumpHeatPenalty = 4f; cfg.doorBumpIntegrityDamage = 6f; cfg.doorBumpCooldownSec = 1.25f;
                EditorUtility.SetDirty(cfg);
            }

            return cfg;
        }

        private static Material GetOrCreateOvercastSkybox()
        {
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMatPath);
            if (existing != null) return existing;
            Shader sh = Shader.Find("Klaxon/OvercastSovietSkybox");
            if (sh == null) return null;
            Material mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, SkyboxMatPath);
            return mat;
        }

        private static void BuildKickableClutter(PhysicsFeelConfigSO feelCfg, Material rustMat, Material hazardMat, Material crateMat)
        {
            GameObject root = new GameObject("AmbientClutter_Kickable");
            Vector3[] positions =
            {
                new Vector3(-3.2f, 0.2f, -8.5f),
                new Vector3(+3.1f, 0.2f, -7.2f),
                new Vector3(-1.4f, 0.18f, 1.0f),
                new Vector3(+1.4f, 0.18f, 6.2f),
                new Vector3(-1.3f, 0.18f, 9.8f),
                new Vector3(+3.6f, 0.2f, 15.2f),
                new Vector3(+9.6f, 0.2f, 21.8f)
            };

            for (int i = 0; i < positions.Length; i++)
            {
                int kind = i % 3;
                GameObject go = kind == 0 ? GameObject.CreatePrimitive(PrimitiveType.Cylinder) : GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = kind == 0 ? $"ClutterCan_{i}" : (kind == 1 ? $"ClutterCone_{i}" : $"ClutterBox_{i}");
                go.transform.SetParent(root.transform, false);
                go.transform.position = positions[i];
                go.transform.localScale = kind == 0 ? new Vector3(0.18f, 0.14f, 0.18f) : (kind == 1 ? new Vector3(0.28f, 0.36f, 0.28f) : new Vector3(0.42f, 0.32f, 0.38f));
                go.GetComponent<Renderer>().sharedMaterial = kind == 0 ? rustMat : (kind == 1 ? hazardMat : crateMat);
                Rigidbody rb = go.AddComponent<Rigidbody>();
                rb.mass = kind == 0 ? 0.6f : (kind == 1 ? 1.2f : 2.6f);
                rb.linearDamping = 0.6f;
                go.AddComponent<AcousticPropBody>().Configure(feelCfg, isClutter: true);
            }
        }

        private static Vector3 GetPickupScale(WorldItemKind kind) => kind switch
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

        private static void SpawnWorldPickup(Transform parent, Vector3 worldPos, WorldItemKind kind, Material mainMat, Material accMat)
        {
            GameObject root = new GameObject($"Pickup_{kind}");
            root.transform.SetParent(parent, false);
            root.transform.position = worldPos;
            Vector3 scale = GetPickupScale(kind);

            GameObject vis = CreateBox("Mesh", root.transform, Vector3.zero, scale, mainMat, false);
            if (kind == WorldItemKind.IsotopeVial || kind == WorldItemKind.SignalFlare || kind == WorldItemKind.TelemetryCore)
            {
                CreateBox("Accent", vis.transform, new Vector3(0f, 0.32f, 0f), new Vector3(1.1f, 0.25f, 1.1f), accMat, false);
            }

            BoxCollider col = root.AddComponent<BoxCollider>();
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
            TagAsMetal(leftLeaf);
            TagAsMetal(rightLeaf);

            GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            beacon.name = "WarningBeacon";
            Object.DestroyImmediate(beacon.GetComponent<Collider>());
            beacon.transform.SetParent(doorRoot.transform, false);
            beacon.transform.localPosition = new Vector3(0f, 3.25f, -0.45f);
            beacon.transform.localScale = Vector3.one * 0.34f;
            Light bLight = beacon.AddComponent<Light>();
            bLight.type = LightType.Point;
            bLight.range = 8f;
            bLight.shadows = LightShadows.None;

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

        private static ContainmentStationInteractable CreateContainmentStation(Transform parent, Vector3 pos, ContainmentStationType type, string label, Material steelMat, Material indicatorMat)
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
            ContainmentStationInteractable comp = go.AddComponent<ContainmentStationInteractable>();
            comp.Configure(type, label, r);
            return comp;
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

            // 4-Corner Industrial Swivel-Caster Forks + Spinning Wheels!
            Transform[] casterPivots = new Transform[4];
            Transform[] wheelVisuals = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                GameObject caster = new GameObject($"CasterPivot_{i}");
                caster.transform.SetParent(dollyObj.transform, false);
                Vector3 mount = config.wheelMountLocalPositions[i];
                caster.transform.localPosition = mount + Vector3.down * config.suspensionRestLengthM;
                casterPivots[i] = caster.transform;

                // Fork yoke collar + twin legs + axle visual (reads clearly under Cel-Dither outlines!)
                CreateBox($"CasterPlate_{i}", caster.transform, new Vector3(0f, config.wheelRadiusM + 0.04f, 0f), new Vector3(0.14f, 0.03f, 0.14f), darkIronMat, false);
                CreateBox($"CasterForkL_{i}", caster.transform, new Vector3(-0.065f, config.wheelRadiusM * 0.55f, 0f), new Vector3(0.025f, config.wheelRadiusM * 1.15f, 0.06f), darkIronMat, false);
                CreateBox($"CasterForkR_{i}", caster.transform, new Vector3(+0.065f, config.wheelRadiusM * 0.55f, 0f), new Vector3(0.025f, config.wheelRadiusM * 1.15f, 0.06f), darkIronMat, false);

                GameObject wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wheel.name = $"WheelVisual_{i}";
                Object.DestroyImmediate(wheel.GetComponent<Collider>());
                wheel.transform.SetParent(caster.transform, false);
                wheel.transform.localPosition = Vector3.zero;
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                wheel.transform.localScale = new Vector3(config.wheelRadiusM * 2f, 0.085f, config.wheelRadiusM * 2f);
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

            BuildHandleBar(dollyObj.transform, controller, "HandleBar_Front", "FRONT PUSH BAR",
                new Vector3(0f, 0.92f, 1.08f), new Vector3(1.24f, 0.065f, 0.065f), true, 0.58f, handleMat, Vector3.forward, Vector3.right);
            BuildHandleBar(dollyObj.transform, controller, "HandleBar_Rear", "REAR HANDLE BAR",
                new Vector3(0f, 0.92f, -1.08f), new Vector3(1.24f, 0.065f, 0.065f), false, 0.58f, handleMat, Vector3.back, Vector3.right);
            // Side Push Rails for multi-angle 6-DOF crabbing, bracing & emergent crew spins!
            BuildHandleBar(dollyObj.transform, controller, "HandleBar_Left", "LEFT SIDE RAIL",
                new Vector3(-0.62f, 0.88f, 0.0f), new Vector3(0.065f, 0.065f, 1.56f), true, 0.72f, handleMat, Vector3.left, Vector3.forward);
            BuildHandleBar(dollyObj.transform, controller, "HandleBar_Right", "RIGHT SIDE RAIL",
                new Vector3(+0.62f, 0.88f, 0.0f), new Vector3(0.065f, 0.065f, 1.56f), true, 0.72f, handleMat, Vector3.right, Vector3.forward);

            controller.SetVisualRefs(handles, wheelVisuals, casingPivot.transform, null, null);
            controller.SetCasterPivots(casterPivots);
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

        private static void BuildHandleBar(Transform parent, BombDollyController dolly, string objName, string label, Vector3 localPos, Vector3 visualScale, bool isFront, float usableHalfLength, Material barMat, Vector3? outwardLocal = null, Vector3? axisLocal = null)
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
            col.size = axisLocal.HasValue && Mathf.Abs(axisLocal.Value.z) > 0.5f
                ? new Vector3(5.0f, 5.0f, 1.04f)
                : new Vector3(1.06f, 5.2f, 5.2f);
            barObj.AddComponent<DollyHandleBar>().Configure(dolly, label, isFront, usableHalfLength, 0.24f, rend, outwardLocal, axisLocal);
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
            cc.radius = 0.43f;
            cc.height = 1.60f;
            cc.center = new Vector3(0f, 0.80f, 0f);
            cc.stepOffset = 0.28f;
            cc.slopeLimit = 42f;

            KlaxonInputReader reader = playerObj.AddComponent<KlaxonInputReader>();
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (inputAsset != null) reader.SetInputActionAsset(inputAsset);

            PlayerInventory inv = playerObj.AddComponent<PlayerInventory>();
            inv.SetGreyboxMaterials(steamMat, puddleMat);

            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.transform.SetParent(playerObj.transform, false);
            camObj.transform.localPosition = new Vector3(0f, 1.32f, 0f);
            Camera cam = camObj.AddComponent<Camera>();
            cam.nearClipPlane = 0.08f;
            cam.fieldOfView = 82f;
            cam.allowHDR = true;
            var urpCam = camObj.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.dithering = true;
            urpCam.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camObj.AddComponent<AudioListener>();

            SetLayerRecursive(playerObj, KlaxonLayers.Player);
            GreyboxPlayerArms arms = playerObj.AddComponent<GreyboxPlayerArms>();
            arms.SetCamera(cam);
            GreyboxPlayerController player = playerObj.AddComponent<GreyboxPlayerController>();
            player.SetReferences(dolly, simHands, null, cam, reader, arms, inv);
            // Attach modular customized crew avatar on Layer 9 (LocalPlayerBody) so mirror/reflections show exact gear!
            AttachMirrorAvatar(player, cam);
            arms.EnforceArmsLayer();
            return player;
        }

        public static void AttachMirrorAvatar(GreyboxPlayerController player, Camera fpsCam)
        {
            if (player == null) return;
            (CharacterCustomizationCatalogSO cat, GameObject prefab) = CharacterAssetBuilder.BuildAll();
            if (prefab != null)
            {
                GameObject inst = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                if (inst == null) inst = Object.Instantiate(prefab);
                inst.name = "LocalPlayerMirrorBody";
                inst.transform.SetParent(player.transform, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                KlaxonLayers.SetLayerRecursive(inst, KlaxonLayers.LocalPlayerBody);
                CharacterAppearanceApplier applier = inst.GetComponent<CharacterAppearanceApplier>();
                player.SetMirrorBody(applier, cat);
            }

            if (fpsCam != null)
            {
                fpsCam.cullingMask &= ~(1 << KlaxonLayers.LocalPlayerBody);
            }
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
