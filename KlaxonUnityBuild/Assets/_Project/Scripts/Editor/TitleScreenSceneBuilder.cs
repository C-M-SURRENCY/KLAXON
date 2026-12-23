using System.Collections.Generic;
using Klaxon.Networking;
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
    /// Generates Assets/_Project/Scenes/TitleScreen.unity with the deadpan brutalist Cold-War UI Toolkit
    /// Title Screen AND the persistent dual-transport Klaxon_NetworkManager (FishyFacepunch + Tugboat),
    /// and registers exact ship build order: 0 TitleScreen, 1 StagingLobby, 2 Phase1_GreyboxTest.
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

        [MenuItem("KLAXON/Build Title Screen Scene")]
        public static void BuildTitleScene()
        {
            KlaxonNetPrefabBuilder.RegisterAllPrefabs();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject camGo = new GameObject("TitleCamera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.07f, 0.06f, 1f);
            camGo.AddComponent<AudioListener>();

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
            Debug.Log($"[KLAXON] Built Title Screen + persistent Klaxon_NetworkManager at {TitleScenePath} (build order 0..2).");
        }
    }
}
