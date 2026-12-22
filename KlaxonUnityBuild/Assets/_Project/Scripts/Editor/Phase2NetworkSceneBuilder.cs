using FishNet.Component.Spawning;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Managing.Transporting;
using FishNet.Object;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using Klaxon.Data;
using Klaxon.Networking;
using Klaxon.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Klaxon.Editor
{
    /// <summary>
    /// One-click generator for the Phase 2 dual-transport (Tugboat UDP / FishyFacepunch Steam P2P) test scene.
    /// Menu: KLAXON -> Build Phase 2 Network Test Scene
    /// </summary>
    public static class Phase2NetworkSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Phase2_NetworkTest.unity";
        private const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player/NetworkPlayer.prefab";
        private const string OverlayUxmlPath = "Assets/_Project/UI/HUD/NetworkOverlay.uxml";
        private const string PanelSettingsPath = "Assets/_Project/UI/KlaxonPanelSettings.asset";
        private const string DollyConfigPath = "Assets/_Project/Config/Game/BombDollyConfig.asset";

        [MenuItem("KLAXON/Build Phase 2 Network Test Scene")]
        public static void BuildNetworkTestScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Lighting & industrial floor
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.24f, 0.27f, 0.26f, 1f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0x1E / 255f, 0x26 / 255f, 0x23 / 255f, 1f);
            RenderSettings.fogStartDistance = 12f;
            RenderSettings.fogEndDistance = 52f;

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -0.25f, 4f);
            floor.transform.localScale = new Vector3(20f, 0.5f, 32f);

            GameObject wallL = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wallL.name = "Wall_Left";
            wallL.transform.position = new Vector3(-4.5f, 1.8f, 4f);
            wallL.transform.localScale = new Vector3(0.5f, 3.6f, 32f);

            GameObject wallR = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wallR.name = "Wall_Right";
            wallR.transform.position = new Vector3(4.5f, 1.8f, 4f);
            wallR.transform.localScale = new Vector3(0.5f, 3.6f, 32f);

            GameObject lightGo = new GameObject("OverheadLight");
            lightGo.transform.position = new Vector3(0f, 5f, 2f);
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.intensity = 4.0f;
            l.range = 24f;

            GameObject overviewCam = new GameObject("OverviewCamera");
            overviewCam.tag = "MainCamera";
            overviewCam.transform.position = new Vector3(0f, 4.2f, -6.5f);
            overviewCam.transform.LookAt(new Vector3(0f, 0.8f, 0f));
            overviewCam.AddComponent<Camera>();
            overviewCam.AddComponent<AudioListener>();

            // Build & save NetworkPlayer prefab
            NetworkObject playerPrefab = BuildOrUpdatePlayerPrefab();

            // NetworkManager + Dual Transport (Tugboat + FishyFacepunch via Multipass)
            GameObject netRoot = new GameObject("Klaxon_NetworkManager");
            NetworkManager nm = netRoot.AddComponent<NetworkManager>();
            Multipass mp = netRoot.AddComponent<Multipass>();
            Tugboat tb = netRoot.AddComponent<Tugboat>();
            FishyFacepunch.FishyFacepunch ff = netRoot.AddComponent<FishyFacepunch.FishyFacepunch>();
            SteamLobbyService steamLobby = netRoot.AddComponent<SteamLobbyService>();
            KlaxonNetworkBootstrap bootstrap = netRoot.AddComponent<KlaxonNetworkBootstrap>();

            // Assign transports inside Multipass serialized list
            SerializedObject mpSo = new SerializedObject(mp);
            SerializedProperty listProp = mpSo.FindProperty("_transports");
            listProp.ClearArray();
            listProp.InsertArrayElementAtIndex(0);
            listProp.GetArrayElementAtIndex(0).objectReferenceValue = tb;
            listProp.InsertArrayElementAtIndex(1);
            listProp.GetArrayElementAtIndex(1).objectReferenceValue = ff;
            mpSo.ApplyModifiedPropertiesWithoutUndo();

            TransportManager tm = netRoot.GetComponent<TransportManager>() ?? netRoot.AddComponent<TransportManager>();
            tm.Transport = mp;

            // PlayerSpawner configured with NetworkPlayer prefab
            PlayerSpawner spawner = netRoot.AddComponent<PlayerSpawner>();
            spawner.SetPlayerPrefab(playerPrefab);
            GameObject spawn1 = new GameObject("Spawn_01"); spawn1.transform.position = new Vector3(-1.2f, 0.1f, -2.5f);
            GameObject spawn2 = new GameObject("Spawn_02"); spawn2.transform.position = new Vector3(+1.2f, 0.1f, -2.5f);
            spawner.Spawns = new[] { spawn1.transform, spawn2.transform };

            bootstrap.SetReferences(nm, mp, tb, ff, steamLobby);

            // Server-authoritative NetworkBombDolly scene object
            GameObject dollyGo = new GameObject("NetworkBombDolly");
            dollyGo.transform.position = new Vector3(0f, 0.10f, 0f);
            Rigidbody rb = dollyGo.AddComponent<Rigidbody>();
            BombDollyConfigSO cfg = AssetDatabase.LoadAssetAtPath<BombDollyConfigSO>(DollyConfigPath);
            rb.mass = cfg != null ? cfg.massKg : 380f;
            dollyGo.AddComponent<NetworkObject>();
            NetworkBombDolly netDolly = dollyGo.AddComponent<NetworkBombDolly>();

            GameObject chassis = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chassis.name = "Chassis";
            chassis.transform.SetParent(dollyGo.transform, false);
            chassis.transform.localPosition = new Vector3(0f, 0.34f, 0f);
            chassis.transform.localScale = new Vector3(1.06f, 0.20f, 2.12f);

            GameObject casingPivot = new GameObject("WarheadCradlePivot");
            casingPivot.transform.SetParent(dollyGo.transform, false);
            casingPivot.transform.localPosition = new Vector3(0f, 0.44f, 0f);
            Material mSteel = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/Greybox_Steel.mat");
            Material mWarhead = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/Greybox_Warhead.mat");
            Material mBrass = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/Greybox_Brass.mat");
            Material mHazard = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/Greybox_Hazard.mat");
            Material mIron = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/Greybox_DarkIron.mat");
            Material mRed = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/Greybox_RedEmissive.mat");
            Material mGreen = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/Greybox_StatusLamp.mat");
            Material mCyan = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/Greybox_CyanEmissive.mat");
            if (mSteel != null && mWarhead != null && mBrass != null && mHazard != null && mIron != null && mRed != null && mGreen != null && mCyan != null)
            {
                BombAndTruckVisualBuilder.BuildAtomicBombAndPanel(
                    dollyGo.transform, casingPivot.transform, null, netDolly,
                    mSteel, mWarhead, mBrass, mHazard, mIron, mRed, mGreen, mCyan);
            }
            else
            {
                GameObject warhead = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                warhead.name = "WarheadCasing";
                warhead.transform.SetParent(casingPivot.transform, false);
                warhead.transform.localPosition = new Vector3(0f, 0.28f, 0f);
                warhead.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                warhead.transform.localScale = new Vector3(0.68f, 0.85f, 0.68f);
            }

            // UI Toolkit Connection Overlay
            PanelSettings ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<PanelSettings>();
                ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                ps.referenceResolution = new Vector2Int(1920, 1080);
                AssetDatabase.CreateAsset(ps, PanelSettingsPath);
            }

            GameObject uiGo = new GameObject("NetworkOverlay_UI");
            UIDocument doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = ps;
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(OverlayUxmlPath);
            NetworkOverlayController overlay = uiGo.AddComponent<NetworkOverlayController>();
            overlay.SetReferences(doc, bootstrap, netDolly);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Built Phase 2 Network Test Scene at {ScenePath}");
        }

        private static NetworkObject BuildOrUpdatePlayerPrefab()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Prefabs/Player"))
            {
                AssetDatabase.CreateFolder("Assets/_Project/Prefabs", "Player");
            }

            GameObject root = new GameObject("NetworkPlayer");
            CharacterController cc = root.AddComponent<CharacterController>();
            cc.radius = 0.38f;
            cc.height = 1.85f;
            cc.center = new Vector3(0f, 0.925f, 0f);

            NetworkObject nob = root.AddComponent<NetworkObject>();
            NetworkPlayer np = root.AddComponent<NetworkPlayer>();

            GameObject camObj = new GameObject("OwnerCamera");
            camObj.transform.SetParent(root.transform, false);
            camObj.transform.localPosition = new Vector3(0f, 1.58f, 0f);
            Camera cam = camObj.AddComponent<Camera>();
            AudioListener listener = camObj.AddComponent<AudioListener>();

            // Remote greybox EOD suit placeholder + helmet tape slot
            GameObject suit = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            suit.name = "RemoteEODSuit";
            Object.DestroyImmediate(suit.GetComponent<Collider>());
            suit.transform.SetParent(root.transform, false);
            suit.transform.localPosition = new Vector3(0f, 0.92f, 0f);
            suit.transform.localScale = new Vector3(0.76f, 0.92f, 0.76f);

            GameObject tape = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tape.name = "HelmetTapeSlot";
            Object.DestroyImmediate(tape.GetComponent<Collider>());
            tape.transform.SetParent(suit.transform, false);
            tape.transform.localPosition = new Vector3(0f, 0.72f, 0.25f);
            tape.transform.localScale = new Vector3(0.68f, 0.16f, 0.56f);

            SerializedObject so = new SerializedObject(np);
            so.FindProperty("ownerCamera").objectReferenceValue = cam;
            so.FindProperty("ownerListener").objectReferenceValue = listener;
            so.FindProperty("remoteSuitVisualRoot").objectReferenceValue = suit;
            so.FindProperty("helmetTapeRenderer").objectReferenceValue = tape.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NetworkObject>();
        }
    }
}
