using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace Klaxon.Editor
{
    /// <summary>
    /// Creates Assets/_Project/Resources/KlaxonMixer.mixer with Master, SFX, Ambient, Siren, VOIP, UI
    /// groups and exposes MasterVol, SfxVol, AmbientVol, SirenVol, VoiceVol, UiVol parameters.
    /// </summary>
    public static class KlaxonSettingsAssetBuilder
    {
        public const string MixerPath = "Assets/_Project/Resources/KlaxonMixer.mixer";

        [MenuItem("KLAXON/Build Settings AudioMixer")]
        public static void BuildMixer()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Resources"))
            {
                AssetDatabase.CreateFolder("Assets/_Project", "Resources");
            }

            AudioMixer existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (existing != null)
            {
                Debug.Log($"[KLAXON] AudioMixer already exists at {MixerPath}");
                return;
            }

            Type ctrlType = Type.GetType("UnityEditor.Audio.AudioMixerController, UnityEditor");
            if (ctrlType == null)
            {
                Debug.LogError("[KLAXON] AudioMixerController type unavailable.");
                return;
            }

            MethodInfo createMethod = ctrlType.GetMethod("CreateMixerControllerAtPath", BindingFlags.Public | BindingFlags.Static);
            object controller = createMethod?.Invoke(null, new object[] { MixerPath });
            if (controller == null)
            {
                Debug.LogError("[KLAXON] Failed to create AudioMixerController.");
                return;
            }

            var masterGroup = ctrlType.GetProperty("masterGroup")?.GetValue(controller) as AudioMixerGroup;
            MethodInfo createNewGroup = ctrlType.GetMethod("CreateNewGroup", new[] { typeof(string), typeof(bool) });
            MethodInfo addChild = ctrlType.GetMethod("AddChildToParent");
            MethodInfo exposeParam = ctrlType.GetMethod("AddExposedParameter");

            ExposeVolume(ctrlType, exposeParam, controller, masterGroup, "MasterVol");

            string[] names = { "SFX", "Ambient", "Siren", "VOIP", "UI" };
            string[] exposed = { "SfxVol", "AmbientVol", "SirenVol", "VoiceVol", "UiVol" };

            for (int i = 0; i < names.Length; i++)
            {
                object child = createNewGroup?.Invoke(controller, new object[] { names[i], false });
                if (child != null && masterGroup != null)
                {
                    addChild?.Invoke(controller, new object[] { child, masterGroup });
                    ExposeVolume(ctrlType, exposeParam, controller, child as AudioMixerGroup, exposed[i]);
                }
            }

            EditorUtility.SetDirty((UnityEngine.Object)controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Created AudioMixer at {MixerPath} with MasterVol/SfxVol/AmbientVol/SirenVol/VoiceVol/UiVol.");
        }

        private static void ExposeVolume(Type ctrlType, MethodInfo exposeMethod, object controller, AudioMixerGroup group, string paramName)
        {
            if (group == null || exposeMethod == null)
            {
                return;
            }

            Type groupType = group.GetType();
            PropertyInfo cachedVolProp = groupType.GetProperty("cachedVolume", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            // Fallback: use AudioMixerGroup's exposed volume GUID via reflection on AudioMixerController.
            MethodInfo getGuid = groupType.GetMethod("GetGUIDForVolume", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            object guidObj = getGuid?.Invoke(group, null);
            if (guidObj == null)
            {
                return;
            }

            Type paramType = Type.GetType("UnityEditor.Audio.AudioMixerGroupController, UnityEditor");
            _ = paramType;
            _ = cachedVolProp;

            // Create ExposedAudioParameter struct cleanly via reflection.
            Type expType = Type.GetType("UnityEditor.Audio.ExposedAudioParameter, UnityEditor");
            if (expType == null)
            {
                return;
            }

            object exp = Activator.CreateInstance(expType);
            expType.GetField("guid")?.SetValue(exp, guidObj);
            expType.GetField("name")?.SetValue(exp, paramName);

            PropertyInfo exposedParamsProp = ctrlType.GetProperty("exposedParameters");
            Array current = exposedParamsProp?.GetValue(controller) as Array;
            int oldLen = current != null ? current.Length : 0;
            Array next = Array.CreateInstance(expType, oldLen + 1);
            if (current != null && oldLen > 0)
            {
                Array.Copy(current, next, oldLen);
            }

            next.SetValue(exp, oldLen);
            exposedParamsProp?.SetValue(controller, next);
        }
    }
}
