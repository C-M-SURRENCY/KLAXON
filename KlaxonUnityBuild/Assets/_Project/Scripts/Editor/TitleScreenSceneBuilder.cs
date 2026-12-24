using System.Collections.Generic;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Networking;
using Klaxon.Settings;
using Klaxon.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Klaxon.Editor
{
    /// <summary>
    /// Generates Assets/_Project/Scenes/TitleScreen.unity as a live animated 3D Cold-War vignette:
    /// - Wet brutalist concrete exterior pad, sealed hydraulic Entry Blast Door w/ pulsing sodium-amber beacon
    ///   &amp; Constructivist stencil, idling Ural/ZiL flatbed canopy truck with warm fog-slicing headlights &amp;
    ///   drifting dust motes, overcast Soviet twilight skybox + StylizedLookController Cel-Dither + Bloom!
    /// - Crisp off-center UI Toolkit menu + persistent dual-transport Klaxon_NetworkManager.
    /// - Registers exact ship build order: 0 TitleScreen, 1 StagingLobby, 2 Phase1_GreyboxTest.
    /// </summary>
    public static class TitleScreenSceneBuilder
    {
        private const string TitleScenePath = "Assets/_Project/Scenes/TitleScreen.unity";
        private const string LobbyScenePath = "Assets/_Project/Scenes/StagingLobby.unity";
        private const string SectorScenePath = "Assets/_Project/Scenes/Phase1_GreyboxTest.unity";
        private const string TitleUxmlPath = "Assets/_Project/UI/Menu/TitleScreen.uxml";
        private const string SettingsUxmlPath = "Assets/_Project/UI/Menu/SettingsScreen.uxml";
        private const string InputActionsPath = "Assets/_Project/Input/KlaxonInputActions.inputactions";
        private const string PanelSettingsPath = "Assets/_Project/UI/KlaxonPanelSettings.asset";
        private const string MatsDir = "Assets/_Project/Art/Greybox";

        [MenuItem("KLAXON/Build Title Screen Scene")]
        public static void BuildTitleScene()
        {
            KlaxonNetPrefabBuilder.RegisterAllPrefabs();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Overcast Cold-War twilight sky & matching cold slate fog
            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/Mat_SovietOvercastSky.mat");
            if (skyMat != null) RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.09f, 0.11f, 0.12f, 1f);
            RenderSettings.ambientIntensity = 0.72f;
            RenderSettings.reflectionIntensity = 0.35f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.055f, 0.068f, 0.072f, 1f);
            RenderSettings.fogDensity = 0.036f;

            // Hero low-angle sweeping vignette camera (shifted right so off-center left UI lets the 3D scene breathe!)
            GameObject camGo = new GameObject("TitleCamera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(-4.2f, 1.48f, -15.6f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = skyMat != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.055f, 0.068f, 0.072f, 1f);
            cam.fieldOfView = 52f;
            cam.allowHDR = true;
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.dithering = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.AddComponent<AudioListener>();

            // Build 3D Cold-War Exterior Bunker Pad Vignette
            BuildLive3DVignette(camGo.transform);

            // Signature Soviet Constructivist Cel-Dither + Bloom (exact match to gameplay look!)
            GameObject lookGo = new GameObject("StylizedLookController");
            lookGo.AddComponent<StylizedLookController>();
            VolumeProfile volProf = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Config/Game/KlaxonBunkerVolume.asset");
            if (volProf != null)
            {
                GameObject vGo = new GameObject("TitlePostProcessVolume");
                Volume v = vGo.AddComponent<Volume>();
                v.isGlobal = true;
                v.priority = 5f;
                v.sharedProfile = volProf;
            }

            // Persistent dual-transport FishNet bootstrap spanning TitleScreen -> StagingLobby -> Phase1_GreyboxTest
            KlaxonNetworkBootstrap netBootstrap = KlaxonNetPrefabBuilder.BuildPersistentNetworkManager();

            PanelSettings ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<PanelSettings>();
                ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                ps.referenceResolution = new Vector2Int(1920, 1080);
                AssetDatabase.CreateAsset(ps, PanelSettingsPath);
            }

            GameObject settingsGo = new GameObject("SettingsScreen_UI");
            UIDocument settingsDoc = settingsGo.AddComponent<UIDocument>();
            settingsDoc.panelSettings = ps;
            settingsDoc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SettingsUxmlPath);
            settingsDoc.sortingOrder = 50;
            SettingsScreenController settingsCtrl = settingsGo.AddComponent<SettingsScreenController>();
            settingsCtrl.SetReferences(settingsDoc, AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath));

            GameObject uiGo = new GameObject("TitleScreen_UI");
            UIDocument doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = ps;
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(TitleUxmlPath);
            TitleScreenController ctrl = uiGo.AddComponent<TitleScreenController>();
            ctrl.SetReferences(doc, netBootstrap, settingsCtrl);

            EditorSceneManager.SaveScene(scene, TitleScenePath);

            // Register exact ship build order: 0 TitleScreen, 1 StagingLobby, 2 Phase1_GreyboxTest
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(TitleScenePath, true)
            };
            if (System.IO.File.Exists(LobbyScenePath)) scenes.Add(new EditorBuildSettingsScene(LobbyScenePath, true));
            if (System.IO.File.Exists(SectorScenePath)) scenes.Add(new EditorBuildSettingsScene(SectorScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Built Live 3D Title Screen Vignette + Klaxon_NetworkManager at {TitleScenePath} (build order 0..2).");
        }

        private static void BuildLive3DVignette(Transform camTransform)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material wetConcrete = LoadOrMat("Mat_ConcreteFloor", lit, new Color(0.18f, 0.20f, 0.19f, 1f), 0.08f, 0.58f);
            Material bunkerWall = LoadOrMat("Mat_ConcreteWallDark", lit, new Color(0.22f, 0.24f, 0.22f, 1f), 0.04f, 0.24f);
            Material steelMat = LoadOrMat("Mat_Steel", lit, new Color(0.30f, 0.33f, 0.32f, 1f), 0.65f, 0.42f);
            Material darkIron = LoadOrMat("Mat_DarkIron", lit, new Color(0.12f, 0.13f, 0.13f, 1f), 0.72f, 0.36f);
            Material oliveMat = LoadOrMat("Mat_TruckOlive", lit, new Color(0.24f, 0.29f, 0.19f, 1f), 0.14f, 0.28f);
            Material tireMat = LoadOrMat("Mat_TireRubber", lit, new Color(0.08f, 0.08f, 0.09f, 1f), 0.05f, 0.16f);
            Material glassMat = LoadOrMat("Mat_Glass", lit, new Color(0.16f, 0.24f, 0.26f, 1f), 0.25f, 0.82f);
            Material hazardMat = LoadOrMat("Mat_HazardYellow", lit, new Color(0.84f, 0.62f, 0.14f, 1f), 0.12f, 0.34f);
            Material crateMat = LoadOrMat("Mat_WoodCrate", lit, new Color(0.36f, 0.28f, 0.18f, 1f), 0.04f, 0.20f);
            Material headEm = LoadOrEmissive("Mat_TitleHeadlight", lit, new Color(1.0f, 0.90f, 0.66f, 1f), 4.2f);
            Material redEm = LoadOrEmissive("Mat_TitleRedBeacon", lit, new Color(1.0f, 0.22f, 0.14f, 1f), 3.6f);
            Material amberEm = LoadOrEmissive("Mat_TitleAmberBeacon", lit, new Color(1.0f, 0.66f, 0.17f, 1f), 3.8f);

            GameObject root = new GameObject("TitleVignette_BunkerPad");

            // Wet reflective exterior concrete staging pad + clean non-Z-fighting painted bay lines
            Box("ExteriorPad", root.transform, new Vector3(2.0f, -0.25f, -6.0f), new Vector3(36f, 0.5f, 38f), wetConcrete);
            Box("BayLine_L", root.transform, new Vector3(-0.2f, 0.012f, -6.5f), new Vector3(0.16f, 0.006f, 16f), hazardMat);
            Box("BayLine_R", root.transform, new Vector3(+4.2f, 0.012f, -6.5f), new Vector3(0.16f, 0.006f, 16f), hazardMat);

            // Monolithic Brutalist Soviet Bunker Entry Facade + Retaining Wing Walls (flush seams — zero Z-fighting!)
            Box("BunkerFacade_L", root.transform, new Vector3(-6.8f, 4.0f, 2.5f), new Vector3(13.0f, 8.0f, 1.8f), bunkerWall);
            Box("BunkerFacade_R", root.transform, new Vector3(+10.8f, 4.0f, 2.5f), new Vector3(13.0f, 8.0f, 1.8f), bunkerWall);
            Box("BunkerFacade_Top", root.transform, new Vector3(2.0f, 6.2f, 2.5f), new Vector3(4.6f, 3.6f, 1.8f), bunkerWall);
            Box("BunkerCanopyOverhang", root.transform, new Vector3(2.0f, 4.65f, 1.15f), new Vector3(8.4f, 0.45f, 1.6f), darkIron);
            Box("RetainingWall_E", root.transform, new Vector3(12.2f, 2.2f, -7.5f), new Vector3(1.2f, 4.4f, 22f), bunkerWall);

            // Sealed heavy hydraulic Entry Blast Door (ribbed steel parting leaves + hazard frame)
            Box("BlastDoor_L", root.transform, new Vector3(0.88f, 2.15f, 2.10f), new Vector3(2.18f, 4.3f, 0.34f), steelMat);
            Box("BlastDoor_R", root.transform, new Vector3(3.12f, 2.15f, 2.10f), new Vector3(2.18f, 4.3f, 0.34f), steelMat);
            for (int r = 0; r < 5; r++)
            {
                float ry = 0.65f + r * 0.72f;
                Box($"DoorRib_L_{r}", root.transform, new Vector3(0.88f, ry, 1.90f), new Vector3(2.05f, 0.10f, 0.08f), darkIron);
                Box($"DoorRib_R_{r}", root.transform, new Vector3(3.12f, ry, 1.90f), new Vector3(2.05f, 0.10f, 0.08f), darkIron);
            }
            Box("DoorFrame_Top", root.transform, new Vector3(2.0f, 4.35f, 1.88f), new Vector3(4.9f, 0.24f, 0.24f), hazardMat);

            // Constructivist wall stencil above blast door
            CreateStencil("TitleBunkerStencil", root.transform, "ОБЪЕКТ // SECTOR 01", new Vector3(2.0f, 5.15f, 1.54f), 0f, 0.095f, new Color(1.0f, 0.66f, 0.17f, 1f));
            CreateStencil("TitleSubStencil", root.transform, "CONTAINMENT ENTRY — SEALED", new Vector3(2.0f, 4.78f, 1.54f), 0f, 0.042f, new Color(0.86f, 0.90f, 0.86f, 1f));

            // Pulsing sodium-amber hazard beacon over the sealed blast door (LightShadows.None!)
            GameObject beaconOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(beaconOrb.GetComponent<Collider>());
            beaconOrb.name = "TitleBlastBeacon";
            beaconOrb.transform.SetParent(root.transform, false);
            beaconOrb.transform.position = new Vector3(2.0f, 4.55f, 1.48f);
            beaconOrb.transform.localScale = new Vector3(0.28f, 0.24f, 0.28f);
            Renderer beaconRend = beaconOrb.GetComponent<Renderer>();
            beaconRend.sharedMaterial = amberEm;
            Light beaconLight = beaconOrb.AddComponent<Light>();
            beaconLight.type = LightType.Point;
            beaconLight.color = new Color(1.0f, 0.66f, 0.17f, 1f);
            beaconLight.range = 13.5f;
            beaconLight.intensity = 10f;
            beaconLight.shadows = LightShadows.None;

            // Stacked supply crates & steel bollards framing foreground right
            Box("Crate_A", root.transform, new Vector3(6.4f, 0.45f, -3.6f), new Vector3(1.1f, 0.9f, 1.1f), crateMat);
            Box("Crate_B", root.transform, new Vector3(7.1f, 0.35f, -2.5f), new Vector3(0.85f, 0.7f, 0.85f), crateMat);
            Box("Bollard_L", root.transform, new Vector3(-0.6f, 0.45f, 0.8f), new Vector3(0.22f, 0.9f, 0.22f), hazardMat);
            Box("Bollard_R", root.transform, new Vector3(+4.6f, 0.45f, 0.8f), new Vector3(0.22f, 0.9f, 0.22f), hazardMat);

            // Idling Ural/ZiL flatbed canopy truck angled slightly on the concrete pad facing toward the blast door!
            SovietTruckIntro truck = BombAndTruckVisualBuilder.BuildSovietTruck(
                root.transform, null, null, oliveMat, darkIron, steelMat, tireMat, glassMat, headEm, redEm, hazardMat, crateMat, parkedInLobbyMode: true);
            truck.SetParkedInLobby(new Vector3(2.35f, 0f, -8.4f), 20f);
            // Keep truck audio silent here because TitleVignetteDirector drives the dedicated atmospheric audio bed
            truck.SilenceAudioForDetonation(true);
            truck.enabled = false;

            Transform truckBounce = truck.transform.Find("TruckBodyBounceRoot");
            Transform canopyRoot = truckBounce != null ? truckBounce.Find("CanopyArch_0") : null;

            // 1 Key cold twilight Directional Light + 1 Hero Shadow Spot (strictly <= 2 shadow maps!)
            GameObject moonGo = new GameObject("TwilightKeyLight");
            moonGo.transform.SetParent(root.transform, false);
            moonGo.transform.rotation = Quaternion.Euler(34f, -42f, 0f);
            Light moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.54f, 0.66f, 0.76f, 1f);
            moon.intensity = 0.65f;
            moon.shadows = LightShadows.Soft;

            // Cool steel-cyan Constructivist rim kick light carving the truck & blast door silhouette
            GameObject rimGo = new GameObject("ConstructivistCyanRim");
            rimGo.transform.SetParent(root.transform, false);
            rimGo.transform.position = new Vector3(-2.4f, 1.35f, -3.2f);
            Light rim = rimGo.AddComponent<Light>();
            rim.type = LightType.Point;
            rim.color = new Color(0.36f, 0.64f, 0.77f, 1f); // #5CA4C4 steel-cyan
            rim.range = 14.0f;
            rim.intensity = 7.5f;
            rim.shadows = LightShadows.None;

            // Drifting atmospheric dust motes floating through the truck headlight beams (saved URP material!)
            GameObject motesGo = new GameObject("TitleHeadlightDustMotes");
            motesGo.transform.SetParent(root.transform, false);
            motesGo.transform.position = new Vector3(2.4f, 1.6f, -3.8f);
            ParticleSystem ps = motesGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = 96;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.020f, 0.048f);
            main.startColor = new Color(0.92f, 0.88f, 0.76f, 0.28f);
            var em = ps.emission;
            em.rateOverTime = 16f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(9.0f, 3.2f, 11.0f);
            Material dustMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/VFX/Mat_VFX_DustMotes.mat");
            if (dustMat != null) motesGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = dustMat;

            // Camera focus target framed right-of-center between idling truck & blast door
            GameObject targetGo = new GameObject("CameraLookTarget");
            targetGo.transform.SetParent(root.transform, false);
            targetGo.transform.position = new Vector3(1.1f, 1.95f, -2.5f);

            TitleVignetteDirector director = root.AddComponent<TitleVignetteDirector>();
            director.Configure(camTransform, targetGo.transform, truckBounce, canopyRoot, beaconRend, beaconLight);
        }

        private static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static void CreateStencil(string name, Transform parent, string text, Vector3 pos, float yaw, float charSize, Color col)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 48;
            tm.characterSize = charSize;
            tm.color = col;
        }

        private static Material LoadOrMat(string name, Shader sh, Color col, float met, float smooth)
        {
            string p = $"{MatsDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m != null) return m;
            m = new Material(sh);
            m.SetColor("_BaseColor", col);
            m.SetFloat("_Metallic", met);
            m.SetFloat("_Smoothness", smooth);
            AssetDatabase.CreateAsset(m, p);
            return m;
        }

        private static Material LoadOrEmissive(string name, Shader sh, Color col, float emMult)
        {
            string p = $"{MatsDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null)
            {
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, p);
            }
            m.SetColor("_BaseColor", col);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", col * emMult);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
