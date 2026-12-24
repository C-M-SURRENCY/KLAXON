using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Klaxon.Editor
{
    /// <summary>
    /// Creates saved URP Particles/Unlit textures &amp; Material assets under Assets/_Project/Materials/VFX/
    /// and Assets/_Project/Resources/VFX/ so standalone Windows &amp; macOS builds NEVER render magenta smoke/sparks,
    /// and registers all required runtime URP &amp; Klaxon shaders in ProjectSettings/GraphicsSettings.asset Always Included Shaders.
    /// </summary>
    public static class KlaxonVfxAssetBuilder
    {
        private const string MatsDir = "Assets/_Project/Materials/VFX";
        private const string ResDir = "Assets/_Project/Resources/VFX";

        private static readonly string[] RequiredAlwaysIncludedShaders =
        {
            "Universal Render Pipeline/Particles/Unlit",
            "Universal Render Pipeline/Particles/Lit",
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Lit",
            "Klaxon/PosterizeDither",
            "Klaxon/MirrorGlass",
            "Klaxon/DepthTestedText",
            "Klaxon/OvercastSovietSkybox"
        };

        [MenuItem("KLAXON/VFX/Build VFX Materials & Always-Included Shaders")]
        public static void BuildAll()
        {
            EnsureFolder(MatsDir);
            EnsureFolder(ResDir);

            Texture2D puffTex = SaveSoftRadialTexture($"{MatsDir}/vfx_soft_puff.png", 64, 1.85f);
            Texture2D sparkTex = SaveSoftRadialTexture($"{MatsDir}/vfx_spark_streak.png", 32, 1.25f);

            Shader partUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (partUnlit == null)
            {
                Debug.LogError("[KLAXON VFX] Could not find 'Universal Render Pipeline/Particles/Unlit' shader!");
                return;
            }

            // Save canonical master assets in Materials/VFX AND Resources/VFX for runtime Resources.Load
            CreateAndSaveParticleMat("Mat_VFX_CorditeSmoke", partUnlit, puffTex, new Color(0.80f, 0.80f, 0.78f, 0.50f), additive: false);
            CreateAndSaveParticleMat("Mat_VFX_ImpactSparks", partUnlit, sparkTex, new Color(1.00f, 0.82f, 0.36f, 1.00f) * 2.6f, additive: true);
            CreateAndSaveParticleMat("Mat_VFX_SteamPuff", partUnlit, puffTex, new Color(0.90f, 0.92f, 0.92f, 0.45f), additive: false);
            CreateAndSaveParticleMat("Mat_VFX_DustPuff", partUnlit, puffTex, new Color(0.56f, 0.58f, 0.56f, 0.38f), additive: false);
            CreateAndSaveParticleMat("Mat_VFX_DustMotes", partUnlit, puffTex, new Color(0.90f, 0.92f, 0.86f, 0.32f), additive: false);
            CreateAndSaveParticleMat("Mat_VFX_WaterSpray", partUnlit, puffTex, new Color(0.68f, 0.80f, 0.86f, 0.42f), additive: false);
            CreateAndSaveParticleMat("Mat_VFX_SlapSparks", partUnlit, sparkTex, new Color(1.00f, 0.74f, 0.28f, 1.00f) * 2.4f, additive: true);
            CreateAndSaveParticleMat("Mat_VFX_EmberGlow", partUnlit, sparkTex, new Color(1.00f, 0.36f, 0.14f, 1.00f) * 2.8f, additive: true);
            CreateAndSaveParticleMat("Mat_VFX_FlashlightBeam", partUnlit, puffTex, new Color(0.92f, 0.90f, 0.82f, 0.14f), additive: true);

            if (urpUnlit != null)
            {
                CreateAndSaveUnlitLineMat("Mat_VFX_TracerLine", urpUnlit, new Color(1.00f, 0.86f, 0.48f, 0.95f) * 2.2f);
            }

            RegisterAlwaysIncludedShaders();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[KLAXON VFX] Built 10 saved URP VFX materials (Materials/VFX + Resources/VFX) and registered Always Included Shaders!");
        }

        private static Texture2D SaveSoftRadialTexture(string assetPath, int size, float falloffPow)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float a = Mathf.Pow(1f - r, falloffPow);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Default;
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.mipmapEnabled = false;
                imp.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static void CreateAndSaveParticleMat(string matName, Shader sh, Texture2D tex, Color baseCol, bool additive)
        {
            SaveOne($"{MatsDir}/{matName}.mat", sh, tex, baseCol, additive);
            SaveOne($"{ResDir}/{matName}.mat", sh, tex, baseCol, additive);
        }

        private static void SaveOne(string path, Shader sh, Texture2D tex, Color baseCol, bool additive)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            else
            {
                m.shader = sh;
            }

            m.SetFloat("_Surface", 1f); // Transparent
            m.SetFloat("_Blend", additive ? 2f : 0f); // 0=Alpha, 2=Additive
            m.SetFloat("_AlphaClip", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHATEST_ON");
            if (additive)
            {
                m.EnableKeyword("_ALPHABLEND_ON");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.One);
                m.renderQueue = (int)RenderQueue.Transparent + 50;
            }
            else
            {
                m.DisableKeyword("_ALPHABLEND_ON");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.renderQueue = (int)RenderQueue.Transparent;
            }

            m.SetInt("_ZWrite", 0);
            m.SetColor("_BaseColor", baseCol);
            if (tex != null)
            {
                m.SetTexture("_BaseMap", tex);
                m.mainTexture = tex;
            }

            EditorUtility.SetDirty(m);
        }

        private static void CreateAndSaveUnlitLineMat(string matName, Shader sh, Color baseCol)
        {
            string[] paths = { $"{MatsDir}/{matName}.mat", $"{ResDir}/{matName}.mat" };
            foreach (string path in paths)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    m = new Material(sh);
                    AssetDatabase.CreateAsset(m, path);
                }
                else
                {
                    m.shader = sh;
                }

                m.SetFloat("_Surface", 1f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.One);
                m.SetInt("_ZWrite", 0);
                m.renderQueue = (int)RenderQueue.Transparent + 60;
                m.SetColor("_BaseColor", baseCol);
                EditorUtility.SetDirty(m);
            }
        }

        private static void RegisterAlwaysIncludedShaders()
        {
            Object[] gfxAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (gfxAssets == null || gfxAssets.Length == 0) return;

            SerializedObject so = new SerializedObject(gfxAssets[0]);
            SerializedProperty arr = so.FindProperty("m_AlwaysIncludedShaders");
            if (arr == null || !arr.isArray) return;

            var existing = new HashSet<Shader>();
            for (int i = 0; i < arr.arraySize; i++)
            {
                Shader s = arr.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                if (s != null) existing.Add(s);
            }

            int added = 0;
            for (int i = 0; i < RequiredAlwaysIncludedShaders.Length; i++)
            {
                Shader sh = Shader.Find(RequiredAlwaysIncludedShaders[i]);
                if (sh == null || existing.Contains(sh)) continue;
                int idx = arr.arraySize;
                arr.InsertArrayElementAtIndex(idx);
                arr.GetArrayElementAtIndex(idx).objectReferenceValue = sh;
                existing.Add(sh);
                added++;
            }

            if (added > 0)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log($"[KLAXON VFX] Added {added} shader(s) to ProjectSettings/GraphicsSettings.asset Always Included Shaders.");
            }
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(cur, parts[i]);
                }

                cur = next;
            }
        }
    }
}
