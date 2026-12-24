using System.IO;
using UnityEditor;
using UnityEngine;

namespace Klaxon.Editor
{
    /// <summary>
    /// Procedurally generates crisp, Soviet-industrial 128x128 PNG textures (zero AI-generated assets!)
    /// and saves URP/Lit .mat assets under Assets/_Project/Materials/Items/ AND Assets/_Project/Resources/Items/
    /// so all 18 shipped items + Nagant M1895 + junk doorstops share real weathered industrial surface grain
    /// compatible with the Soviet Constructivist Cel-Dither pipeline.
    /// </summary>
    public static class KlaxonItemMaterialBuilder
    {
        private const string TexDir = "Assets/_Project/Art/Items/Textures";
        private const string MatsDir = "Assets/_Project/Materials/Items";
        private const string ResDir = "Assets/_Project/Resources/Items";

        private enum PatternKind
        {
            BrushedSteel,
            PittedIron,
            BrushedBrass,
            ChippedEnamel,
            HazardStripes,
            KnurledRubber,
            StenciledPaper,
            TimberGrain,
            FrostedGlass,
            RibbedFoil,
            EmissiveGrid
        }

        [MenuItem("KLAXON/Items/Build Textured Industrial Item Materials")]
        public static void BuildAll()
        {
            EnsureFolder(TexDir);
            EnsureFolder(MatsDir);
            EnsureFolder(ResDir);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (lit == null)
            {
                Debug.LogError("[KLAXON Items] URP Lit shader not found!");
                return;
            }

            // Generate 11 deterministic Soviet industrial procedural PNG textures (128x128)
            Texture2D texSteel = BuildTexture("tex_item_chipped_steel.png", PatternKind.BrushedSteel, new Color(0.56f, 0.60f, 0.62f, 1f), new Color(0.24f, 0.27f, 0.29f, 1f), 101);
            Texture2D texIron = BuildTexture("tex_item_pitted_iron.png", PatternKind.PittedIron, new Color(0.24f, 0.26f, 0.28f, 1f), new Color(0.11f, 0.12f, 0.13f, 1f), 102);
            Texture2D texBlued = BuildTexture("tex_item_blued_steel.png", PatternKind.BrushedSteel, new Color(0.36f, 0.42f, 0.50f, 1f), new Color(0.16f, 0.19f, 0.24f, 1f), 103);
            Texture2D texBrass = BuildTexture("tex_item_brushed_brass.png", PatternKind.BrushedBrass, new Color(0.92f, 0.75f, 0.30f, 1f), new Color(0.56f, 0.42f, 0.14f, 1f), 104);
            Texture2D texOlive = BuildTexture("tex_item_olive_enamel.png", PatternKind.ChippedEnamel, new Color(0.32f, 0.39f, 0.27f, 1f), new Color(0.19f, 0.22f, 0.17f, 1f), 105);
            Texture2D texRed = BuildTexture("tex_item_red_enamel.png", PatternKind.ChippedEnamel, new Color(0.84f, 0.19f, 0.15f, 1f), new Color(0.42f, 0.12f, 0.10f, 1f), 106);
            Texture2D texOrange = BuildTexture("tex_item_orange_armor.png", PatternKind.ChippedEnamel, new Color(0.92f, 0.48f, 0.12f, 1f), new Color(0.52f, 0.24f, 0.08f, 1f), 107);
            Texture2D texTeal = BuildTexture("tex_item_canteen_teal.png", PatternKind.ChippedEnamel, new Color(0.28f, 0.45f, 0.40f, 1f), new Color(0.16f, 0.24f, 0.22f, 1f), 108);
            Texture2D texHazard = BuildTexture("tex_item_hazard_stripe.png", PatternKind.HazardStripes, new Color(0.92f, 0.68f, 0.16f, 1f), new Color(0.12f, 0.12f, 0.11f, 1f), 109);
            Texture2D texRubber = BuildTexture("tex_item_knurled_rubber.png", PatternKind.KnurledRubber, new Color(0.18f, 0.19f, 0.20f, 1f), new Color(0.08f, 0.085f, 0.09f, 1f), 110);
            Texture2D texPaper = BuildTexture("tex_item_stenciled_paper.png", PatternKind.StenciledPaper, new Color(0.86f, 0.81f, 0.68f, 1f), new Color(0.56f, 0.48f, 0.34f, 1f), 111);
            Texture2D texManila = BuildTexture("tex_item_dossier_manila.png", PatternKind.StenciledPaper, new Color(0.74f, 0.60f, 0.39f, 1f), new Color(0.46f, 0.34f, 0.20f, 1f), 112);
            Texture2D texWood = BuildTexture("tex_item_soviet_wood.png", PatternKind.TimberGrain, new Color(0.40f, 0.24f, 0.13f, 1f), new Color(0.20f, 0.11f, 0.06f, 1f), 113);
            Texture2D texGlass = BuildTexture("tex_item_tinted_glass.png", PatternKind.FrostedGlass, new Color(0.74f, 0.84f, 0.78f, 1f), new Color(0.48f, 0.60f, 0.56f, 1f), 114);
            Texture2D texFoil = BuildTexture("tex_item_thermal_foil.png", PatternKind.RibbedFoil, new Color(0.78f, 0.85f, 0.90f, 1f), new Color(0.46f, 0.54f, 0.60f, 1f), 115);
            Texture2D texEmissive = BuildTexture("tex_item_emissive_grid.png", PatternKind.EmissiveGrid, new Color(1.0f, 1.0f, 1.0f, 1f), new Color(0.72f, 0.76f, 0.74f, 1f), 116);

            // Save all 18 reusable industrial URP materials into Materials/Items AND Resources/Items
            SaveItemMat("Mat_Item_ChippedSteel", lit, texSteel, new Color(0.78f, 0.82f, 0.84f, 1f), 0.70f, 0.48f);
            SaveItemMat("Mat_Item_DarkIron", lit, texIron, new Color(0.68f, 0.70f, 0.72f, 1f), 0.64f, 0.34f);
            SaveItemMat("Mat_Item_BluedSteel", lit, texBlued, new Color(0.86f, 0.90f, 0.96f, 1f), 0.58f, 0.58f);
            SaveItemMat("Mat_Item_BrushedBrass", lit, texBrass, Color.white, 0.78f, 0.64f);
            SaveItemMat("Mat_Item_OliveEnamel", lit, texOlive, Color.white, 0.18f, 0.30f);
            SaveItemMat("Mat_Item_RedEnamel", lit, texRed, Color.white, 0.22f, 0.42f);
            SaveItemMat("Mat_Item_OrangeArmor", lit, texOrange, Color.white, 0.28f, 0.44f);
            SaveItemMat("Mat_Item_CanteenTeal", lit, texTeal, Color.white, 0.42f, 0.38f);
            SaveItemMat("Mat_Item_HazardStripe", lit, texHazard, Color.white, 0.14f, 0.36f);
            SaveItemMat("Mat_Item_KnurledRubber", lit, texRubber, Color.white, 0.06f, 0.18f);
            SaveItemMat("Mat_Item_StenciledPaper", lit, texPaper, Color.white, 0.02f, 0.18f);
            SaveItemMat("Mat_Item_DossierManila", lit, texManila, Color.white, 0.02f, 0.16f);
            SaveItemMat("Mat_Item_SovietWood", lit, texWood, Color.white, 0.04f, 0.26f);
            SaveItemMat("Mat_Item_TintedGlass", lit, texGlass, Color.white, 0.14f, 0.88f);
            SaveItemMat("Mat_Item_ThermalFoil", lit, texFoil, Color.white, 0.74f, 0.72f);
            SaveItemMat("Mat_Item_SilverTape", lit, texFoil, new Color(0.82f, 0.84f, 0.86f, 1f), 0.38f, 0.54f);
            SaveItemMat("Mat_Item_IsotopeGlow", lit, texEmissive, new Color(0.24f, 0.96f, 0.44f, 1f), 0.12f, 0.65f, new Color(0.24f, 0.96f, 0.44f, 1f) * 1.95f);
            SaveItemMat("Mat_Item_EmissiveLens", lit, texEmissive, new Color(1.0f, 0.94f, 0.76f, 1f), 0.10f, 0.72f, new Color(1.0f, 0.92f, 0.72f, 1f) * 1.45f);
            SaveItemMat("Mat_Item_EmissiveAmber", lit, texEmissive, new Color(1.0f, 0.74f, 0.22f, 1f), 0.12f, 0.65f, new Color(1.0f, 0.72f, 0.18f, 1f) * 1.65f);
            SaveItemMat("Mat_Item_CryoBlue", lit, texEmissive, new Color(0.20f, 0.78f, 0.94f, 1f), 0.16f, 0.68f, new Color(0.18f, 0.76f, 0.92f, 1f) * 0.55f);
            SaveItemMat("Mat_Item_ThermiteRed", lit, texRed, new Color(1.0f, 0.46f, 0.22f, 1f), 0.20f, 0.46f, new Color(0.95f, 0.32f, 0.12f, 1f) * 0.55f);
            SaveItemMat("Mat_Item_NagantBrass", lit, texBrass, new Color(1.0f, 0.84f, 0.30f, 1f), 0.72f, 0.68f, new Color(0.90f, 0.68f, 0.18f, 1f) * 0.18f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[KLAXON Items] Built 16 procedural Soviet industrial PNG textures and 22 saved textured URP .mat assets (Materials/Items + Resources/Items).");
        }

        private static Texture2D BuildTexture(string fileName, PatternKind pattern, Color lightCol, Color darkCol, int seed)
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var rng = new System.Random(seed);
            float[] rowJitter = new float[size];
            for (int i = 0; i < size; i++) rowJitter[i] = (float)rng.NextDouble();

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float h = Hash01(x, y, seed);
                    float n = ValueNoise(u * 8f, v * 8f, seed);
                    float fine = ValueNoise(u * 24f, v * 24f, seed + 17);
                    float t = 0.5f;

                    switch (pattern)
                    {
                        case PatternKind.BrushedSteel:
                            t = Mathf.Clamp01(0.52f + (rowJitter[y] - 0.5f) * 0.24f + (fine - 0.5f) * 0.22f + (h - 0.5f) * 0.08f);
                            // Occasional faint steel edge scratch
                            if ((x + y * 3) % 47 == 0 && fine > 0.62f) t = Mathf.Clamp01(t + 0.28f);
                            break;

                        case PatternKind.PittedIron:
                            t = Mathf.Clamp01(0.45f + (n - 0.5f) * 0.45f + (fine - 0.5f) * 0.30f);
                            if (fine < 0.24f) t *= 0.55f;
                            break;

                        case PatternKind.BrushedBrass:
                            float lathe = Mathf.Sin(v * Mathf.PI * 32f) * 0.08f + (rowJitter[y] - 0.5f) * 0.16f;
                            t = Mathf.Clamp01(0.62f + lathe + (n - 0.5f) * 0.24f);
                            break;

                        case PatternKind.ChippedEnamel:
                            t = Mathf.Clamp01(0.76f + (n - 0.5f) * 0.20f + (fine - 0.5f) * 0.12f);
                            // Chipped paint spots near tile borders revealing dark primer
                            bool borderChip = (x < 6 || x > size - 7 || y < 6 || y > size - 7) && fine < 0.42f;
                            if (borderChip || (n < 0.18f && fine < 0.35f)) t = 0.18f;
                            break;

                        case PatternKind.HazardStripes:
                            float stripe = Mathf.Repeat((u + v) * 4.0f, 1.0f);
                            t = stripe < 0.52f ? (0.86f - fine * 0.14f) : (0.14f + fine * 0.10f);
                            if (n < 0.20f) t = Mathf.Lerp(t, 0.35f, 0.35f); // scuffed paint wear
                            break;

                        case PatternKind.KnurledRubber:
                            int dx = (x + y) % 8;
                            int dy = (x - y + 256) % 8;
                            bool groove = dx == 0 || dy == 0;
                            t = groove ? 0.18f : Mathf.Clamp01(0.68f + (fine - 0.5f) * 0.18f);
                            break;

                        case PatternKind.StenciledPaper:
                            t = Mathf.Clamp01(0.84f + (n - 0.5f) * 0.16f + (h - 0.5f) * 0.06f);
                            // Ruled industrial ledger lines + faded border frame
                            if (y % 16 == 0 && x > 10 && x < size - 10) t -= 0.18f;
                            if (x == 12 || x == size - 13 || y == 12 || y == size - 13) t -= 0.24f;
                            // Subtle Soviet corner stamp smudge
                            if (x > 84 && x < 114 && y > 88 && y < 106 && fine > 0.35f) t -= 0.28f;
                            break;

                        case PatternKind.TimberGrain:
                            float grain = Mathf.Sin((u * 14f + n * 2.4f) * Mathf.PI * 2f) * 0.25f;
                            t = Mathf.Clamp01(0.55f + grain + (fine - 0.5f) * 0.18f);
                            if (x % 32 == 0) t *= 0.62f; // plank seam
                            break;

                        case PatternKind.FrostedGlass:
                            t = Mathf.Clamp01(0.64f + Mathf.Sin((u - v) * Mathf.PI * 4f) * 0.14f + (n - 0.5f) * 0.24f);
                            break;

                        case PatternKind.RibbedFoil:
                            float rib = Mathf.Sin(u * Mathf.PI * 24f) * 0.18f + Mathf.Sin(v * Mathf.PI * 16f) * 0.10f;
                            t = Mathf.Clamp01(0.65f + rib + (fine - 0.5f) * 0.16f);
                            break;

                        case PatternKind.EmissiveGrid:
                            bool grid = (x % 16 == 0) || (y % 16 == 0);
                            t = grid ? 0.42f : Mathf.Clamp01(0.88f + (fine - 0.5f) * 0.12f);
                            break;
                    }

                    Color c = Color.Lerp(darkCol, lightCol, Mathf.Clamp01(t));
                    c.a = 1f;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            string path = $"{TexDir}/{fileName}";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Default;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.filterMode = FilterMode.Bilinear;
                imp.mipmapEnabled = true;
                imp.maxTextureSize = 256;
                imp.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void SaveItemMat(
            string matName, Shader sh, Texture2D tex, Color baseCol,
            float metallic, float smoothness, Color? emission = null)
        {
            SaveOne($"{MatsDir}/{matName}.mat", sh, tex, baseCol, metallic, smoothness, emission);
            SaveOne($"{ResDir}/{matName}.mat", sh, tex, baseCol, metallic, smoothness, emission);
        }

        private static void SaveOne(
            string path, Shader sh, Texture2D tex, Color baseCol,
            float metallic, float smoothness, Color? emission)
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

            m.SetColor("_BaseColor", baseCol);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            if (tex != null)
            {
                m.SetTexture("_BaseMap", tex);
                m.mainTexture = tex;
            }

            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(m);
        }

        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                int n = x * 374761393 + y * 668265263 + seed * 1442695041;
                n = (n ^ (n >> 13)) * 1274126177;
                return ((n ^ (n >> 16)) & 0x7FFFFFFF) / (float)0x7FFFFFFF;
            }
        }

        private static float ValueNoise(float x, float y, int seed)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash01(ix, iy, seed);
            float b = Hash01(ix + 1, iy, seed);
            float c = Hash01(ix, iy + 1, seed);
            float d = Hash01(ix + 1, iy + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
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
