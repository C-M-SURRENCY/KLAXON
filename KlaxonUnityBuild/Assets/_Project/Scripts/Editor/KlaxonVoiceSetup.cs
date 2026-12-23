using Klaxon.Voice;
using UnityEditor;
using UnityEngine;

namespace Klaxon.Editor
{
    /// <summary>
    /// Ensures macOS microphone usage description is persisted in ProjectSettings/ProjectSettings.asset
    /// so macOS TCC prompts cleanly instead of silently failing microphone capture.
    /// </summary>
    public static class KlaxonVoiceSetup
    {
        [MenuItem("KLAXON/Voice/Apply macOS Mic Permission")]
        public static void ApplyMacMicrophonePermission()
        {
            PlayerSettings.macOS.microphoneUsageDescription = VoiceConstants.MacMicrophoneUsageDescription;
            AssetDatabase.SaveAssets();
            Debug.Log($"[KLAXON Voice] Set PlayerSettings.macOS.microphoneUsageDescription = \"{PlayerSettings.macOS.microphoneUsageDescription}\"");
        }
    }
}
