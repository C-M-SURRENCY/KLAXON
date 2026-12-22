using System.Collections.Generic;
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
    /// Generates Assets/_Project/Scenes/TitleScreen.unity with the deadpan brutalist
    /// Cold-War UI Toolkit Title Screen and puts it at Build Settings index 0.
    /// </summary>
    public static class TitleScreenSceneBuilder
    {
        private const string TitleScenePath = "Assets/_Project/Scenes/TitleScreen.unity";
        private const string TitleUxmlPath = "Assets/_Project/UI/Menu/TitleScreen.uxml";
        private const string SettingsUxmlPath = "Assets/_Project/UI/Menu/SettingsScreen.uxml";
        private const string InputActionsPath = "Assets/_Project/Input/KlaxonInputActions.inputactions";
        private const string PanelSettingsPath = "Assets/_Project/UI/KlaxonPanelSettings.asset";
        private const string SoloScenePath = "Assets/_Project/Scenes/Phase1_GreyboxTest.unity";
        private const string NetScenePath = "Assets/_Project/Scenes/Phase2_NetworkTest.unity";

        [MenuItem("KLAXON/Build Title Screen Scene")]
        public static void BuildTitleScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject camGo = new GameObject("TitleCamera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.07f, 0.06f, 1f);
            camGo.AddComponent<AudioListener>();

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
            ctrl.SetReferences(doc, null, settingsCtrl);

            EditorSceneManager.SaveScene(scene, TitleScenePath);

            // Register TitleScreen (index 0), Phase1_GreyboxTest, and Phase2_NetworkTest in Build Settings.
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(TitleScenePath, true)
            };
            if (System.IO.File.Exists(SoloScenePath)) scenes.Add(new EditorBuildSettingsScene(SoloScenePath, true));
            if (System.IO.File.Exists(NetScenePath)) scenes.Add(new EditorBuildSettingsScene(NetScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Built Title Screen at {TitleScenePath} (Build Settings index 0).");
        }
    }
}
