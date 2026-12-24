using Klaxon.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Klaxon.Editor
{
    /// <summary>
    /// Creates and wires KLAXON's Render Graph-compatible FullScreenPassRendererFeature
    /// ("KlaxonCelDitherPass"), StylizedLookConfig.asset, KlaxonPosterizeDither.mat,
    /// and tunes ScreenSpaceAmbientOcclusion on PC_Renderer.asset cleanly via Unity serialization.
    /// Never uses deprecated Execute/cameraColorTarget APIs.
    /// </summary>
    public static class StylizedLookAssetBuilder
    {
        public const string ShaderPath = "Assets/_Project/Shaders/KlaxonPosterizeDither.shader";
        public const string MaterialPath = "Assets/_Project/Art/Stylized/KlaxonPosterizeDither.mat";
        public const string ConfigPath = "Assets/_Project/Config/Game/StylizedLookConfig.asset";
        public const string RendererPath = "Assets/Settings/PC_Renderer.asset";
        public const string FeatureName = "KlaxonCelDitherPass";

        [MenuItem("KLAXON/Build Stylized Cel-Dither Pipeline")]
        public static (StylizedLookConfigSO config, Material mat) BuildPipelineAssets()
        {
            EnsureFolders();

            Shader shader = Shader.Find("Klaxon/PosterizeDither");
            if (shader == null)
            {
                AssetDatabase.ImportAsset(ShaderPath, ImportAssetOptions.ForceSynchronousImport);
                shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            }

            if (shader == null)
            {
                Debug.LogError($"[KLAXON] Shader not found at {ShaderPath}!");
                return (null, null);
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                mat.name = "KlaxonPosterizeDither";
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            StylizedLookConfigSO cfg = AssetDatabase.LoadAssetAtPath<StylizedLookConfigSO>(ConfigPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<StylizedLookConfigSO>();
                AssetDatabase.CreateAsset(cfg, ConfigPath);
            }

            ApplyConfigToMaterial(cfg, mat);
            ConfigurePcRenderer(mat);

            EditorUtility.SetDirty(cfg);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Built stylized cel-dither pipeline: {ConfigPath}, {MaterialPath}, {RendererPath}.");
            return (cfg, mat);
        }

        private static void ApplyConfigToMaterial(StylizedLookConfigSO cfg, Material mat)
        {
            mat.SetFloat("_EffectEnabled", cfg.enabledByDefault ? 1f : 0f);
            mat.SetFloat("_PosterizeSteps", cfg.posterizeSteps);
            mat.SetFloat("_PosterizeStrength", cfg.posterizeStrength);
            mat.SetFloat("_BandSharpness", cfg.bandSharpness);
            mat.SetFloat("_DitherStrength", cfg.ditherStrength);
            mat.SetFloat("_RimCrispness", cfg.rimCrispness);
            mat.SetFloat("_DarkAnchorStrength", cfg.darkAnchorStrength);
            mat.SetColor("_DeepShadowAnchor", cfg.deepShadowAnchorColor.linear);
            mat.SetFloat("_OutlineStrength", cfg.outlineStrength);
            mat.SetFloat("_OutlineDepthThreshold", cfg.outlineDepthThreshold);
            mat.SetFloat("_OutlineNormalThreshold", cfg.outlineNormalThreshold);
            mat.SetFloat("_OutlineFadeStart", cfg.outlineFadeStartM);
            mat.SetFloat("_OutlineFadeEnd", cfg.outlineFadeEndM);
            mat.SetColor("_InkColor", cfg.inkColor.linear);
        }

        private static void ConfigurePcRenderer(Material passMat)
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (rendererData == null)
            {
                Debug.LogWarning($"[KLAXON] Renderer data not found at {RendererPath}.");
                return;
            }

            FullScreenPassRendererFeature existingFeature = null;

            foreach (ScriptableRendererFeature f in rendererData.rendererFeatures)
            {
                if (f == null) continue;

                // Tune existing ScreenSpaceAmbientOcclusion via SerializedObject:
                // Downsample: true, Intensity: 0.55, Radius: 0.35, DirectLightingStrength: 0.25
                if (f.GetType().Name == "ScreenSpaceAmbientOcclusion")
                {
                    SerializedObject ssaoSo = new SerializedObject(f);
                    SerializedProperty settings = ssaoSo.FindProperty("m_Settings");
                    if (settings != null)
                    {
                        SerializedProperty pDown = settings.FindPropertyRelative("Downsample");
                        SerializedProperty pInt = settings.FindPropertyRelative("Intensity");
                        SerializedProperty pRad = settings.FindPropertyRelative("Radius");
                        SerializedProperty pDir = settings.FindPropertyRelative("DirectLightingStrength");
                        if (pDown != null) pDown.boolValue = true;
                        if (pInt != null) pInt.floatValue = 0.55f;
                        if (pRad != null) pRad.floatValue = 0.35f;
                        if (pDir != null) pDir.floatValue = 0.25f;
                    }

                    ssaoSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(f);
                }

                if (f is FullScreenPassRendererFeature fs && f.name == FeatureName)
                {
                    existingFeature = fs;
                }
            }

            if (existingFeature == null)
            {
                existingFeature = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
                existingFeature.name = FeatureName;
                AssetDatabase.AddObjectToAsset(existingFeature, rendererData);
                rendererData.rendererFeatures.Add(existingFeature);
            }

            existingFeature.SetActive(true);
            existingFeature.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingPostProcessing;
            existingFeature.fetchColorBuffer = true;
            existingFeature.requirements = ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal;
            existingFeature.passMaterial = passMat;
            existingFeature.passIndex = 0;
            existingFeature.bindDepthStencilAttachment = false;

            rendererData.SetDirty();
            EditorUtility.SetDirty(existingFeature);
            EditorUtility.SetDirty(rendererData);
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Shaders")) AssetDatabase.CreateFolder("Assets/_Project", "Shaders");
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Art/Stylized")) AssetDatabase.CreateFolder("Assets/_Project/Art", "Stylized");
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Config")) AssetDatabase.CreateFolder("Assets/_Project", "Config");
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Config/Game")) AssetDatabase.CreateFolder("Assets/_Project/Config", "Game");
        }
    }
}
