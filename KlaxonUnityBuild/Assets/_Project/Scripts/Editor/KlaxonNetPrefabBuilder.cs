using System.Collections.Generic;
using FishNet.Component.Spawning;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Managing.Transporting;
using FishNet.Object;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using Klaxon.AI;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Items;
using Klaxon.Networking;
using Klaxon.UI;
using Klaxon.Voice;
using UnityEditor;
using UnityEngine;

namespace Klaxon.Editor
{
    /// <summary>
    /// Creates/updates all networked prefabs (NetworkPlayer w/ KlaxonCrewAvatar, NetworkBombDolly,
    /// all 10 WorldItemPickup variants, GeigerHunter), registers every prefab cleanly in
    /// Assets/DefaultPrefabObjects.asset for FishNet builds, and builds the persistent dual-transport
    /// Klaxon_NetworkManager rig on TitleScreen.
    /// </summary>
    public static class KlaxonNetPrefabBuilder
    {
        public const string DefaultPrefabObjectsPath = "Assets/DefaultPrefabObjects.asset";
        public const string NetworkPlayerPrefabPath = "Assets/_Project/Prefabs/Player/NetworkPlayer.prefab";
        public const string NetworkDollyPrefabPath = "Assets/_Project/Prefabs/Bomb/NetworkBombDolly.prefab";
        public const string GeigerHunterPrefabPath = "Assets/_Project/Prefabs/Enemies/GeigerHunter.prefab";
        private const string ItemsDir = "Assets/_Project/Prefabs/Items";

        private static readonly WorldItemKind[] AllItemKinds =
        {
            WorldItemKind.Canteen,
            WorldItemKind.SignalFlare,
            WorldItemKind.WindUpTimer,
            WorldItemKind.WheelGrease,
            WorldItemKind.CoolantPatch,
            WorldItemKind.Co2Extinguisher,
            WorldItemKind.FilmReel,
            WorldItemKind.ClassifiedDossier,
            WorldItemKind.IsotopeVial,
            WorldItemKind.TelemetryCore,
            WorldItemKind.RubberDoorWedge,
            WorldItemKind.CartBell,
            WorldItemKind.VodkaFlask,
            WorldItemKind.SovietFlashlight,
            WorldItemKind.DuctTape,
            WorldItemKind.ThermiteFlare,
            WorldItemKind.GramophoneRadio,
            WorldItemKind.NagantRevolver
        };

        [MenuItem("KLAXON/Networking/Build & Register All Network Prefabs")]
        public static int RegisterAllPrefabs()
        {
            EnsureFolder("Assets/_Project/Prefabs", "Player");
            EnsureFolder("Assets/_Project/Prefabs", "Bomb");
            EnsureFolder("Assets/_Project/Prefabs", "Enemies");
            EnsureFolder("Assets/_Project/Prefabs", "Items");

            var prefabs = new List<NetworkObject>();
            prefabs.Add(BuildOrUpdateNetworkPlayerPrefab());
            prefabs.Add(BuildOrUpdateNetworkDollyPrefab());
            prefabs.Add(BuildOrUpdateGeigerHunterPrefab());
            for (int i = 0; i < AllItemKinds.Length; i++)
            {
                prefabs.Add(BuildOrUpdateItemPrefab(AllItemKinds[i]));
            }

            DefaultPrefabObjects dpo = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>(DefaultPrefabObjectsPath);
            if (dpo == null)
            {
                dpo = ScriptableObject.CreateInstance<DefaultPrefabObjects>();
                AssetDatabase.CreateAsset(dpo, DefaultPrefabObjectsPath);
            }

            dpo.Clear();
            for (int i = 0; i < prefabs.Count; i++)
            {
                if (prefabs[i] != null)
                {
                    dpo.AddObject(prefabs[i], checkForDuplicates: true, initializeAdded: false);
                }
            }

            // Compute & persist FishNet AssetPathHash for every prefab + sort DefaultPrefabObjects!
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            dpo.GetType().GetMethod("SetAssetPathHashes", flags)?.Invoke(dpo, new object[] { 0 });
            for (int i = 0; i < prefabs.Count; i++)
            {
                if (prefabs[i] != null)
                {
                    EditorUtility.SetDirty(prefabs[i]);
                    EditorUtility.SetDirty(prefabs[i].gameObject);
                }
            }

            dpo.GetType().GetMethod("Sort", flags)?.Invoke(dpo, null);

            EditorUtility.SetDirty(dpo);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON Net] Registered & hashed {dpo.GetObjectCount()} network prefabs in {DefaultPrefabObjectsPath}.");
            return dpo.GetObjectCount();
        }

        [MenuItem("KLAXON/Networking/Reserialize Scene NetworkObjects")]
        public static void ReserializeAllShipScenes()
        {
            string[] scenes =
            {
                "Assets/_Project/Scenes/TitleScreen.unity",
                "Assets/_Project/Scenes/StagingLobby.unity",
                "Assets/_Project/Scenes/Phase1_GreyboxTest.unity"
            };
            ReserializeScenesAndPrefabs(scenes);
        }

        public static void ReserializeScenesAndPrefabs(string[] scenePaths)
        {
            string origPath = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path;
            int totalSceneNobs = 0;
            int totalChanged = 0;

            for (int i = 0; i < scenePaths.Length; i++)
            {
                string path = scenePaths[i];
                if (!System.IO.File.Exists(path)) continue;
                var sc = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                var mCreate = typeof(NetworkObject).GetMethod("CreateSceneId", flags, null, new[] { typeof(UnityEngine.SceneManagement.Scene), typeof(bool), typeof(int).MakeByRefType() }, null);
                List<NetworkObject> found = null;
                int changed = 0;
                if (mCreate != null)
                {
                    object[] args = { sc, true, changed };
                    found = mCreate.Invoke(null, args) as List<NetworkObject>;
                    changed = (int)args[2];
                }

                if (found != null)
                {
                    var mReserialize = typeof(NetworkObject).GetMethod("ReserializeEditorSetValues", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                    foreach (NetworkObject nob in found)
                    {
                        if (nob == null) continue;
                        mReserialize?.Invoke(nob, new object[] { true, false });
                        EditorUtility.SetDirty(nob);
                    }

                    totalSceneNobs += found.Count;
                    totalChanged += changed;
                }

                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(sc);
            }

            if (!string.IsNullOrEmpty(origPath) && System.IO.File.Exists(origPath))
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(origPath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[KLAXON Net] Reserialized {totalSceneNobs} scene NetworkObjects ({totalChanged} sceneIds updated) across {scenePaths.Length} ship scenes.");
        }

        public static KlaxonNetworkBootstrap BuildPersistentNetworkManager(NetworkObject playerPrefabOverride = null)
        {
            NetworkObject playerPrefab = playerPrefabOverride != null
                ? playerPrefabOverride
                : AssetDatabase.LoadAssetAtPath<NetworkObject>(NetworkPlayerPrefabPath);
            DefaultPrefabObjects dpo = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>(DefaultPrefabObjectsPath);

            GameObject netRoot = new GameObject("Klaxon_NetworkManager");
            NetworkManager nm = netRoot.AddComponent<NetworkManager>();
            Multipass mp = netRoot.AddComponent<Multipass>();
            mp.GlobalServerActions = false;
            Tugboat tb = netRoot.AddComponent<Tugboat>();
            tb.SetPort(7770);
            tb.SetMaximumClients(GameConstants.MAX_PLAYERS);
            FishyFacepunch.FishyFacepunch ff = netRoot.AddComponent<FishyFacepunch.FishyFacepunch>();
            ff.SetMaximumClients(GameConstants.MAX_PLAYERS);
            SteamLobbyService steamLobby = netRoot.AddComponent<SteamLobbyService>();
            KlaxonNetworkBootstrap bootstrap = netRoot.AddComponent<KlaxonNetworkBootstrap>();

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

            if (dpo != null)
            {
                SerializedObject nmSo = new SerializedObject(nm);
                SerializedProperty sp = nmSo.FindProperty("_spawnablePrefabs");
                if (sp != null) sp.objectReferenceValue = dpo;
                nmSo.ApplyModifiedPropertiesWithoutUndo();
            }

            PlayerSpawner spawner = netRoot.AddComponent<PlayerSpawner>();
            if (playerPrefab != null) spawner.SetPlayerPrefab(playerPrefab);

            bootstrap.SetReferences(nm, mp, tb, ff, steamLobby);
            return bootstrap;
        }

        private static NetworkObject BuildOrUpdateNetworkPlayerPrefab()
        {
            CharacterCustomizationCatalogSO catalog = AssetDatabase.LoadAssetAtPath<CharacterCustomizationCatalogSO>(CharacterAssetBuilder.CatalogPath);
            GameObject avatarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterAssetBuilder.PrefabPath);
            if (avatarPrefab == null)
            {
                (catalog, avatarPrefab) = CharacterAssetBuilder.BuildAll();
            }

            GameObject root = new GameObject("NetworkPlayer");
            CharacterController cc = root.AddComponent<CharacterController>();
            cc.radius = 0.43f;
            cc.height = 1.44f;
            cc.center = new Vector3(0f, 0.72f, 0f);

            root.AddComponent<NetworkObject>();
            NetworkPlayer np = root.AddComponent<NetworkPlayer>();
            NetworkVoiceBridge voiceBridge = root.AddComponent<NetworkVoiceBridge>();

            // Spatialized 3D VOIP VoiceEmitter mounted at stubby EOD-7 helmet/throat height (y = 1.24m)
            GameObject voiceEmitter = new GameObject("VoiceEmitter");
            voiceEmitter.transform.SetParent(root.transform, false);
            voiceEmitter.transform.localPosition = new Vector3(0f, VoiceConstants.EmitterHeightOffsetM, 0f);
            AudioSource voiceSrc = voiceEmitter.AddComponent<AudioSource>();
            voiceSrc.playOnAwake = false;
            voiceSrc.loop = true;
            voiceSrc.spatialBlend = 1.0f;
            voiceSrc.dopplerLevel = 0.0f;
            voiceSrc.minDistance = VoiceConstants.SpatialMinDistM;
            voiceSrc.maxDistance = VoiceConstants.SpatialMaxDistM;
            KlaxonAudioGroups.Route(voiceSrc, KlaxonAudioChannel.VOIP);
            AudioLowPassFilter voiceLpf = voiceEmitter.AddComponent<AudioLowPassFilter>();
            voiceLpf.cutoffFrequency = VoiceConstants.OpenCutoffHz;
            AudioHighPassFilter voiceHpf = voiceEmitter.AddComponent<AudioHighPassFilter>();
            voiceHpf.cutoffFrequency = VoiceConstants.HelmetHighPassHz;
            RemoteVoicePlayer rvp = voiceEmitter.AddComponent<RemoteVoicePlayer>();
            VoiceOcclusionFilter occ = voiceEmitter.AddComponent<VoiceOcclusionFilter>();
            occ.SetVoicePlayer(rvp);
            SerializedObject vbSo = new SerializedObject(voiceBridge);
            vbSo.FindProperty("remoteVoicePlayer").objectReferenceValue = rvp;
            vbSo.FindProperty("occlusionFilter").objectReferenceValue = occ;
            vbSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject camObj = new GameObject("OwnerCamera");
            camObj.transform.SetParent(root.transform, false);
            camObj.transform.localPosition = new Vector3(0f, 1.16f, 0f);
            Camera cam = camObj.AddComponent<Camera>();
            AudioListener listener = camObj.AddComponent<AudioListener>();
            cam.enabled = false;
            listener.enabled = false;

            // Stylized customizable KlaxonCrewAvatar rig used for remote peers & mirror inspection
            GameObject suit = avatarPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(avatarPrefab, root.transform)
                : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            suit.name = "RemoteCrewAvatar";
            suit.transform.localPosition = Vector3.zero;
            CharacterAppearanceApplier applier = suit.GetComponent<CharacterAppearanceApplier>();

            SerializedObject so = new SerializedObject(np);
            so.FindProperty("ownerCamera").objectReferenceValue = cam;
            so.FindProperty("ownerListener").objectReferenceValue = listener;
            so.FindProperty("remoteSuitVisualRoot").objectReferenceValue = suit;
            so.FindProperty("appearanceApplier").objectReferenceValue = applier;
            so.FindProperty("customizationCatalog").objectReferenceValue = catalog;
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, NetworkPlayerPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NetworkObject>();
        }

        private static NetworkObject BuildOrUpdateNetworkDollyPrefab()
        {
            GameObject root = new GameObject("NetworkBombDolly");
            Rigidbody rb = root.AddComponent<Rigidbody>();
            BombDollyConfigSO cfg = AssetDatabase.LoadAssetAtPath<BombDollyConfigSO>("Assets/_Project/Config/Game/BombDollyConfig.asset");
            rb.mass = cfg != null ? cfg.massKg : 380f;
            root.AddComponent<NetworkObject>();
            NetworkBombDolly netDolly = root.AddComponent<NetworkBombDolly>();

            SerializedObject so = new SerializedObject(netDolly);
            so.FindProperty("config").objectReferenceValue = cfg;
            so.FindProperty("body").objectReferenceValue = rb;
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject chassis = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chassis.name = "Chassis";
            chassis.transform.SetParent(root.transform, false);
            chassis.transform.localPosition = new Vector3(0f, 0.34f, 0f);
            chassis.transform.localScale = new Vector3(1.06f, 0.20f, 2.12f);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, NetworkDollyPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NetworkObject>();
        }

        private static NetworkObject BuildOrUpdateGeigerHunterPrefab()
        {
            GameObject root = new GameObject("GeigerHunter");
            root.AddComponent<NetworkObject>();
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.275f, 0f);
            col.size = new Vector3(0.58f, 2.55f, 0.56f);
            root.AddComponent<GeigerHunterAI>();
            root.AddComponent<HunterVentCrawler>();

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "HunterLankyPlaceholder";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 1.55f, 0f);
            body.transform.localScale = new Vector3(0.36f, 1.55f, 0.24f);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, GeigerHunterPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NetworkObject>();
        }

        private static NetworkObject BuildOrUpdateItemPrefab(WorldItemKind kind)
        {
            string path = $"{ItemsDir}/Pickup_{kind}.prefab";
            GameObject root = new GameObject($"Pickup_{kind}");
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(0.26f, 0.26f, 0.26f);

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = kind == WorldItemKind.TelemetryCore ? 6.0f : (kind == WorldItemKind.Co2Extinguisher ? 3.2f : 1.0f);
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            root.AddComponent<NetworkObject>();
            NetworkItemPickupSync sync = root.AddComponent<NetworkItemPickupSync>();
            sync.ItemKind.Value = (int)kind;
            WorldItemPickup pickup = root.AddComponent<WorldItemPickup>();
            pickup.Configure(kind, 900 + (int)kind);

            if (kind == WorldItemKind.NagantRevolver)
            {
                WorldItemFactory.BuildNagantM1895Model(root.transform, null, out _, out _, out _, out _, out _, out _, out _, 1.0f);
                col.size = new Vector3(0.14f, 0.22f, 0.34f);
            }
            else
            {
                GameObject vis = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(vis.GetComponent<Collider>());
                vis.name = "Mesh";
                vis.transform.SetParent(root.transform, false);
                vis.transform.localScale = kind == WorldItemKind.TelemetryCore ? new Vector3(0.42f, 0.34f, 0.38f)
                    : kind == WorldItemKind.Co2Extinguisher ? new Vector3(0.20f, 0.48f, 0.20f)
                    : new Vector3(0.18f, 0.22f, 0.16f);
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<NetworkObject>();
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{child}"))
            {
                AssetDatabase.CreateFolder(parent, child);
            }
        }
    }
}
