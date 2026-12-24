using System.Collections.Generic;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Data;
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
    /// Builds Assets/_Project/Scenes/StagingLobby.unity:
    /// Compact Cold-War Soviet bunker staging garage (14m W x 16m L x 4.8m H) with:
    /// - Corrugated bay roll-up door ("EXIT TO SECTOR 01")
    /// - Parked Ural/ZiL canopy flatbed truck w/ benches, dome light, rolled rear flap &amp; red Deploy switch
    /// - Contract Manifest Board (SECTOR 01 + 01..04 crew slot lamps)
    /// - Simulated Mirror &amp; Crew Locker Station (RT_LobbyMirror 640x640, KlaxonMirror.mat, Layer 9/10 split)
    /// - Uline supply racks &amp; stenciled crates (verified 0 props blocking kick lights)
    /// - StylizedLookController (Cel-Dither + F4 toggle), BunkerLightManager (max 2 hero shadow spots + 1 flashlight = 3)
    /// - Registers build order: 0 TitleScreen, 1 StagingLobby, 2 Phase1_GreyboxTest, 3 Phase2_NetworkTest.
    /// </summary>
    public static class StagingLobbySceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/StagingLobby.unity";
        private const string MaterialsDir = "Assets/_Project/Art/Greybox";
        private const string MirrorRtPath = "Assets/_Project/Art/Greybox/RT_LobbyMirror.renderTexture";
        private const string MirrorMatPath = "Assets/_Project/Art/Greybox/KlaxonMirror.mat";
        private const string PanelSettingsPath = "Assets/_Project/UI/KlaxonPanelSettings.asset";
        private const string HudUxmlPath = "Assets/_Project/UI/HUD/KlaxonHud.uxml";
        private const string CustomUxmlPath = "Assets/_Project/UI/Menu/CustomizationScreen.uxml";
        private const string ShopUxmlPath = "Assets/_Project/UI/Menu/QuartermasterShop.uxml";
        private const string DriverDispatchUxmlPath = "Assets/_Project/UI/Menu/DriverDispatch.uxml";
        private const string PauseUxmlPath = "Assets/_Project/UI/Menu/PauseAndSummary.uxml";
        private const string SettingsUxmlPath = "Assets/_Project/UI/Menu/SettingsScreen.uxml";
        private const string InputActionsPath = "Assets/_Project/Input/KlaxonInputActions.inputactions";

        [MenuItem("KLAXON/Build Staging Lobby Scene")]
        public static void BuildScene()
        {
            (CharacterCustomizationCatalogSO catalog, GameObject crewPrefab) = CharacterAssetBuilder.BuildAll();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Warm, bright, crystal-clear "safe hangout" industrial depot lighting (ZERO fog washout!)
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.30f, 0.29f, 0.26f, 1f);
            RenderSettings.ambientIntensity = 1.05f;
            RenderSettings.reflectionIntensity = 0.55f;
            RenderSettings.fog = false;
            RenderSettings.fogDensity = 0f;

            Material floorMat = LoadOrCreateMat("Greybox_Floor", new Color(0.21f, 0.23f, 0.22f), 0.06f, 0.36f);
            Material wallMat = LoadOrCreateMat("Greybox_ConcreteRough", new Color(0.24f, 0.26f, 0.24f), 0.04f, 0.26f);
            Material wallDarkMat = LoadOrCreateMat("Greybox_ConcreteDark", new Color(0.17f, 0.19f, 0.18f), 0.04f, 0.20f);
            Material steelMat = LoadOrCreateMat("Greybox_Steel", new Color(0.23f, 0.25f, 0.26f), 0.72f, 0.45f);
            Material darkIronMat = LoadOrCreateMat("Greybox_DarkIron", new Color(0.11f, 0.12f, 0.12f), 0.80f, 0.38f);
            Material oliveMat = LoadOrCreateMat("Greybox_SovietOlive", new Color(0.22f, 0.27f, 0.19f), 0.22f, 0.28f);
            Material crateMat = LoadOrCreateMat("Greybox_WoodCrate", new Color(0.32f, 0.23f, 0.15f), 0.06f, 0.22f);
            Material hazardMat = LoadOrCreateMat("Greybox_Hazard", new Color(0.72f, 0.52f, 0.14f), 0.08f, 0.28f);
            Material rustMat = LoadOrCreateMat("Greybox_RustPipe", new Color(0.32f, 0.18f, 0.12f), 0.65f, 0.32f);
            Material tireMat = LoadOrCreateMat("Greybox_Tire", new Color(0.08f, 0.08f, 0.08f), 0.05f, 0.18f);
            Material glassMat = LoadOrCreateMat("Greybox_CabGlass", new Color(0.14f, 0.22f, 0.24f), 0.3f, 0.85f);
            Material redEmMat = LoadOrCreateMat("Greybox_RedEmissive", new Color(0.95f, 0.16f, 0.10f), 0.1f, 0.65f, true);
            Material headlightMat = LoadOrCreateMat("Greybox_Headlight", new Color(1.0f, 0.94f, 0.72f), 0.05f, 0.9f, true);
            Material bulbEmMat = LoadOrCreateMat("Greybox_SterileBulb", new Color(0.95f, 0.90f, 0.78f), 0.05f, 0.9f, true);

            GameObject root = new GameObject("StagingLobby_Garage");

            // ===== 1. Garage Shell (14m W x 16m L x 4.8m H) =====
            Box("Floor_Bay", root.transform, new Vector3(0f, -0.25f, 0f), new Vector3(14.4f, 0.5f, 16.4f), floorMat);
            Box("Ceil_Bay", root.transform, new Vector3(0f, 5.05f, 0f), new Vector3(14.6f, 0.5f, 16.6f), wallDarkMat);
            // Split Wall_West cleanly around the recessed Personnel Airlock Chamber opening (z = -7.05..-4.65, y = 0..2.60)
            Box("Wall_West_South", root.transform, new Vector3(-7.15f, 2.4f, -7.625f), new Vector3(0.4f, 4.9f, 1.15f), wallMat);
            Box("Wall_West_North", root.transform, new Vector3(-7.15f, 2.4f, +1.775f), new Vector3(0.4f, 4.9f, 12.85f), wallMat);
            Box("Wall_West_AirlockLintel", root.transform, new Vector3(-7.15f, 3.725f, -5.85f), new Vector3(0.4f, 2.25f, 2.40f), wallMat);
            // Split Wall_East cleanly around the recessed Quartermaster booth opening (z = -3.12..-0.08, y = 0..3.12)
            Box("Wall_East_South", root.transform, new Vector3(+7.15f, 2.4f, -5.66f), new Vector3(0.4f, 4.9f, 5.08f), wallMat);
            Box("Wall_East_North", root.transform, new Vector3(+7.15f, 2.4f, +4.06f), new Vector3(0.4f, 4.9f, 8.28f), wallMat);
            Box("Wall_East_Lintel", root.transform, new Vector3(+7.15f, 3.985f, -1.60f), new Vector3(0.4f, 1.73f, 3.04f), wallMat);
            Box("Wall_South", root.transform, new Vector3(0f, 2.4f, -8.15f), new Vector3(14.4f, 4.9f, 0.4f), wallDarkMat);
            Box("Wall_North_L", root.transform, new Vector3(-4.85f, 2.4f, 8.15f), new Vector3(4.9f, 4.9f, 0.4f), wallDarkMat);
            Box("Wall_North_R", root.transform, new Vector3(+4.85f, 2.4f, 8.15f), new Vector3(4.9f, 4.9f, 0.4f), wallDarkMat);
            Box("Wall_North_Top", root.transform, new Vector3(0f, 4.25f, 8.15f), new Vector3(4.8f, 1.3f, 0.40f), wallDarkMat);

            // Corrugated Steel Bay Roll-Up Door ("EXIT TO SECTOR 01")
            GameObject rollDoor = Box("BayRollUpDoor", root.transform, new Vector3(0f, 1.85f, 7.98f), new Vector3(4.7f, 3.7f, 0.14f), steelMat);
            TagAsMetal(rollDoor);
            for (float ry = 0.35f; ry <= 3.35f; ry += 0.42f)
            {
                Box($"Corrugation_{ry:0.0}", rollDoor.transform, new Vector3(0f, (ry - 1.85f) / 3.7f, -0.58f), new Vector3(0.98f, 0.04f, 0.18f), darkIronMat, false);
            }

            CreateZText("ExitDoorStencil", root.transform, "EXIT TO SECTOR 01", new Vector3(0f, 4.22f, 7.82f), 0f, 0.09f, new Color(0.96f, 0.72f, 0.22f, 1f));

            // Concrete blast pillars, heavy ceiling steel trusses & overhead pipes
            float[] pz = { -4.2f, 1.8f, 6.2f };
            for (int i = 0; i < pz.Length; i++)
            {
                Box($"Pillar_L_{i}", root.transform, new Vector3(-6.75f, 2.4f, pz[i]), new Vector3(0.42f, 4.8f, 0.48f), wallDarkMat);
                Box($"Pillar_R_{i}", root.transform, new Vector3(+6.75f, 2.4f, pz[i]), new Vector3(0.42f, 4.8f, 0.48f), wallDarkMat);
                Box($"Truss_{i}", root.transform, new Vector3(0f, 4.55f, pz[i]), new Vector3(13.8f, 0.32f, 0.36f), darkIronMat, false);
            }

            GameObject pipeL = Cyl("OverheadPipe_L", root.transform, new Vector3(-5.8f, 4.15f, 0f), new Vector3(0.14f, 7.9f, 0.14f), Quaternion.Euler(90f, 0f, 0f), rustMat, false);
            TagAsMetal(pipeL);
            GameObject pipeR = Cyl("OverheadPipe_R", root.transform, new Vector3(+5.8f, 4.15f, 0f), new Vector3(0.14f, 7.9f, 0.14f), Quaternion.Euler(90f, 0f, 0f), rustMat, false);
            TagAsMetal(pipeR);

            // Faded yellow painted loading bay lines cleanly proud of floor (zero Z-fighting!)
            Box("BayLine_L", root.transform, new Vector3(-2.15f, 0.012f, 0.2f), new Vector3(0.14f, 0.006f, 12.8f), hazardMat, false);
            Box("BayLine_R", root.transform, new Vector3(+2.15f, 0.012f, 0.2f), new Vector3(0.14f, 0.006f, 12.8f), hazardMat, false);
            Box("BoardingZone_Pad", root.transform, new Vector3(0f, 0.014f, -1.6f), new Vector3(3.4f, 0.006f, 2.6f), hazardMat, false);

            // ===== 2. Parked Ural/ZiL Canopy Truck (cab north toward EXIT, open tailgate south toward player!) =====
            SovietTruckIntro truck = BombAndTruckVisualBuilder.BuildSovietTruck(
                root.transform, null, null, oliveMat, darkIronMat, steelMat, tireMat, glassMat, headlightMat, redEmMat, hazardMat, crateMat, parkedInLobbyMode: true);
            truck.SetParkedInLobby(new Vector3(0f, 0f, 2.2f), 180f);

            // ===== 3. Bay Roll-Up Deploy Controller (driven by Truck Cab Driver Dispatch — replaces old lever bollard!) =====
            GameObject deployRoot = new GameObject("BayDeployController");
            deployRoot.transform.SetParent(root.transform, false);
            deployRoot.transform.position = new Vector3(0f, 0f, 7.2f);
            LobbyDeployStation deployStation = deployRoot.AddComponent<LobbyDeployStation>();
            deployStation.Configure(null, null, null, rollDoor.transform, "Phase1_GreyboxTest");
            TruckDriverNPC truckDriver = truck.GetComponentInChildren<TruckDriverNPC>(true);
            CabDividerGate cabDivider = truck.GetComponentInChildren<CabDividerGate>(true);
            TruckDriverInteractable driverInteract = truck.GetComponentInChildren<TruckDriverInteractable>(true);

            // ===== 4. Contract Manifest Board (North-East wall — LIVE 3-Run Quota, Modifier, Wallet & Deadline Lamp!) =====
            GameObject board = new GameObject("ContractManifestBoard");
            board.transform.SetParent(root.transform, false);
            board.transform.position = new Vector3(6.88f, 2.75f, 3.0f);
            board.transform.rotation = Quaternion.Euler(0f, 90f, -1.6f); // slight human mount imperfection!
            Box("BoardBack", board.transform, Vector3.zero, new Vector3(3.4f, 2.15f, 0.12f), darkIronMat, true);

            GameObject manifestGo = new GameObject("ContractManifestText");
            manifestGo.transform.SetParent(board.transform, false);
            manifestGo.transform.localPosition = new Vector3(0f, 0.42f, -0.08f);
            TextMesh manifestBoardText = manifestGo.AddComponent<TextMesh>();
            manifestBoardText.text = "CYCLE 01  |  RUN 1/3  (3 RUNS LEFT)\nQUOTA: 0 / 650 ₽\nMODIFIER: [NONE]\nWALLET: 250 ₽   |   CREW READY: 1/1";
            manifestBoardText.characterSize = 0.036f;
            manifestBoardText.fontSize = 36;
            manifestBoardText.anchor = TextAnchor.MiddleCenter;
            manifestBoardText.alignment = TextAlignment.Center;
            manifestBoardText.color = new Color(0.96f, 0.72f, 0.22f, 1f);

            // Pulsing Final Run Deadline Lamp beside Manifest Board!
            GameObject dlLampObj = Box("DeadlineWarningLamp", board.transform, new Vector3(-1.42f, 0.78f, -0.10f), new Vector3(0.24f, 0.24f, 0.10f), redEmMat, false);
            Renderer deadlineLampRend = dlLampObj.GetComponent<Renderer>();
            GameObject dlLightGo = new GameObject("DeadlineWarningLight");
            dlLightGo.transform.SetParent(board.transform, false);
            dlLightGo.transform.localPosition = new Vector3(-1.42f, 0.78f, -0.45f);
            Light deadlineLight = dlLightGo.AddComponent<Light>();
            deadlineLight.type = LightType.Point;
            deadlineLight.color = new Color(1.0f, 0.22f, 0.10f, 1f);
            deadlineLight.intensity = 0.4f;
            deadlineLight.range = 4.2f;
            deadlineLight.shadows = LightShadows.None;

            var crewLamps = new Renderer[4];
            for (int i = 0; i < 4; i++)
            {
                float x = -0.96f + i * 0.64f;
                GameObject pip = Box($"CrewLamp_{i}", board.transform, new Vector3(x, -0.34f, -0.08f), new Vector3(0.24f, 0.24f, 0.05f), hazardMat, false).GetComponent<Renderer>().gameObject;
                crewLamps[i] = pip.GetComponent<Renderer>();
                CreateZText($"CrewNum_{i}", board.transform, $"0{i + 1}", new Vector3(x, -0.66f, -0.08f), 0f, 0.048f, new Color(0.92f, 0.92f, 0.88f, 1f));
            }

            // ===== 4B. Quartermaster Store Cage & Angry Russian Man NPC (East Wall, cozy golden-amber focal point!) =====
            (QuartermasterNPC qmNpc, QuartermasterCounterInteractable qmInteract, Transform traySpawn, TextMesh rublesText) = BuildQuartermasterBooth(
                root.transform, wallDarkMat, steelMat, darkIronMat, oliveMat, crateMat, hazardMat, rustMat, redEmMat, bulbEmMat);

            // ===== 4C. FORTUNA-7 Soviet Mechanical Gambling Cabinet (bolted onto crooked crate right beside Quartermaster!) =====
            BuildFortunaSlotMachine(root.transform, new Vector3(5.96f, 0f, -3.68f), -97.5f, qmNpc, crateMat, oliveMat, hazardMat, darkIronMat, steelMat, rustMat, redEmMat, glassMat);

            // ===== 5. Simulated Mirror & Locker Customization Station (West Wall!) =====
            (MirrorCameraController mirrorCtrl, Renderer mirrorSurfaceRend, CustomizationStationInteractable customStation, Transform standSpot) = BuildMirrorLockerStation(
                root.transform, wallDarkMat, steelMat, darkIronMat, oliveMat, hazardMat, bulbEmMat);

            // ===== 6. Supply Racks, Imperfect Crates & Non-Blocking Micro-Clutter (verified 0 kick-light blockers!) =====
            BuildSimpleRack(root.transform, "LobbyRack_NW", new Vector3(-5.24f, 0f, 5.18f), +2.6f, darkIronMat, steelMat, crateMat, hazardMat);
            BuildSimpleRack(root.transform, "LobbyRack_NE", new Vector3(+5.18f, 0f, 5.26f), -2.2f, darkIronMat, steelMat, crateMat, hazardMat);
            GameObject crateSw = Box("LobbyCrate_SW", root.transform, new Vector3(-3.26f, 0.45f, -7.22f), new Vector3(1.2f, 0.9f, 1.1f), crateMat);
            crateSw.transform.localRotation = Quaternion.Euler(0f, 11.5f, 0f);
            GameObject crateSe = Box("LobbyCrate_SE", root.transform, new Vector3(+5.24f, 0.45f, -6.16f), new Vector3(1.4f, 0.9f, 1.2f), crateMat);
            crateSe.transform.localRotation = Quaternion.Euler(0f, -13.5f, 0f);
            // Secondary stacked small crate on SW crate (twisted human placement!)
            GameObject crateSwTop = Box("LobbyCrate_SW_Top", root.transform, new Vector3(-3.18f, 1.12f, -7.18f), new Vector3(0.68f, 0.44f, 0.62f), oliveMat);
            crateSwTop.transform.localRotation = Quaternion.Euler(0f, -16f, 0f);
            BuildLobbyMicroClutter(root.transform, crateMat, darkIronMat, steelMat, hazardMat, rustMat, redEmMat, oliveMat);
            ApplyDeterministicTintVariance(root.transform, 1984);

            // ===== 6B. Recessed Personnel Airlock Chamber (2.6m W x 2.2m D x 2.6m H, beside Mirror Locker!) =====
            (Transform airDoorL, Transform airDoorR, Renderer airLampRend, Light airLampLight, Transform airSteamTip, Vector3 spawnPad0) =
                BuildPersonnelAirlockChamber(root.transform, floorMat, wallDarkMat, steelMat, darkIronMat, rustMat, hazardMat);

            // ===== 7. Player + LocalPlayerBody Mirror Avatar (Layer 9) + PlayerFirstPersonArms (Layer 10) =====
            GameObject playerObj = new GameObject("Player_Lobby");
            playerObj.tag = "Player";
            playerObj.transform.SetPositionAndRotation(spawnPad0, Quaternion.Euler(0f, 76f, 0f)); // unobstructed reveal straight to Quartermaster + Truck ramp!
            CharacterController cc = playerObj.AddComponent<CharacterController>();
            cc.radius = 0.43f;
            cc.height = 1.60f;
            cc.stepOffset = 0.28f;
            cc.slopeLimit = 42f;
            cc.center = new Vector3(0f, 0.80f, 0f);

            KlaxonInputReader reader = playerObj.AddComponent<KlaxonInputReader>();
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (inputAsset != null) reader.SetInputActionAsset(inputAsset);
            PlayerInventory inv = playerObj.AddComponent<PlayerInventory>();

            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.transform.SetParent(playerObj.transform, false);
            camObj.transform.localPosition = new Vector3(0f, 1.32f, 0f);
            Camera cam = camObj.AddComponent<Camera>();
            cam.nearClipPlane = 0.08f;
            cam.fieldOfView = 82f;
            cam.allowHDR = true;
            cam.cullingMask &= ~(1 << KlaxonLayers.LocalPlayerBody);
            var urpCam = camObj.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.dithering = true;
            urpCam.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camObj.AddComponent<AudioListener>();

            KlaxonLayers.SetLayerRecursive(playerObj, KlaxonLayers.Player);
            GreyboxPlayerArms arms = playerObj.AddComponent<GreyboxPlayerArms>();
            arms.SetCamera(cam);
            GreyboxPlayerController player = playerObj.AddComponent<GreyboxPlayerController>();
            player.SetReferences(null, null, null, cam, reader, arms, inv);
            Phase1GreyboxSceneBuilder.AttachMirrorAvatar(player, cam);
            arms.EnforceArmsLayer();
            mirrorCtrl.Configure(mirrorCtrl.MirrorCamera, mirrorSurfaceRend, mirrorCtrl.MirrorCamera.targetTexture, player.transform, 5.5f);

            // ===== 8. BunkerLightManager (max 2 hero shadow SpotLights + 1 flashlight = 3!) + 4 Functional Light Zones =====
            new GameObject("BunkerLightManager").AddComponent<BunkerLightManager>();
            // Hero Shadow Spot #1: Mirror/Locker Station (color-accurate neutral-warm 4200K!)
            CreateOverheadSpot(root.transform, new Vector3(-5.05f, 4.35f, -1.55f), new Color(1.0f, 0.96f, 0.90f, 1f), 42f, 9.0f, 70f, bulbEmMat, darkIronMat, 1101, shadowCandidate: true);
            // Zero-text-wall Constructivist painted stencils (slight human tilt imperfection!)
            TextMesh stGear = CreateZText("Stencil_Gear", root.transform, "SUITS // LOCKERS", new Vector3(-6.84f, 2.78f, -1.55f), 270f, 0.046f, new Color(1.0f, 0.66f, 0.17f, 1f));
            stGear.transform.localRotation = Quaternion.Euler(0f, 270f, 2.2f);
            TextMesh stStore = CreateZText("Stencil_Store", root.transform, "СКЛАД // SUPPLY", new Vector3(6.84f, 3.38f, -1.60f), 90f, 0.046f, new Color(1.0f, 0.66f, 0.17f, 1f));
            stStore.transform.localRotation = Quaternion.Euler(0f, 90f, -2.6f);
            TextMesh cargoFloor = CreateZText("Stencil_Cargo", root.transform, "GEAR CRATE", new Vector3(-1.82f, 0.02f, -1.90f), 0f, 0.036f, new Color(0.29f, 1.0f, 0.60f, 1f));
            cargoFloor.transform.localRotation = Quaternion.Euler(90f, 3.5f, 0f);
            TextMesh deployFloor = CreateZText("Stencil_Deploy", root.transform, "BOARD TRUCK ->", new Vector3(0f, 0.02f, -3.45f), 0f, 0.052f, new Color(1.0f, 0.66f, 0.17f, 1f));
            deployFloor.transform.localRotation = Quaternion.Euler(90f, -1.8f, 0f);

            // Hero Shadow Spot #2: Swinging overhead central pendant lamp casting live moving shadows across the floor!
            GameObject heroPendant = CreateOverheadSpot(root.transform, new Vector3(0f, 4.38f, -1.0f), new Color(1.0f, 0.91f, 0.78f, 1f), 54f, 12.0f, 76f, bulbEmMat, darkIronMat, 1102, shadowCandidate: true);
            if (heroPendant != null)
            {
                AmbientSwayProp sway = heroPendant.AddComponent<AmbientSwayProp>();
                sway.ConfigureSway(2.8f, 0.28f, 0.4f);
            }

            // Zone A: 3 Broad Warm Tungsten-Sodium Ceiling Strips (slightly uneven drop heights ±0.07m for lived-in garage!)
            Color warmStrip = new Color(1.0f, 0.84f, 0.64f, 1f);
            CreateCeilingStrip(root.transform, new Vector3(-2.6f, 4.36f, -4.4f), warmStrip, 18f, 13.5f, bulbEmMat, darkIronMat);
            CreateCeilingStrip(root.transform, new Vector3(+2.6f, 4.46f, -4.4f), warmStrip, 18f, 13.5f, bulbEmMat, darkIronMat);
            CreateCeilingStrip(root.transform, new Vector3(0f, 4.39f, 4.2f), warmStrip, 20f, 14.0f, bulbEmMat, darkIronMat);

            // Zone B: Crisp gentle Mirror Fill (intensity 4.4 so bright helmets stay rich, zero glare!)
            CreateBounceLight(root.transform, new Vector3(-5.75f, 2.05f, -1.55f), new Color(1.0f, 0.96f, 0.90f, 1f), 4.4f, 5.2f);

            // Zone D: Cool overcast blue-grey exterior spill seeping under the bay roll-up door seam!
            CreateBounceLight(root.transform, new Vector3(0f, 0.28f, 7.65f), new Color(0.54f, 0.68f, 0.80f, 1f), 7.5f, 6.8f);

            // Subtle warm-amber/slate wall kick lights (zero blockers in keep-out zone!)
            var kickPositions = new List<Vector3>
            {
                new Vector3(-6.80f, 0.40f, 2.2f),
                new Vector3(+6.80f, 0.40f, -5.2f),
                new Vector3(+6.80f, 0.40f, 4.8f),
                new Vector3(0f, 0.40f, -7.80f)
            };
            CreateKickLight(root.transform, kickPositions[0], new Color(0.42f, 0.60f, 0.74f, 1f), 6.0f, 6.0f, darkIronMat, 1201);
            CreateKickLight(root.transform, kickPositions[1], new Color(0.92f, 0.60f, 0.24f, 1f), 6.0f, 6.0f, darkIronMat, 1202);
            CreateKickLight(root.transform, kickPositions[2], new Color(0.44f, 0.66f, 0.50f, 1f), 6.0f, 6.0f, darkIronMat, 1203);
            CreateKickLight(root.transform, kickPositions[3], new Color(0.42f, 0.60f, 0.74f, 1f), 6.0f, 6.0f, darkIronMat, 1204);

            // Validate 0 props blocking kick lights (>= 1.15m forward clear)
            int blockedKicks = 0;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("LobbyRack_") && !t.name.StartsWith("LobbyCrate_")) continue;
                for (int k = 0; k < kickPositions.Count; k++)
                {
                    if (Vector3.Distance(new Vector3(t.position.x, 0f, t.position.z), new Vector3(kickPositions[k].x, 0f, kickPositions[k].z)) < 1.35f)
                        blockedKicks++;
                }
            }

            Debug.Log($"[KLAXON LobbyKickGuard] {blockedKicks} props blocking {kickPositions.Count} kick lights");

            // ===== 9. Stylized Cel-Dither (Lobby softened warm override!) + UI Toolkit Documents =====
            (StylizedLookConfigSO lookCfg, Material lookMat) = StylizedLookAssetBuilder.BuildPipelineAssets();
            GameObject atmosGo = new GameObject("BunkerAtmosphereController");
            BunkerAtmosphereController atmos = atmosGo.AddComponent<BunkerAtmosphereController>();
            atmos.ApplyZoneValues(
                1.05f, 1.05f,
                new Color(0.30f, 0.29f, 0.26f, 1f), new Color(0.30f, 0.29f, 0.26f, 1f),
                new Color(0.169f, 0.176f, 0.180f, 1f), new Color(0.169f, 0.176f, 0.180f, 1f),
                12f, 48f, 12f, 48f, 2f, 0.55f, 0.55f, 0f, 0f, 1.05f);
            StylizedLookController lookCtrl = atmosGo.AddComponent<StylizedLookController>();
            lookCtrl.SetReferences(lookCfg, lookMat);
            atmosGo.AddComponent<StagingLobbyAtmosphereOverride>();

            PanelSettings ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            UIDocument settingsDoc = MakeUiDoc("SettingsScreen_UI", ps, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SettingsUxmlPath), 50);
            SettingsScreenController settingsCtrl = settingsDoc.gameObject.AddComponent<SettingsScreenController>();
            settingsCtrl.SetReferences(settingsDoc, inputAsset);

            UIDocument pauseDoc = MakeUiDoc("PauseSummary_UI", ps, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(PauseUxmlPath), 20);
            PauseAndSummaryController pauseCtrl = pauseDoc.gameObject.AddComponent<PauseAndSummaryController>();
            pauseCtrl.SetSettingsScreen(settingsCtrl);

            UIDocument hudDoc = MakeUiDoc("KlaxonHud_UI", ps, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath), 0);
            KlaxonHudController hudCtrl = hudDoc.gameObject.AddComponent<KlaxonHudController>();
            hudCtrl.BindInventory(inv);

            UIDocument customDoc = MakeUiDoc("CustomizationScreen_UI", ps, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(CustomUxmlPath), 30);
            CustomizationScreenController customCtrl = customDoc.gameObject.AddComponent<CustomizationScreenController>();
            customCtrl.SetReferences(customDoc, catalog, player, mirrorCtrl);
            customStation.Configure(customCtrl, standSpot);

            UIDocument shopDoc = MakeUiDoc("QuartermasterShop_UI", ps, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ShopUxmlPath), 32);
            QuartermasterShopController shopCtrl = shopDoc.gameObject.AddComponent<QuartermasterShopController>();
            shopCtrl.SetReferences(shopDoc, qmNpc, traySpawn, player);
            qmInteract.Configure(shopCtrl);

            UIDocument dispatchDoc = MakeUiDoc("DriverDispatch_UI", ps, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DriverDispatchUxmlPath), 34);
            DriverDispatchController dispatchCtrl = dispatchDoc.gameObject.AddComponent<DriverDispatchController>();
            dispatchCtrl.SetReferences(dispatchDoc, truckDriver, cabDivider, deployStation, player);
            if (driverInteract != null) driverInteract.Configure(dispatchCtrl);

            // 2.8s Airlock "Suit Up & Release" intro controller (skippable via Tab / Space!)
            LobbyAirlockIntro airlockIntro = root.AddComponent<LobbyAirlockIntro>();
            airlockIntro.Configure(player, hudCtrl, catalog, airDoorL, airDoorR, airLampRend, airLampLight, airSteamTip);

            GameObject lobbyGo = new GameObject("StagingLobbyController");
            StagingLobbyController lobbyCtrl = lobbyGo.AddComponent<StagingLobbyController>();
            lobbyCtrl.SetReferences(player, hudCtrl, deployStation, customCtrl, pauseCtrl, crewLamps, pauseDoc, shopCtrl, qmNpc, rublesText, manifestBoardText, deadlineLampRend, deadlineLight);

            // FishNet scene networking (KlaxonPlayerNetBridge + CrewRitualController + Nagant + Kalinka + KlaxonLobbyNetSync + ContractCycleManager + F9 NetworkOverlay)
            playerObj.AddComponent<KlaxonPlayerNetBridge>();
            playerObj.AddComponent<CrewRitualController>();
            playerObj.AddComponent<NagantRevolverController>();
            playerObj.AddComponent<RussianJigController>();
            GameObject lobbyNetGo = new GameObject("KlaxonLobbyNetSync");
            lobbyNetGo.AddComponent<FishNet.Object.NetworkObject>();
            lobbyNetGo.AddComponent<KlaxonLobbyNetSync>();
            lobbyNetGo.AddComponent<ContractCycleManager>();
            UIDocument netDoc = MakeUiDoc("NetworkOverlay_UI", ps, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/HUD/NetworkOverlay.uxml"), 40);
            NetworkOverlayController netOverlay = netDoc.gameObject.AddComponent<NetworkOverlayController>();
            netOverlay.SetReferences(netDoc, null, null, hiddenInitially: true);

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterBuildOrder();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Built StagingLobby scene at {ScenePath} and registered build order 0..3.");
        }

        private static (Transform leftLeaf, Transform rightLeaf, Renderer lampRend, Light lampLight, Transform steamTip, Vector3 spawnPad0)
            BuildPersonnelAirlockChamber(Transform parent, Material floorMat, Material wallDarkMat, Material steelMat, Material darkIronMat, Material rustMat, Material hazardMat)
        {
            GameObject chamber = new GameObject("PersonnelAirlockChamber");
            chamber.transform.SetParent(parent, false);
            // Recessed outward west from x=-7.20..-9.50 (exact flush against Floor_Bay left edge -7.20 — zero Z-fighting!)
            Box("Airlock_Floor", chamber.transform, new Vector3(-8.35f, -0.25f, -5.85f), new Vector3(2.30f, 0.5f, 2.9f), floorMat);
            Box("Airlock_Ceil", chamber.transform, new Vector3(-8.15f, 2.75f, -5.85f), new Vector3(2.6f, 0.3f, 2.9f), wallDarkMat);
            Box("Airlock_BackWall", chamber.transform, new Vector3(-9.35f, 1.30f, -5.85f), new Vector3(0.3f, 2.7f, 2.9f), wallDarkMat);
            Box("Airlock_SideNorth", chamber.transform, new Vector3(-8.15f, 1.30f, -4.45f), new Vector3(2.5f, 2.7f, 0.25f), wallDarkMat);
            Box("Airlock_SideSouth", chamber.transform, new Vector3(-8.15f, 1.30f, -7.25f), new Vector3(2.5f, 2.7f, 0.25f), wallDarkMat);

            // 4 spaced steel floor spawn pads (zero overlap for chunky stubby EOD-7 suits; pad 0 on south-front for clear north-east garage reveal!)
            Vector3[] padPos =
            {
                new Vector3(-7.52f, 0.02f, -6.38f),
                new Vector3(-7.52f, 0.02f, -5.22f),
                new Vector3(-8.55f, 0.02f, -6.38f),
                new Vector3(-8.55f, 0.02f, -5.22f)
            };
            for (int i = 0; i < padPos.Length; i++)
            {
                Box($"SpawnPad_{i}", chamber.transform, padPos[i], new Vector3(0.76f, 0.04f, 0.76f), darkIronMat, false);
                Box($"SpawnPadRim_{i}", chamber.transform, padPos[i] + Vector3.down * 0.005f, new Vector3(0.84f, 0.02f, 0.84f), hazardMat, false);
            }

            // Heavy ribbed parting steel airlock doors (flush at x=-7.00, slide ±1.24m along Z!)
            GameObject doorL = Box("AirlockDoor_L", chamber.transform, new Vector3(-7.00f, 1.28f, -6.46f), new Vector3(0.14f, 2.56f, 1.24f), steelMat);
            GameObject doorR = Box("AirlockDoor_R", chamber.transform, new Vector3(-7.00f, 1.28f, -5.24f), new Vector3(0.14f, 2.56f, 1.24f), steelMat);
            TagAsMetal(doorL); TagAsMetal(doorR);
            for (int r = 0; r < 5; r++)
            {
                float ry = -0.36f + r * 0.18f;
                Box($"RibL_{r}", doorL.transform, new Vector3(0.55f, ry, 0f), new Vector3(0.25f, 0.04f, 0.96f), darkIronMat, false);
                Box($"RibR_{r}", doorR.transform, new Vector3(0.55f, ry, 0f), new Vector3(0.25f, 0.04f, 0.96f), darkIronMat, false);
            }
            Box("DoorFrame_Top", chamber.transform, new Vector3(-6.96f, 2.60f, -5.85f), new Vector3(0.22f, 0.14f, 2.65f), hazardMat, false);
            CreateZText("AirlockStencil", chamber.transform, "AIRLOCK 01", new Vector3(-6.82f, 2.94f, -5.85f), 270f, 0.046f, new Color(0.96f, 0.72f, 0.22f, 1f));

            // Overhead chamber lamp (amber -> green on release, LightShadows.None!)
            GameObject lampOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(lampOrb.GetComponent<Collider>());
            lampOrb.name = "AirlockStatusLamp";
            lampOrb.transform.SetParent(chamber.transform, false);
            lampOrb.transform.localPosition = new Vector3(-8.00f, 2.48f, -5.85f);
            lampOrb.transform.localScale = new Vector3(0.24f, 0.14f, 0.24f);
            Light lampLight = lampOrb.AddComponent<Light>();
            lampLight.type = LightType.Point;
            lampLight.color = new Color(0.96f, 0.56f, 0.14f, 1f);
            lampLight.intensity = 4.2f;
            lampLight.range = 4.6f;
            lampLight.shadows = LightShadows.None;

            // Vertical rusted steam pipe venting white puff on release
            GameObject pipe = Cyl("AirlockSteamPipe", chamber.transform, new Vector3(-7.32f, 1.32f, -4.74f), new Vector3(0.11f, 1.25f, 0.11f), Quaternion.identity, rustMat, false);
            TagAsMetal(pipe);
            GameObject steamTip = new GameObject("AirlockSteamTip");
            steamTip.transform.SetParent(chamber.transform, false);
            steamTip.transform.localPosition = new Vector3(-7.18f, 1.70f, -5.05f);
            steamTip.transform.localRotation = Quaternion.Euler(12f, 152f, 0f);

            return (doorL.transform, doorR.transform, lampOrb.GetComponent<Renderer>(), lampLight, steamTip.transform, padPos[0] + Vector3.up * 0.03f);
        }

        private static (MirrorCameraController mirrorCtrl, Renderer mirrorRend, CustomizationStationInteractable station, Transform standSpot) BuildMirrorLockerStation(
            Transform parent, Material wallDarkMat, Material steelMat, Material darkIronMat, Material oliveMat, Material hazardMat, Material bulbMat)
        {
            GameObject group = new GameObject("MirrorLockerStation");
            group.transform.SetParent(parent, false);
            group.transform.position = new Vector3(-6.86f, 0f, -1.55f);

            // Bank of weathered Soviet olive/slate steel crew lockers (one slightly ajar w/ spare helmet!)
            for (int i = 0; i < 3; i++)
            {
                float lz = -2.45f + i * 0.72f;
                TagAsMetal(Box($"CrewLocker_{i}", group.transform, new Vector3(0.26f, 1.0f, lz), new Vector3(0.52f, 2.0f, 0.68f), oliveMat));
                if (i == 1)
                {
                    GameObject ajarDoor = Box("AjarLockerDoor", group.transform, new Vector3(0.68f, 1.0f, lz - 0.14f), new Vector3(0.04f, 1.92f, 0.64f), steelMat, false);
                    ajarDoor.transform.localRotation = Quaternion.Euler(0f, -52f, 0f);
                    Cyl("SpareHelmet", group.transform, new Vector3(0.30f, 1.50f, lz), new Vector3(0.28f, 0.11f, 0.28f), Quaternion.identity, hazardMat, false);
                }
            }

            // Create RenderTexture RT_LobbyMirror (640x640, bilinear, no mipmaps) + KlaxonMirror.mat
            RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(MirrorRtPath);
            if (rt == null)
            {
                rt = new RenderTexture(640, 640, 16, RenderTextureFormat.ARGB32)
                {
                    name = "RT_LobbyMirror",
                    filterMode = FilterMode.Bilinear,
                    useMipMap = false,
                    autoGenerateMips = false
                };
                AssetDatabase.CreateAsset(rt, MirrorRtPath);
            }

            Material mirrorMat = AssetDatabase.LoadAssetAtPath<Material>(MirrorMatPath);
            Shader mSh = Shader.Find("Klaxon/MirrorGlass") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (mirrorMat == null)
            {
                mirrorMat = new Material(mSh);
                AssetDatabase.CreateAsset(mirrorMat, MirrorMatPath);
            }
            else mirrorMat.shader = mSh;
            mirrorMat.SetTexture("_MainTex", rt);
            mirrorMat.SetFloat("_FlipX", 1f);
            EditorUtility.SetDirty(mirrorMat);

            // Large bolted dark steel wall mirror (1.25m W x 1.65m H at eye/torso height, facing +X!)
            Box("MirrorFrame", group.transform, new Vector3(0.10f, 1.38f, 0f), new Vector3(0.14f, 1.78f, 1.38f), darkIronMat, true);
            GameObject mirrorQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(mirrorQuad.GetComponent<Collider>());
            mirrorQuad.name = "MirrorSurfaceQuad";
            mirrorQuad.transform.SetParent(group.transform, false);
            mirrorQuad.transform.localPosition = new Vector3(0.18f, 1.38f, 0f);
            mirrorQuad.transform.localRotation = Quaternion.Euler(0f, -90f, 0f); // faces +X straight out into bay!
            mirrorQuad.transform.localScale = new Vector3(1.25f, 1.65f, 1f);
            Renderer mirrorRend = mirrorQuad.GetComponent<Renderer>();
            mirrorRend.sharedMaterial = mirrorMat;

            // Dedicated MirrorCamera mounted right at the mirror plane pointing straight outward (+X), framed head-to-boots for 1.60m EOD-7!
            GameObject camGo = new GameObject("MirrorCamera");
            camGo.transform.SetParent(group.transform, false);
            camGo.transform.localPosition = new Vector3(0.24f, 0.86f, 0f);
            camGo.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            Camera mCam = camGo.AddComponent<Camera>();
            mCam.targetTexture = rt;
            mCam.nearClipPlane = 0.12f;
            mCam.farClipPlane = 18.0f;
            mCam.fieldOfView = 54f;
            mCam.allowHDR = true;
            mCam.enabled = false; // Gated automatically by MirrorCameraController!

            MirrorCameraController mCtrl = group.AddComponent<MirrorCameraController>();
            mCtrl.Configure(mCam, mirrorRend, rt, null, 5.5f);

            // Warm-neutral framing bar lamp right above mirror
            Box("MirrorLampBar", group.transform, new Vector3(0.32f, 2.38f, 0f), new Vector3(0.14f, 0.08f, 0.90f), bulbMat, false);

            // Optimal player framing spot standing in front of mirror looking straight into it (-X)
            GameObject standSpot = new GameObject("MirrorStandSpot");
            standSpot.transform.SetParent(group.transform, false);
            standSpot.transform.localPosition = new Vector3(2.34f, 0.05f, 0f);
            standSpot.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);

            BoxCollider hit = group.AddComponent<BoxCollider>();
            hit.isTrigger = true;
            hit.center = new Vector3(0.95f, 1.3f, 0f);
            hit.size = new Vector3(1.8f, 2.0f, 2.2f);
            CustomizationStationInteractable station = group.AddComponent<CustomizationStationInteractable>();
            return (mCtrl, mirrorRend, station, standSpot.transform);
        }

        private static GameObject CreateOverheadSpot(Transform parent, Vector3 pos, Color col, float intensity, float range, float angle, Material bulbMat, Material cageMat, int id, bool shadowCandidate)
        {
            GameObject root = new GameObject($"LobbySpot_{id}");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            Cyl("Collar", root.transform, Vector3.up * 0.16f, new Vector3(0.46f, 0.08f, 0.46f), Quaternion.identity, cageMat, false);
            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(root.transform, false);
            bulb.transform.localScale = new Vector3(0.24f, 0.16f, 0.24f);
            Renderer br = bulb.GetComponent<Renderer>();
            br.sharedMaterial = bulbMat;
            GameObject lGo = new GameObject("Spot");
            lGo.transform.SetParent(root.transform, false);
            lGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Light l = lGo.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.20f;
            l.shadows = LightShadows.None;
            root.AddComponent<BunkerLightFixture>().Configure(l, br, intensity, col, id, shadowCandidate, false);
            return root;
        }

        private static void CreateKickLight(Transform parent, Vector3 pos, Color col, float intensity, float range, Material cageMat, int id)
        {
            GameObject root = new GameObject($"KickLight_{id}");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            Box("Housing", root.transform, Vector3.zero, new Vector3(0.10f, 0.14f, 0.36f), cageMat, false);
            GameObject bar = Box("Bar", root.transform, Vector3.zero, new Vector3(0.12f, 0.08f, 0.28f), cageMat, false);
            Material m = LoadOrCreateMat($"Greybox_KickBar_{id}", col, 0.05f, 0.8f, true);
            m.SetColor("_EmissionColor", col * 3.0f);
            EditorUtility.SetDirty(m);
            bar.GetComponent<Renderer>().sharedMaterial = m;
            Light l = new GameObject("Pt").AddComponent<Light>();
            l.transform.SetParent(root.transform, false);
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            root.AddComponent<BunkerLightFixture>().Configure(l, bar.GetComponent<Renderer>(), intensity, col, id, false, false, true, 3.0f);
        }

        private static void CreateBounceLight(Transform parent, Vector3 pos, Color col, float intensity, float range)
        {
            Light l = new GameObject("DepotBounceFill").AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.position = pos;
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private static void CreateCeilingStrip(Transform parent, Vector3 pos, Color col, float intensity, float range, Material bulbMat, Material cageMat)
        {
            GameObject g = new GameObject("WarmCeilingStrip");
            g.transform.SetParent(parent, false);
            g.transform.position = pos;
            Box("Hood", g.transform, Vector3.up * 0.12f, new Vector3(0.46f, 0.10f, 1.85f), cageMat, false);
            Box("Tube", g.transform, Vector3.zero, new Vector3(0.28f, 0.06f, 1.68f), bulbMat, false);
            Light l = g.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        private static (QuartermasterNPC npc, QuartermasterCounterInteractable interact, Transform traySpawn, TextMesh rublesText) BuildQuartermasterBooth(
            Transform parent, Material wallDarkMat, Material steelMat, Material darkIronMat, Material oliveMat, Material crateMat, Material hazardMat, Material rustMat, Material redEmMat, Material bulbMat)
        {
            GameObject booth = new GameObject("QuartermasterBooth_Sklad");
            booth.transform.SetParent(parent, false);
            booth.transform.position = new Vector3(6.85f, 0f, -1.6f);
            booth.transform.rotation = Quaternion.Euler(0f, -90f, 0f); // local +Z points West (-X) straight toward bay & mirror!

            // Recessed steel/concrete booth walls, back wall & roof
            Box("Booth_BackWall", booth.transform, new Vector3(0f, 1.65f, -1.25f), new Vector3(3.4f, 3.3f, 0.20f), wallDarkMat);
            Box("Booth_SideL", booth.transform, new Vector3(-1.62f, 1.65f, -0.45f), new Vector3(0.20f, 3.3f, 1.75f), wallDarkMat);
            Box("Booth_SideR", booth.transform, new Vector3(+1.62f, 1.65f, -0.45f), new Vector3(0.20f, 3.3f, 1.75f), wallDarkMat);
            Box("Booth_Roof", booth.transform, new Vector3(0f, 3.22f, -0.40f), new Vector3(3.55f, 0.20f, 1.95f), darkIronMat);

            // Waist-high scratched steel/wood counter + recessed metal Delivery Tray on player side (+Z)
            TagAsMetal(Box("Counter_Base", booth.transform, new Vector3(0f, 0.50f, 0.36f), new Vector3(3.15f, 1.0f, 0.52f), steelMat));
            Box("Counter_TopWood", booth.transform, new Vector3(0f, 1.02f, 0.36f), new Vector3(3.25f, 0.08f, 0.64f), crateMat);
            TagAsMetal(Box("DeliveryTray_Base", booth.transform, new Vector3(-0.72f, 1.07f, 0.54f), new Vector3(0.84f, 0.03f, 0.44f), darkIronMat));
            TagAsMetal(Box("DeliveryTray_LipF", booth.transform, new Vector3(-0.72f, 1.11f, 0.74f), new Vector3(0.84f, 0.08f, 0.04f), steelMat));
            GameObject traySpawn = new GameObject("DeliveryTraySpawn");
            traySpawn.transform.SetParent(booth.transform, false);
            traySpawn.transform.localPosition = new Vector3(-0.72f, 1.14f, 0.52f);

            // Wire-mesh security bars across upper opening leaving a clear pass-through slot (~0.95m W x 0.48m H)!
            for (float bx = -1.42f; bx <= 1.42f; bx += 0.28f)
            {
                bool inSlot = bx > -0.50f && bx < 0.50f;
                float barH = inSlot ? 1.05f : 1.78f;
                float barY = inSlot ? 2.18f : 1.96f;
                TagAsMetal(Box($"GrilleBar_{bx:0.0}", booth.transform, new Vector3(bx, barY, 0.38f), new Vector3(0.032f, barH, 0.032f), darkIronMat, false));
            }

            Box("GrilleHeader", booth.transform, new Vector3(0f, 2.75f, 0.42f), new Vector3(3.25f, 0.14f, 0.14f), darkIronMat, false);
            // Slightly crooked Soviet stencil sign ("СКЛАД / QUARTERMASTER")
            GameObject sign = new GameObject("SkladHeaderSign");
            sign.transform.SetParent(booth.transform, false);
            sign.transform.localPosition = new Vector3(0f, 3.04f, 0.58f);
            sign.transform.localRotation = Quaternion.Euler(0f, 0f, -2.2f);
            Box("SignBoard", sign.transform, Vector3.zero, new Vector3(2.85f, 0.46f, 0.08f), rustMat, false);
            CreateZText("SignText", sign.transform, "СКЛАД // QUARTERMASTER", new Vector3(0f, 0f, 0.06f), 180f, 0.036f, new Color(1.0f, 0.84f, 0.40f, 1f));

            // Diegetic balance board beside window ("CASH: 250₽", slightly crooked!)
            GameObject rbBoard = Box("RublesBoard", booth.transform, new Vector3(1.12f, 1.85f, 0.48f), new Vector3(0.95f, 0.36f, 0.06f), darkIronMat, false);
            rbBoard.transform.localRotation = Quaternion.Euler(0f, 0f, 2.3f);
            TextMesh rublesText = CreateZTextMesh("RublesBoardText", booth.transform, $"CASH: {CrewWalletPersistence.Balance}₽", new Vector3(1.12f, 1.85f, 0.53f), 180f, 0.030f, new Color(0.45f, 0.96f, 0.50f, 1f));
            rublesText.transform.localRotation = Quaternion.Euler(0f, 180f, -2.3f);

            // Back-wall dressing: stacked ammo crates, dusty binders, pegboard, blinking tube radio
            Box("Pegboard", booth.transform, new Vector3(0f, 1.92f, -1.12f), new Vector3(2.2f, 1.15f, 0.05f), darkIronMat, false);
            Box("ToolSilhouetteA", booth.transform, new Vector3(-0.65f, 1.95f, -1.07f), new Vector3(0.10f, 0.48f, 0.04f), steelMat, false);
            Box("ToolSilhouetteB", booth.transform, new Vector3(-0.42f, 1.90f, -1.07f), new Vector3(0.28f, 0.14f, 0.04f), steelMat, false);
            Box("BackCrateA", booth.transform, new Vector3(-1.05f, 1.24f, -0.82f), new Vector3(0.70f, 0.48f, 0.48f), oliveMat, false);
            Box("BackBinderA", booth.transform, new Vector3(0.96f, 1.18f, -0.88f), new Vector3(0.10f, 0.32f, 0.24f), rustMat, false).transform.localRotation = Quaternion.Euler(0f, 6f, -4f);
            Box("BackBinderB", booth.transform, new Vector3(1.10f, 1.18f, -0.88f), new Vector3(0.10f, 0.32f, 0.24f), hazardMat, false).transform.localRotation = Quaternion.Euler(0f, -4f, 0f);
            GameObject tRadio = Box("TubeRadio", booth.transform, new Vector3(0.95f, 1.14f, 0.18f), new Vector3(0.32f, 0.22f, 0.20f), oliveMat, false);
            tRadio.transform.localRotation = Quaternion.Euler(0f, -11f, 0f);
            Box("RadioDial", tRadio.transform, new Vector3(0f, 0.09f, 0.54f), new Vector3(0.50f, 0.36f, 0.10f), redEmMat, false);
            // Chipped enamel coffee mug & crooked ashtray on the clerk's counter!
            Cyl("ClerkCoffeeMug", booth.transform, new Vector3(0.48f, 1.12f, 0.22f), new Vector3(0.085f, 0.055f, 0.085f), Quaternion.Euler(0f, 19f, 0f), steelMat, false);
            Box("ClerkMugHandle", booth.transform, new Vector3(0.535f, 1.12f, 0.22f), new Vector3(0.03f, 0.06f, 0.02f), steelMat, false);
            Cyl("ClerkAshtray", booth.transform, new Vector3(0.30f, 1.075f, 0.26f), new Vector3(0.11f, 0.018f, 0.11f), Quaternion.identity, darkIronMat, false);

            // Warm golden-amber desk lamp lighting the grumpy clerk's face, mustache & counter!
            GameObject lamp = new GameObject("QuartermasterDeskLamp");
            lamp.transform.SetParent(booth.transform, false);
            lamp.transform.localPosition = new Vector3(0.54f, 1.56f, 0.12f);
            Box("LampShade", lamp.transform, Vector3.up * 0.12f, new Vector3(0.26f, 0.12f, 0.26f), oliveMat, false);
            Light dLight = lamp.AddComponent<Light>();
            dLight.type = LightType.Point;
            dLight.color = new Color(1.0f, 0.72f, 0.32f, 1f);
            dLight.intensity = 9.5f;
            dLight.range = 6.2f;
            dLight.shadows = LightShadows.None;

            // Warm red-amber overhead sign glow drawing players immediately across the room
            Light signGlow = new GameObject("SkladSignGlow").AddComponent<Light>();
            signGlow.transform.SetParent(booth.transform, false);
            signGlow.transform.localPosition = new Vector3(0f, 2.85f, 0.95f);
            signGlow.type = LightType.Point;
            signGlow.color = new Color(1.0f, 0.44f, 0.20f, 1f);
            signGlow.intensity = 7.5f;
            signGlow.range = 6.8f;
            signGlow.shadows = LightShadows.None;

            // ===== ANGRY RUSSIAN MAN NPC RIG (placeholder-ready, easy swap for sculpted human model later!) =====
            Material skinMat = LoadOrCreateMat("Clerk_Skin", new Color(0.76f, 0.58f, 0.46f), 0.04f, 0.25f);
            Material sweaterMat = LoadOrCreateMat("Clerk_Sweater", new Color(0.28f, 0.24f, 0.20f), 0.02f, 0.15f);
            Material apronMat = LoadOrCreateMat("Clerk_Apron", new Color(0.24f, 0.26f, 0.18f), 0.05f, 0.20f);
            Material hairMat = LoadOrCreateMat("Clerk_Hair", new Color(0.22f, 0.20f, 0.18f), 0.05f, 0.15f);

            GameObject clerkRoot = new GameObject("Quartermaster_AngryRussianMan");
            clerkRoot.transform.SetParent(booth.transform, false);
            clerkRoot.transform.localPosition = new Vector3(-0.08f, 0f, -0.34f);

            GameObject torso = new GameObject("UpperTorsoPivot");
            torso.transform.SetParent(clerkRoot.transform, false);
            Box("Torso_Sweater", torso.transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.62f, 0.64f, 0.36f), sweaterMat, false);
            Box("Apron_Front", torso.transform, new Vector3(0f, 1.06f, 0.19f), new Vector3(0.46f, 0.62f, 0.04f), apronMat, false);

            GameObject head = new GameObject("HeadPivot");
            head.transform.SetParent(torso.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.58f, 0.04f);
            Box("Head_Jaw", head.transform, Vector3.zero, new Vector3(0.28f, 0.32f, 0.26f), skinMat, false);
            // Ushanka fur cap pulled low
            Box("Ushanka_Crown", head.transform, new Vector3(0f, 0.17f, -0.01f), new Vector3(0.32f, 0.16f, 0.30f), darkIronMat, false);
            Box("Ushanka_EarL", head.transform, new Vector3(-0.17f, 0.06f, 0f), new Vector3(0.06f, 0.22f, 0.22f), darkIronMat, false);
            Box("Ushanka_EarR", head.transform, new Vector3(+0.17f, 0.06f, 0f), new Vector3(0.06f, 0.22f, 0.22f), darkIronMat, false);
            Box("Ushanka_Badge", head.transform, new Vector3(0f, 0.16f, 0.15f), new Vector3(0.06f, 0.06f, 0.02f), redEmMat, false);
            // Heavy furrowed scowling eyebrows + bushy mustache + nose!
            Box("Brow_L", head.transform, new Vector3(-0.07f, 0.06f, 0.14f), new Vector3(0.10f, 0.032f, 0.03f), hairMat, false).transform.localRotation = Quaternion.Euler(0f, 0f, -18f);
            Box("Brow_R", head.transform, new Vector3(+0.07f, 0.06f, 0.14f), new Vector3(0.10f, 0.032f, 0.03f), hairMat, false).transform.localRotation = Quaternion.Euler(0f, 0f, +18f);
            Box("Nose", head.transform, new Vector3(0f, 0.00f, 0.15f), new Vector3(0.06f, 0.07f, 0.06f), skinMat, false);
            Box("BushyMustache", head.transform, new Vector3(0f, -0.07f, 0.145f), new Vector3(0.20f, 0.065f, 0.045f), hairMat, false);

            GameObject armL = new GameObject("LeftArmPivot");
            armL.transform.SetParent(torso.transform, false);
            armL.transform.localPosition = new Vector3(-0.37f, 1.32f, 0.04f);
            Box("ArmL_Mesh", armL.transform, new Vector3(0f, -0.22f, 0.18f), new Vector3(0.16f, 0.16f, 0.42f), sweaterMat, false);
            Box("FistL", armL.transform, new Vector3(0f, -0.24f, 0.42f), Vector3.one * 0.12f, skinMat, false);

            GameObject armR = new GameObject("RightArmPivot");
            armR.transform.SetParent(torso.transform, false);
            armR.transform.localPosition = new Vector3(+0.37f, 1.32f, 0.04f);
            Box("ArmR_Mesh", armR.transform, new Vector3(0f, -0.22f, 0.18f), new Vector3(0.16f, 0.16f, 0.42f), sweaterMat, false);
            Box("FistR", armR.transform, new Vector3(0f, -0.24f, 0.42f), Vector3.one * 0.12f, skinMat, false);

            QuartermasterNPC npc = clerkRoot.AddComponent<QuartermasterNPC>();
            npc.ConfigureRig(torso.transform, head.transform, armR.transform, armL.transform, head.transform);

            // Interact trigger on counter window
            GameObject trigGo = new GameObject("QuartermasterInteractZone");
            trigGo.transform.SetParent(booth.transform, false);
            trigGo.transform.localPosition = new Vector3(0f, 1.32f, 0.56f);
            BoxCollider ic = trigGo.AddComponent<BoxCollider>();
            ic.isTrigger = true;
            ic.size = new Vector3(2.8f, 1.6f, 0.9f);
            QuartermasterCounterInteractable interact = trigGo.AddComponent<QuartermasterCounterInteractable>();

            return (npc, interact, traySpawn.transform, rublesText);
        }

        private static TextMesh CreateZTextMesh(string name, Transform parent, string text, Vector3 localPos, float rotY, float charSize, Color col)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 48;
            tm.characterSize = charSize;
            tm.color = col;
            Shader zSh = Shader.Find("Klaxon/DepthTestedText");
            if (zSh != null && tm.font != null && tm.font.material != null)
            {
                string whiteMatPath = $"{MaterialsDir}/KlaxonWhiteZText.mat";
                Material m = AssetDatabase.LoadAssetAtPath<Material>(whiteMatPath);
                if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
            }

            return tm;
        }

        private static void BuildFortunaSlotMachine(
            Transform parent, Vector3 worldPos, float yawDeg, QuartermasterNPC clerkNpc,
            Material crateMat, Material oliveMat, Material hazardMat, Material darkIronMat, Material steelMat, Material rustMat, Material redEmMat, Material glassMat)
        {
            Material mustardMat = LoadOrCreateMat("Fortuna_MustardEnamel", new Color(0.68f, 0.50f, 0.18f), 0.34f, 0.36f);
            Material creamPaperMat = LoadOrCreateMat("Fortuna_CreamPaper", new Color(0.84f, 0.79f, 0.66f), 0.04f, 0.16f);

            GameObject root = new GameObject("Fortuna7_SlotMachine");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDeg, 0f));

            // Bolted onto a crooked heavy wooden crate plinth (~0.34m high)
            GameObject plinth = Box("Fortuna_CratePlinth", root.transform, new Vector3(0f, 0.17f, 0f), new Vector3(0.84f, 0.34f, 0.72f), crateMat, true);
            plinth.transform.localRotation = Quaternion.Euler(0f, -4.5f, 0f);

            // Boxy vintage Soviet metal cabinet (0.75m W x 1.42m H x 0.64m D, total height ~1.76m!)
            GameObject cab = Box("Fortuna_Cabinet", root.transform, new Vector3(0f, 1.05f, 0f), new Vector3(0.75f, 1.42f, 0.64f), mustardMat, true);
            TagAsMetal(cab);
            Box("Fortuna_SideTrimL", root.transform, new Vector3(-0.385f, 1.05f, 0.02f), new Vector3(0.03f, 1.44f, 0.66f), oliveMat, false);
            Box("Fortuna_SideTrimR", root.transform, new Vector3(+0.385f, 1.05f, 0.02f), new Vector3(0.03f, 1.44f, 0.66f), oliveMat, false);
            Box("Fortuna_TopHood", root.transform, new Vector3(0f, 1.79f, 0.04f), new Vector3(0.80f, 0.10f, 0.70f), darkIronMat, false);

            // Slightly crooked "FORTUNA-7" stencil header board + glowing status lamp
            GameObject header = new GameObject("Fortuna_HeaderSign");
            header.transform.SetParent(root.transform, false);
            header.transform.localPosition = new Vector3(0f, 1.62f, 0.34f);
            header.transform.localRotation = Quaternion.Euler(0f, 0f, 2.4f);
            Box("HeaderPlate", header.transform, Vector3.zero, new Vector3(0.68f, 0.22f, 0.04f), darkIronMat, false);
            CreateZText("FortunaTitle", header.transform, "FORTUNA-7", new Vector3(0f, 0.01f, 0.03f), 180f, 0.030f, new Color(0.96f, 0.72f, 0.20f, 1f));

            GameObject statusLamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(statusLamp.GetComponent<Collider>());
            statusLamp.name = "Fortuna_StatusLamp";
            statusLamp.transform.SetParent(root.transform, false);
            statusLamp.transform.localPosition = new Vector3(0f, 1.90f, 0.14f);
            statusLamp.transform.localScale = new Vector3(0.16f, 0.14f, 0.16f);
            statusLamp.GetComponent<Renderer>().sharedMaterial = redEmMat;

            // Recessed dark reel bay + 3 physical rotating 3D cylindrical drums!
            Box("ReelBay_Back", root.transform, new Vector3(0f, 1.24f, 0.26f), new Vector3(0.62f, 0.34f, 0.16f), darkIronMat, false);
            var drums = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                float rx = (i - 1) * 0.185f;
                GameObject cyl = Cyl($"Fortuna_Reel_{i}", root.transform, new Vector3(rx, 1.24f, 0.23f), new Vector3(0.24f, 0.078f, 0.24f), Quaternion.Euler(i * 60f, 0f, 90f), creamPaperMat, false);
                drums[i] = cyl.transform;
            }

            // Thin brass center payline wire + scratched glass window frame
            Box("PaylineWire", root.transform, new Vector3(0f, 1.24f, 0.365f), new Vector3(0.58f, 0.012f, 0.010f), redEmMat, false);
            Box("GlassWindow_Top", root.transform, new Vector3(0f, 1.42f, 0.34f), new Vector3(0.64f, 0.035f, 0.05f), steelMat, false);
            Box("GlassWindow_Bot", root.transform, new Vector3(0f, 1.06f, 0.34f), new Vector3(0.64f, 0.035f, 0.05f), steelMat, false);

            // Warm incandescent reel backlight (LightShadows.None — 0 shadow map cost!)
            GameObject blGo = new GameObject("Fortuna_ReelBacklight");
            blGo.transform.SetParent(root.transform, false);
            blGo.transform.localPosition = new Vector3(0f, 1.32f, 0.44f);
            Light backlight = blGo.AddComponent<Light>();
            backlight.type = LightType.Point;
            backlight.color = new Color(1.0f, 0.78f, 0.38f, 1f);
            backlight.intensity = 2.6f;
            backlight.range = 3.2f;
            backlight.shadows = LightShadows.None;

            // Diegetic digital/stamped bet & payout readout + payout legend plaque
            Box("ReadoutPlate", root.transform, new Vector3(0.11f, 0.90f, 0.34f), new Vector3(0.36f, 0.18f, 0.03f), darkIronMat, false);
            TextMesh readout = CreateZTextMesh("FortunaReadout", root.transform, "BET 50₽\nREADY", new Vector3(0.11f, 0.90f, 0.365f), 180f, 0.018f, new Color(0.96f, 0.84f, 0.42f, 1f));
            CreateZText("PayoutHint", root.transform, "2x=1.5x  3★=10x  3☠=BOOM", new Vector3(0f, 1.475f, 0.345f), 180f, 0.0115f, new Color(0.90f, 0.86f, 0.72f, 1f));

            // Dispenser coin & prize chute at lower front
            TagAsMetal(Box("DispenserChute_Tray", root.transform, new Vector3(0f, 0.56f, 0.37f), new Vector3(0.56f, 0.04f, 0.22f), steelMat, false));
            Box("DispenserChute_Back", root.transform, new Vector3(0f, 0.66f, 0.33f), new Vector3(0.52f, 0.20f, 0.04f), darkIronMat, false);
            GameObject chuteSpawn = new GameObject("ChuteSpawnPoint");
            chuteSpawn.transform.SetParent(root.transform, false);
            chuteSpawn.transform.localPosition = new Vector3(0f, 0.68f, 0.52f);

            GameObject smokePt = new GameObject("SmokeOrigin");
            smokePt.transform.SetParent(root.transform, false);
            smokePt.transform.localPosition = new Vector3(0f, 1.24f, 0.42f);

            // Chunky right-side mechanical pull lever with red bakelite ball knob!
            GameObject leverPivot = new GameObject("Fortuna_LeverPivot");
            leverPivot.transform.SetParent(root.transform, false);
            leverPivot.transform.localPosition = new Vector3(0.41f, 1.06f, 0.04f);
            Cyl("LeverHub", leverPivot.transform, Vector3.zero, new Vector3(0.11f, 0.05f, 0.11f), Quaternion.Euler(0f, 0f, 90f), darkIronMat, false);
            Cyl("LeverArm", leverPivot.transform, new Vector3(0.05f, 0.24f, 0.04f), new Vector3(0.032f, 0.26f, 0.032f), Quaternion.Euler(10f, 0f, -6f), steelMat, false);
            GameObject knob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(knob.GetComponent<Collider>());
            knob.name = "LeverRedKnob";
            knob.transform.SetParent(leverPivot.transform, false);
            knob.transform.localPosition = new Vector3(0.08f, 0.51f, 0.09f);
            knob.transform.localScale = Vector3.one * 0.115f;
            knob.GetComponent<Renderer>().sharedMaterial = redEmMat;

            // Main pull interactable trigger on cabinet front + lever
            BoxCollider pullTrigger = root.AddComponent<BoxCollider>();
            pullTrigger.isTrigger = true;
            pullTrigger.center = new Vector3(0.08f, 1.18f, 0.36f);
            pullTrigger.size = new Vector3(0.86f, 1.05f, 0.52f);
            FortunaSlotMachine slot = root.AddComponent<FortunaSlotMachine>();
            slot.Configure(drums, leverPivot.transform, chuteSpawn.transform, smokePt.transform, backlight, statusLamp.GetComponent<Renderer>(), readout, clerkNpc);

            // Dedicated lower-left brass Bet-Selector Dial interactable ([E] Bet: 25/50/100₽)!
            GameObject betDial = new GameObject("Fortuna_BetDial");
            betDial.transform.SetParent(root.transform, false);
            betDial.transform.localPosition = new Vector3(-0.22f, 0.90f, 0.36f);
            Cyl("BetKnob", betDial.transform, Vector3.zero, new Vector3(0.11f, 0.045f, 0.11f), Quaternion.Euler(90f, 0f, 0f), hazardMat, false);
            Box("BetPointer", betDial.transform, new Vector3(0f, 0.02f, 0.048f), new Vector3(0.02f, 0.06f, 0.02f), darkIronMat, false);
            BoxCollider dialCol = betDial.AddComponent<BoxCollider>();
            dialCol.isTrigger = true;
            dialCol.size = new Vector3(0.24f, 0.24f, 0.24f);
            FortunaBetDialInteractable dialInt = betDial.AddComponent<FortunaBetDialInteractable>();
            dialInt.Configure(slot);
        }

        private static void BuildLobbyMicroClutter(
            Transform parent, Material crateMat, Material darkIronMat, Material steelMat,
            Material hazardMat, Material rustMat, Material redEmMat, Material oliveMat)
        {
            Material paperMat = LoadOrCreateMat("Clutter_PaperSlip", new Color(0.82f, 0.78f, 0.67f), 0.02f, 0.10f);
            Material oilMat = LoadOrCreateMat("Clutter_OilStain", new Color(0.07f, 0.08f, 0.07f), 0.15f, 0.55f);

            GameObject clutter = new GameObject("Lobby_MicroClutter");
            clutter.transform.SetParent(parent, false);

            // 1. Scattered paper requisition slips on floor near Contract Manifest Board (y = +0.012m, zero Z-fighting!)
            Vector3[] slipPos =
            {
                new Vector3(6.18f, 0.012f, 2.35f),
                new Vector3(5.88f, 0.013f, 2.74f),
                new Vector3(6.24f, 0.014f, 3.42f),
                new Vector3(5.72f, 0.012f, 3.10f)
            };
            float[] slipYaws = { 17f, -42f, 68f, -13f };
            for (int i = 0; i < slipPos.Length; i++)
            {
                GameObject s = Box($"PaperSlip_{i}", clutter.transform, slipPos[i], new Vector3(0.21f, 0.004f, 0.29f), paperMat, false);
                s.transform.localRotation = Quaternion.Euler(0f, slipYaws[i], 0f);
            }

            // 2. Coiled dark power cable loop beside the Airlock door frame
            for (int c = 0; c < 3; c++)
            {
                GameObject coil = Cyl($"AirlockCableCoil_{c}", clutter.transform, new Vector3(-6.48f, 0.022f + c * 0.018f, -4.22f), new Vector3(0.46f - c * 0.07f, 0.012f, 0.44f - c * 0.07f), Quaternion.Euler(0f, c * 18f, 0f), darkIronMat, false);
                coil.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // 3. Knocked-over weathered safety cone beside front Ural tire
            GameObject cone = new GameObject("TippedSafetyCone");
            cone.transform.SetParent(clutter.transform, false);
            cone.transform.SetPositionAndRotation(new Vector3(-2.46f, 0.12f, 4.65f), Quaternion.Euler(68f, 34f, 12f));
            Box("ConeBase", cone.transform, new Vector3(0f, -0.18f, 0f), new Vector3(0.28f, 0.03f, 0.28f), darkIronMat, false);
            Cyl("ConeBody", cone.transform, new Vector3(0f, 0.04f, 0f), new Vector3(0.16f, 0.22f, 0.16f), Quaternion.identity, redEmMat, false);
            Cyl("ConeStripe", cone.transform, new Vector3(0f, 0.06f, 0f), new Vector3(0.17f, 0.055f, 0.17f), Quaternion.identity, paperMat, false);

            // 4. Subtle dark oil stain under Ural engine bay & dolly ramp area (y = +0.010m proud of floor!)
            Cyl("TruckOilStain_A", clutter.transform, new Vector3(0.22f, 0.010f, 4.25f), new Vector3(1.15f, 0.003f, 0.85f), Quaternion.Euler(0f, 14f, 0f), oilMat, false);
            Cyl("TruckOilStain_B", clutter.transform, new Vector3(-0.45f, 0.010f, 3.62f), new Vector3(0.62f, 0.003f, 0.48f), Quaternion.Euler(0f, -26f, 0f), oilMat, false);

            // 5. Spare grease drum tucked near SW corner (far from kick lights!)
            GameObject drum = Cyl("SpareOilDrum_SW", clutter.transform, new Vector3(-4.48f, 0.46f, -7.25f), new Vector3(0.56f, 0.46f, 0.56f), Quaternion.Euler(0f, 22f, 0f), rustMat, true);
            TagAsMetal(drum);
            Cyl("DrumBand", drum.transform, Vector3.zero, new Vector3(1.04f, 0.16f, 1.04f), Quaternion.identity, hazardMat, false);
        }

        private static void ApplyDeterministicTintVariance(Transform root, int seed)
        {
            var rng = new System.Random(seed);
            var mpb = new MaterialPropertyBlock();
            int baseColorId = Shader.PropertyToID("_BaseColor");
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null || r.sharedMaterial == null) continue;
                string n = r.gameObject.name;
                if (!n.StartsWith("LobbyCrate") && !n.StartsWith("CrewLocker") && !n.StartsWith("Pillar_") &&
                    !n.StartsWith("Crate") && !n.StartsWith("BoxB") && !n.StartsWith("BackCrate") && !n.StartsWith("SpareOilDrum"))
                    continue;
                if (!r.sharedMaterial.HasProperty(baseColorId)) continue;
                Color baseCol = r.sharedMaterial.GetColor(baseColorId);
                float v = 1f + (float)(rng.NextDouble() * 0.14 - 0.07); // ±7% brightness/warmth variance!
                float w = (float)(rng.NextDouble() * 0.03 - 0.015);
                r.GetPropertyBlock(mpb);
                mpb.SetColor(baseColorId, new Color(
                    Mathf.Clamp01(baseCol.r * v + w),
                    Mathf.Clamp01(baseCol.g * v),
                    Mathf.Clamp01(baseCol.b * v - w),
                    baseCol.a));
                r.SetPropertyBlock(mpb);
            }
        }

        private static void BuildSimpleRack(Transform parent, string name, Vector3 pos, float rotY, Material darkMat, Material steelMat, Material crateMat, Material hazardMat)
        {
            GameObject r = new GameObject(name);
            r.transform.SetParent(parent, false);
            r.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            BoxCollider bc = r.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 1.05f, 0f);
            bc.size = new Vector3(0.62f, 2.1f, 1.8f);
            TagAsMetal(r);
            Box("Deck0", r.transform, new Vector3(0f, 0.25f, 0f), new Vector3(0.62f, 0.05f, 1.8f), steelMat, false);
            Box("Deck1", r.transform, new Vector3(0f, 1.00f, 0f), new Vector3(0.62f, 0.05f, 1.8f), steelMat, false);
            Box("Deck2", r.transform, new Vector3(0f, 1.75f, 0f), new Vector3(0.62f, 0.05f, 1.8f), steelMat, false);
            Box("CrateA", r.transform, new Vector3(0f, 0.50f, -0.35f), new Vector3(0.46f, 0.44f, 0.46f), crateMat, false);
            Box("BoxB", r.transform, new Vector3(0f, 1.24f, 0.35f), new Vector3(0.42f, 0.42f, 0.48f), hazardMat, false);
            Box("P1", r.transform, new Vector3(-0.28f, 1.05f, -0.85f), new Vector3(0.06f, 2.1f, 0.06f), darkMat, false);
            Box("P2", r.transform, new Vector3(+0.28f, 1.05f, -0.85f), new Vector3(0.06f, 2.1f, 0.06f), darkMat, false);
            Box("P3", r.transform, new Vector3(-0.28f, 1.05f, +0.85f), new Vector3(0.06f, 2.1f, 0.06f), darkMat, false);
            Box("P4", r.transform, new Vector3(+0.28f, 1.05f, +0.85f), new Vector3(0.06f, 2.1f, 0.06f), darkMat, false);
        }

        private static TextMesh CreateZText(string name, Transform parent, string text, Vector3 localPos, float rotY, float charSize, Color col)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 48;
            tm.characterSize = charSize;
            tm.color = col;
            Shader zSh = Shader.Find("Klaxon/DepthTestedText");
            if (zSh != null && tm.font != null && tm.font.material != null)
            {
                string whiteMatPath = $"{MaterialsDir}/KlaxonWhiteZText.mat";
                Material m = AssetDatabase.LoadAssetAtPath<Material>(whiteMatPath);
                if (m == null)
                {
                    m = new Material(zSh);
                    AssetDatabase.CreateAsset(m, whiteMatPath);
                }
                else m.shader = zSh;
                m.SetTexture("_MainTex", tm.font.material.mainTexture);
                m.SetColor("_Color", Color.white);
                EditorUtility.SetDirty(m);
                go.GetComponent<MeshRenderer>().sharedMaterial = m;
            }
            return tm;
        }

        private static void RegisterBuildOrder()
        {
            string[] order =
            {
                "Assets/_Project/Scenes/TitleScreen.unity",
                "Assets/_Project/Scenes/StagingLobby.unity",
                "Assets/_Project/Scenes/Phase1_GreyboxTest.unity",
                "Assets/_Project/Scenes/Phase2_NetworkTest.unity"
            };
            var list = new List<EditorBuildSettingsScene>();
            foreach (string path in order)
            {
                if (System.IO.File.Exists(path))
                {
                    list.Add(new EditorBuildSettingsScene(path, true));
                }
            }

            EditorBuildSettings.scenes = list.ToArray();
        }

        private static UIDocument MakeUiDoc(string name, PanelSettings ps, VisualTreeAsset vta, int order)
        {
            GameObject go = new GameObject(name);
            UIDocument doc = go.AddComponent<UIDocument>();
            doc.panelSettings = ps;
            doc.visualTreeAsset = vta;
            doc.sortingOrder = order;
            return doc;
        }

        private static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool col = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!col) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject Cyl(string name, Transform parent, Vector3 pos, Vector3 scale, Quaternion rot, Material mat, bool col)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!col) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static void TagAsMetal(GameObject go)
        {
            if (go == null) return;
            try { go.tag = "Metal"; } catch (UnityException) { }
        }

        private static Material LoadOrCreateMat(string name, Color col, float metallic, float smoothness, bool emissive = false)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(sh);
            m.SetColor("_BaseColor", col);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            if (emissive)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", col * 1.8f);
            }

            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
