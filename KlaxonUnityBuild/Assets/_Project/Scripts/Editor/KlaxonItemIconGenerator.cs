using System.Collections.Generic;
using System.IO;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Items;
using UnityEditor;
using UnityEngine;

namespace Klaxon.Editor
{
    /// <summary>
    /// Procedural Soviet Stencil 2D Icon &amp; ItemDefinitionSO Generator for KLAXON.
    /// Produces 18 unique, crisp, 2x2 supersampled anti-aliased 128x128 transparent-background PNG icons
    /// in Assets/_Project/UI/Icons/, imports them as Sprites, updates all 18 ItemDefinitionSO assets
    /// in Assets/_Project/Data/Items/, and populates Assets/_Project/Resources/KlaxonItemIcons.asset.
    /// Zero AI-generated art: deterministic geometric SDF stencil rasterizer with clean swap slots.
    /// </summary>
    public static class KlaxonItemIconGenerator
    {
        public const string IconsDir = "Assets/_Project/UI/Icons";
        public const string DataItemsDir = "Assets/_Project/Data/Items";
        public const string ResourcesDir = "Assets/_Project/Resources";
        public const string CatalogAssetPath = "Assets/_Project/Resources/KlaxonItemIcons.asset";

        private const int Size = 128;

        // Unified Soviet stencil ink palette (high contrast over charcoal UI surfaces)
        private static readonly Color InkCream  = new Color(0.91f, 0.87f, 0.76f, 1f);
        private static readonly Color InkDark   = new Color(0.09f, 0.10f, 0.09f, 1f);
        private static readonly Color InkRed    = new Color(0.84f, 0.24f, 0.19f, 1f);
        private static readonly Color InkAmber  = new Color(0.91f, 0.68f, 0.24f, 1f);
        private static readonly Color InkTeal   = new Color(0.28f, 0.76f, 0.78f, 1f);
        private static readonly Color InkGreen  = new Color(0.32f, 0.88f, 0.42f, 1f);
        private static readonly Color InkOlive  = new Color(0.46f, 0.54f, 0.36f, 1f);
        private static readonly Color InkSteel  = new Color(0.66f, 0.69f, 0.66f, 1f);

        private readonly struct ItemMeta
        {
            public readonly WorldItemKind Kind;
            public readonly string Id;
            public readonly string DisplayName;
            public readonly CarryType Carry;
            public readonly int ShopCost;
            public readonly int ValueMin;
            public readonly int ValueMax;

            public ItemMeta(WorldItemKind k, string id, string name, CarryType carry, int cost, int vmin, int vmax)
            {
                Kind = k; Id = id; DisplayName = name; Carry = carry;
                ShopCost = cost; ValueMin = vmin; ValueMax = vmax;
            }
        }

        private static readonly ItemMeta[] All18Items =
        {
            // 14 Quartermaster store items
            new ItemMeta(WorldItemKind.RubberDoorWedge,  "rubber_wedge",      "Rubber Wedge",       CarryType.OneHand,  30,   0,   0),
            new ItemMeta(WorldItemKind.CartBell,         "cart_bell",         "Cart Bell",          CarryType.OneHand,  35,   0,   0),
            new ItemMeta(WorldItemKind.VodkaFlask,       "vodka_flask",       "Vodka Flask",        CarryType.OneHand,  40,   0,   0),
            new ItemMeta(WorldItemKind.SovietFlashlight, "soviet_flashlight", "Soviet Flashlight",  CarryType.OneHand,  45,   0,   0),
            new ItemMeta(WorldItemKind.SignalFlare,      "signal_flare",      "Signal Flare",       CarryType.OneHand,  50,   0,   0),
            new ItemMeta(WorldItemKind.DuctTape,         "duct_tape",         "Duct Tape",          CarryType.OneHand,  55,   0,   0),
            new ItemMeta(WorldItemKind.Canteen,          "canteen",           "Canteen",            CarryType.OneHand,  60,   0,   0),
            new ItemMeta(WorldItemKind.WheelGrease,      "wheel_grease",      "Wheel Grease",       CarryType.OneHand,  65,   0,   0),
            new ItemMeta(WorldItemKind.ThermiteFlare,    "thermite_flare",    "Thermite Flare",     CarryType.OneHand,  70,   0,   0),
            new ItemMeta(WorldItemKind.CoolantPatch,     "coolant_patch",     "Coolant Patch",      CarryType.OneHand,  75,   0,   0),
            new ItemMeta(WorldItemKind.WindUpTimer,      "windup_timer",      "Wind-Up Timer",      CarryType.OneHand,  85,   0,   0),
            new ItemMeta(WorldItemKind.GramophoneRadio,  "gramophone_radio",  "Field Radio",        CarryType.OneHand,  95,   0,   0),
            new ItemMeta(WorldItemKind.Co2Extinguisher,  "co2_extinguisher",  "CO2 Extinguisher",   CarryType.TwoHand, 120,   0,   0),
            new ItemMeta(WorldItemKind.NagantRevolver,   "nagant_m1895",      "Nagant M1895",       CarryType.OneHand, 180,   0,   0),
            // 4 Bunker salvage items
            new ItemMeta(WorldItemKind.FilmReel,         "film_reel",         "Film Reel",          CarryType.OneHand,   0, 120, 120),
            new ItemMeta(WorldItemKind.ClassifiedDossier,"classified_dossier","Classified Dossier", CarryType.OneHand,   0, 180, 180),
            new ItemMeta(WorldItemKind.IsotopeVial,      "isotope_vial",      "Isotope Vial",       CarryType.OneHand,   0, 260, 260),
            new ItemMeta(WorldItemKind.TelemetryCore,    "telemetry_core",    "Telemetry Core",     CarryType.TwoHand,   0, 420, 420)
        };

        [MenuItem("KLAXON/Items/Generate 18 Stencil Icons & Definitions")]
        public static int GenerateAll()
        {
            EnsureFolder("Assets/_Project/UI", "Icons");
            EnsureFolder("Assets/_Project", "Data");
            EnsureFolder("Assets/_Project/Data", "Items");
            EnsureFolder("Assets/_Project", "Resources");

            // Pass 1: rasterize & write all 18 PNGs to disk
            var pngPaths = new string[All18Items.Length];
            for (int i = 0; i < All18Items.Length; i++)
            {
                WorldItemKind kind = All18Items[i].Kind;
                string assetPath = $"{IconsDir}/Icon_{kind}.png";
                pngPaths[i] = assetPath;
                Texture2D tex = RasterizeIcon(kind);
                byte[] png = tex.EncodeToPNG();
                Object.DestroyImmediate(tex);
                File.WriteAllBytes(assetPath, png);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Pass 2: configure every TextureImporter as crisp Sprite
            for (int i = 0; i < pngPaths.Length; i++)
            {
                TextureImporter imp = AssetImporter.GetAtPath(pngPaths[i]) as TextureImporter;
                if (imp == null) continue;
                bool dirty = false;
                if (imp.textureType != TextureImporterType.Sprite) { imp.textureType = TextureImporterType.Sprite; dirty = true; }
                if (imp.spriteImportMode != SpriteImportMode.Single) { imp.spriteImportMode = SpriteImportMode.Single; dirty = true; }
                if (!Mathf.Approximately(imp.spritePixelsPerUnit, 128f)) { imp.spritePixelsPerUnit = 128f; dirty = true; }
                if (!imp.alphaIsTransparency) { imp.alphaIsTransparency = true; dirty = true; }
                if (imp.mipmapEnabled) { imp.mipmapEnabled = false; dirty = true; }
                if (imp.filterMode != FilterMode.Bilinear) { imp.filterMode = FilterMode.Bilinear; dirty = true; }
                if (imp.textureCompression != TextureImporterCompression.Uncompressed) { imp.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (dirty) imp.SaveAndReimport();
            }

            // Pass 3: create/update all 18 ItemDefinitionSO assets + runtime KlaxonItemIcons.asset catalog
            var entries = new List<ItemIconCatalogSO.Entry>(All18Items.Length);
            for (int i = 0; i < All18Items.Length; i++)
            {
                ItemMeta m = All18Items[i];
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(pngPaths[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Items/Pickup_{m.Kind}.prefab");

                string defPath = $"{DataItemsDir}/Item_{m.Kind}.asset";
                ItemDefinitionSO def = AssetDatabase.LoadAssetAtPath<ItemDefinitionSO>(defPath);
                if (def == null)
                {
                    def = ScriptableObject.CreateInstance<ItemDefinitionSO>();
                    AssetDatabase.CreateAsset(def, defPath);
                }

                SerializedObject so = new SerializedObject(def);
                so.FindProperty("itemId").stringValue = m.Id;
                so.FindProperty("displayName").stringValue = m.DisplayName;
                so.FindProperty("carryType").enumValueIndex = (int)m.Carry;
                so.FindProperty("shopCostRub").intValue = m.ShopCost;
                so.FindProperty("valueMinRub").intValue = m.ValueMin;
                so.FindProperty("valueMaxRub").intValue = m.ValueMax;
                so.FindProperty("worldPrefab").objectReferenceValue = prefab;
                so.FindProperty("iconSprite").objectReferenceValue = sprite;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(def);

                entries.Add(new ItemIconCatalogSO.Entry
                {
                    kind = m.Kind,
                    icon = sprite,
                    definition = def
                });
            }

            ItemIconCatalogSO catalog = AssetDatabase.LoadAssetAtPath<ItemIconCatalogSO>(CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ItemIconCatalogSO>();
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }

            catalog.SetEntries(entries.ToArray());
            EditorUtility.SetDirty(catalog);
            ItemIconCatalogSO.ClearCache();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON Icons] Generated {All18Items.Length} unique 128x128 Soviet stencil icons, ItemDefinitionSO assets, and {CatalogAssetPath}.");
            return All18Items.Length;
        }

        private static Texture2D RasterizeIcon(WorldItemKind kind)
        {
            Texture2D tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[Size * Size];

            // 2x2 supersampled anti-aliasing per pixel in normalized [-1, +1] space (y up)
            for (int py = 0; py < Size; py++)
            {
                for (int px = 0; px < Size; px++)
                {
                    Color acc = Color.clear;
                    for (int sy = 0; sy < 2; sy++)
                    {
                        for (int sx = 0; sx < 2; sx++)
                        {
                            float u = ((px + (sx + 0.5f) * 0.5f) / Size) * 2f - 1f;
                            float v = ((py + (sy + 0.5f) * 0.5f) / Size) * 2f - 1f;
                            Color c = EvalIconPixel(kind, u, v);
                            // Premultiply for crisp transparent edge blending
                            acc.r += c.r * c.a;
                            acc.g += c.g * c.a;
                            acc.b += c.b * c.a;
                            acc.a += c.a;
                        }
                    }

                    acc.a *= 0.25f;
                    if (acc.a > 0.001f)
                    {
                        float invA = 0.25f / acc.a;
                        pixels[py * Size + px] = new Color(acc.r * invA, acc.g * invA, acc.b * invA, acc.a);
                    }
                    else
                    {
                        pixels[py * Size + px] = Color.clear;
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static Color EvalIconPixel(WorldItemKind kind, float x, float y)
        {
            switch (kind)
            {
                case WorldItemKind.RubberDoorWedge: return DrawWedge(x, y);
                case WorldItemKind.CartBell: return DrawCartBell(x, y);
                case WorldItemKind.VodkaFlask: return DrawVodka(x, y);
                case WorldItemKind.SovietFlashlight: return DrawFlashlight(x, y);
                case WorldItemKind.SignalFlare: return DrawSignalFlare(x, y);
                case WorldItemKind.DuctTape: return DrawDuctTape(x, y);
                case WorldItemKind.Canteen: return DrawCanteen(x, y);
                case WorldItemKind.WheelGrease: return DrawGrease(x, y);
                case WorldItemKind.ThermiteFlare: return DrawThermite(x, y);
                case WorldItemKind.CoolantPatch: return DrawCoolantPatch(x, y);
                case WorldItemKind.WindUpTimer: return DrawWindUpTimer(x, y);
                case WorldItemKind.GramophoneRadio: return DrawRadio(x, y);
                case WorldItemKind.Co2Extinguisher: return DrawCo2(x, y);
                case WorldItemKind.NagantRevolver: return DrawNagant(x, y);
                case WorldItemKind.FilmReel: return DrawFilmReel(x, y);
                case WorldItemKind.ClassifiedDossier: return DrawDossier(x, y);
                case WorldItemKind.IsotopeVial: return DrawIsotope(x, y);
                case WorldItemKind.TelemetryCore: return DrawTelemetryCore(x, y);
                default: return Color.clear;
            }
        }

        // ==================== 18 DISTINCT SILHOUETTE STENCILS ====================

        private static Color DrawWedge(float x, float y)
        {
            // Right-triangular rubber doorstop wedge with amber stripe & tread notches
            float d = SdTriangle(x, y, -0.78f, -0.42f, 0.72f, -0.42f, 0.72f, 0.44f);
            float loop = Mathf.Abs(SdCircle(x - 0.76f, y + 0.08f, 0.14f)) - 0.045f;
            float baseShape = Mathf.Min(d, loop);
            if (baseShape > 0.06f) return Color.clear;
            if (baseShape > 0f) return InkDark;
            // Ribbed tread notches along top hypotenuse
            float nx = x + 0.15f;
            float ny = y - (0.573f * x + 0.028f);
            if (Mathf.Abs(ny) < 0.09f && ((int)Mathf.Floor((nx + 2f) * 6.5f) & 1) == 0 && x > -0.45f && x < 0.56f)
                return InkDark;
            // Hazard amber heel bar
            if (x > 0.48f && x < 0.66f && y > -0.34f && y < 0.24f) return InkAmber;
            return InkCream;
        }

        private static Color DrawCartBell(float x, float y)
        {
            // Round bicycle/cart dome bell + striker arm + 2 sound waves
            float dome = SdCircle(x + 0.06f, y + 0.06f, 0.50f);
            float rim = SdBox(x + 0.06f, y + 0.44f, 0.56f, 0.11f);
            float stud = SdCircle(x + 0.06f, y - 0.47f, 0.09f);
            float lever = SdCapsule(x - 0.58f, y + 0.34f, x - 0.24f, y + 0.16f, 0.065f);
            float knob = SdCircle(x - 0.62f, y + 0.37f, 0.10f);
            float w1 = Mathf.Abs(SdCircle(x + 0.06f, y + 0.06f, 0.68f)) - 0.04f;
            float w2 = Mathf.Abs(SdCircle(x + 0.06f, y + 0.06f, 0.84f)) - 0.04f;
            bool waveArc = (x > 0.22f && y > -0.25f && y < 0.55f);
            float body = Mathf.Min(Mathf.Min(dome, rim), Mathf.Min(stud, Mathf.Min(lever, knob)));
            if (waveArc && (w1 <= 0f || w2 <= 0f)) return InkAmber;
            if (body > 0.06f) return Color.clear;
            if (body > 0f) return InkDark;
            // Highlight crescent inside dome
            if (SdCircle(x + 0.06f, y + 0.06f, 0.13f) < 0f) return InkDark;
            if (y < -0.32f && Mathf.Abs(x + 0.06f) < 0.48f) return InkDark;
            if (dome < -0.05f && SdCircle(x + 0.18f, y - 0.10f, 0.36f) > 0f && x > 0.02f && y > -0.10f) return InkAmber;
            return InkCream;
        }

        private static Color DrawVodka(float x, float y)
        {
            // Tall Soviet vodka bottle tilted slightly -10 deg
            Rot(ref x, ref y, 10f);
            float body = SdRoundBox(x, y + 0.22f, 0.26f, 0.50f, 0.08f);
            float shoulder = SdTriangle(x, y, -0.26f, 0.24f, 0.26f, 0.24f, 0f, 0.56f);
            float neck = SdBox(x, y - 0.52f, 0.10f, 0.26f);
            float cap = SdBox(x, y - 0.78f, 0.12f, 0.07f);
            float shape = Mathf.Min(Mathf.Min(body, shoulder), Mathf.Min(neck, cap));
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            if (cap <= 0f) return InkRed;
            // Diamond label + red star dot
            float diamond = Mathf.Abs(x) * 1.15f + Mathf.Abs(y + 0.18f) * 0.95f - 0.22f;
            if (diamond < 0f)
            {
                if (SdCircle(x, y + 0.18f, 0.065f) < 0f) return InkRed;
                return InkDark;
            }
            return InkCream;
        }

        private static Color DrawFlashlight(float x, float y)
        {
            // Classic Soviet flashlight angled up-right with wide bezel head & 3 crisp light rays shooting out of lens!
            Rot(ref x, ref y, -32f);
            // Rays shoot out of the wide bezel head (x = +0.42 .. +0.82)
            float r1 = SdCapsule(x - 0.44f, y, x - 0.82f, y, 0.036f);
            float r2 = SdCapsule(x - 0.44f, y - 0.14f, x - 0.80f, y - 0.34f, 0.032f);
            float r3 = SdCapsule(x - 0.44f, y + 0.14f, x - 0.80f, y + 0.34f, 0.032f);
            if (Mathf.Min(r1, Mathf.Min(r2, r3)) <= 0f) return InkAmber;

            float bHandle = SdRoundBox(x + 0.28f, y, 0.36f, 0.14f, 0.04f);
            float bHead = SdBox(x - 0.18f, y, 0.16f, 0.24f);
            float bSw = SdBox(x + 0.08f, y - 0.17f, 0.09f, 0.05f);
            float b = Mathf.Min(Mathf.Min(bHandle, bHead), bSw);
            if (b > 0.06f) return Color.clear;
            if (b > 0f) return InkDark;
            if (x > 0.24f) return InkAmber; // glowing lens glass at the wide bezel end!
            if (x < -0.06f && x > -0.54f && Mathf.Abs(y) < 0.10f && ((int)Mathf.Floor((x + 2f) * 14f) & 1) == 0)
                return InkDark;
            if (bSw <= 0f) return InkRed;
            return InkCream;
        }

        private static Color DrawSignalFlare(float x, float y)
        {
            // Diagonal signal flare tube with bright spark burst at top-right tip
            Rot(ref x, ref y, 36f);
            float tube = SdRoundBox(x, y + 0.10f, 0.15f, 0.58f, 0.04f);
            float cap = SdBox(x, y - 0.48f, 0.17f, 0.10f);
            // Spark star at top
            float sx = x, sy = y - 0.70f;
            float star1 = SdCapsule(sx, sy - 0.20f, sx, sy + 0.20f, 0.035f);
            float star2 = SdCapsule(sx - 0.20f, sy, sx + 0.20f, sy, 0.035f);
            float star3 = SdCapsule(sx - 0.14f, sy - 0.14f, sx + 0.14f, sy + 0.14f, 0.028f);
            float star4 = SdCapsule(sx - 0.14f, sy + 0.14f, sx + 0.14f, sy - 0.14f, 0.028f);
            float star = Mathf.Min(Mathf.Min(star1, star2), Mathf.Min(star3, star4));
            if (star <= 0f) return InkAmber;
            float body = Mathf.Min(tube, cap);
            if (body > 0.06f) return Color.clear;
            if (body > 0f) return InkDark;
            if (cap <= 0f) return InkAmber;
            // Diagonal warning stripes
            if (y > -0.30f && y < 0.24f && ((int)Mathf.Floor((y + x * 0.5f + 2f) * 6f) & 1) == 0) return InkCream;
            return InkRed;
        }

        private static Color DrawDuctTape(float x, float y)
        {
            // Thick silver-cream tape roll + dark inner core + peeled angled strip tail
            float outer = SdCircle(x + 0.08f, y - 0.04f, 0.58f);
            float inner = SdCircle(x + 0.08f, y - 0.04f, 0.24f);
            float ring = Mathf.Max(outer, -inner);
            float tail = SdBox(x - 0.44f, y + 0.44f, 0.40f, 0.14f);
            float shape = Mathf.Min(ring, tail);
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            // Inner cardboard ring accent
            float coreBorder = Mathf.Abs(SdCircle(x + 0.08f, y - 0.04f, 0.28f)) - 0.04f;
            if (coreBorder <= 0f && outer < 0f) return InkAmber;
            if (tail <= 0f && outer > 0f) return InkSteel;
            return InkCream;
        }

        private static Color DrawCanteen(float x, float y)
        {
            // Classic Soviet rounded military canteen flask + threaded cap + blue water drop
            float flask = SdRoundBox(x, y + 0.12f, 0.44f, 0.50f, 0.28f);
            float neck = SdBox(x, y - 0.48f, 0.13f, 0.14f);
            float cap = SdRoundBox(x, y - 0.64f, 0.16f, 0.09f, 0.03f);
            float chain = Mathf.Abs(SdCircle(x - 0.24f, y - 0.44f, 0.12f)) - 0.025f;
            float shape = Mathf.Min(Mathf.Min(flask, neck), Mathf.Min(cap, chain));
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            if (cap <= 0f) return InkSteel;
            // Horizontal felt strap line
            if (Mathf.Abs(y + 0.12f) < 0.04f && Mathf.Abs(x) > 0.22f) return InkDark;
            // Crisp cyan water droplet cutout in center
            float dropCirc = SdCircle(x, y + 0.22f, 0.14f);
            float dropTop = SdTriangle(x, y, -0.14f, -0.18f, 0.14f, -0.18f, 0f, 0.08f);
            if (Mathf.Min(dropCirc, dropTop) < 0f) return InkTeal;
            return InkCream;
        }

        private static Color DrawGrease(float x, float y)
        {
            // Oil/grease can with tall tilted spout aiming top-right, side handle, and oil drop
            float mx = -x;
            float mCan = SdRoundBox(mx + 0.14f, y + 0.24f, 0.34f, 0.40f, 0.06f);
            float mSpout = SdCapsule(mx + 0.02f, y - 0.16f, mx - 0.54f, y - 0.62f, 0.055f);
            float mHandle = Mathf.Abs(SdCircle(mx + 0.52f, y + 0.22f, 0.18f)) - 0.055f;
            float mDrop = SdCircle(mx - 0.66f, y - 0.44f, 0.08f);
            if (mDrop <= 0f) return InkAmber;
            float shape = Mathf.Min(Mathf.Min(mCan, mSpout), mHandle);
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            if (mSpout <= 0f && mCan > 0f) return InkAmber;
            if (Mathf.Abs(y + 0.24f) < 0.11f && mCan < -0.02f) return InkAmber;
            return InkCream;
        }

        private static Color DrawThermite(float x, float y)
        {
            // Heavy road flare cylinder perched on 2 wire tripod legs + jagged thermite flame
            float tube = SdRoundBox(x, y + 0.02f, 0.18f, 0.44f, 0.04f);
            float legL = SdCapsule(x + 0.12f, y + 0.38f, x + 0.44f, y + 0.76f, 0.045f);
            float legR = SdCapsule(x - 0.12f, y + 0.38f, x - 0.44f, y + 0.76f, 0.045f);
            float flame1 = SdTriangle(x, y, -0.22f, 0.44f, 0.22f, 0.44f, 0f, 0.88f);
            float flame2 = SdTriangle(x, y, -0.32f, 0.46f, 0.04f, 0.46f, -0.22f, 0.76f);
            float flame3 = SdTriangle(x, y, -0.04f, 0.46f, 0.32f, 0.46f, 0.22f, 0.76f);
            float flame = Mathf.Min(flame1, Mathf.Min(flame2, flame3));
            if (flame <= 0f) return (SdCircle(x, y - 0.56f, 0.12f) < 0f) ? InkCream : InkAmber;
            float body = Mathf.Min(tube, Mathf.Min(legL, legR));
            if (body > 0.06f) return Color.clear;
            if (body > 0f) return InkDark;
            if (Mathf.Abs(y + 0.02f) < 0.07f && tube < 0f) return InkDark;
            return (tube <= 0f) ? InkRed : InkSteel;
        }

        private static Color DrawCoolantPatch(float x, float y)
        {
            // Foil medical/thermal cooling pad with bold ice-cyan medical cross
            float pad = SdRoundBox(x, y, 0.66f, 0.54f, 0.12f);
            if (pad > 0.06f) return Color.clear;
            if (pad > 0f) return InkDark;
            // Inner recessed foil border
            float inner = SdRoundBox(x, y, 0.52f, 0.40f, 0.06f);
            if (inner > 0f && inner < 0.045f) return InkDark;
            // Bold cyan cross
            float cross = Mathf.Min(SdBox(x, y, 0.11f, 0.30f), SdBox(x, y, 0.30f, 0.11f));
            if (cross <= 0f) return InkTeal;
            return InkCream;
        }

        private static Color DrawWindUpTimer(float x, float y)
        {
            // Twin-bell mechanical alarm clock + hands + feet
            float face = SdCircle(x, y + 0.06f, 0.48f);
            float bellL = SdCircle(x + 0.38f, y - 0.44f, 0.19f);
            float bellR = SdCircle(x - 0.38f, y - 0.44f, 0.19f);
            float footL = SdCapsule(x + 0.28f, y + 0.46f, x + 0.44f, y + 0.68f, 0.055f);
            float footR = SdCapsule(x - 0.28f, y + 0.46f, x - 0.44f, y + 0.68f, 0.055f);
            float hammer = SdBox(x, y - 0.52f, 0.05f, 0.12f);
            float shape = Mathf.Min(Mathf.Min(face, hammer), Mathf.Min(Mathf.Min(bellL, bellR), Mathf.Min(footL, footR)));
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            if (bellL <= 0f || bellR <= 0f) return InkAmber;
            // Dark recessed dial + cream clock hands
            if (SdCircle(x, y + 0.06f, 0.36f) < 0f)
            {
                float h1 = SdCapsule(x, y + 0.06f, x, y - 0.22f, 0.04f);
                float h2 = SdCapsule(x, y + 0.06f, x - 0.22f, y + 0.02f, 0.038f);
                if (Mathf.Min(h1, h2) <= 0f) return InkCream;
                if (SdCircle(x, y + 0.06f, 0.07f) < 0f) return InkRed;
                return InkDark;
            }
            return InkCream;
        }

        private static Color DrawRadio(float x, float y)
        {
            // Vintage Soviet boxy field radio + speaker grille + tuning dial + upward diagonal antenna!
            float box = SdRoundBox(x, y + 0.22f, 0.64f, 0.42f, 0.06f);
            float antR = SdCapsule(x - 0.40f, y - 0.18f, x - 0.72f, y - 0.82f, 0.032f);
            float antTip = SdCircle(x - 0.73f, y - 0.83f, 0.065f);
            float handleTop = Mathf.Abs(SdRoundBox(x + 0.06f, y - 0.26f, 0.30f, 0.11f, 0.05f)) - 0.038f;
            float shape = Mathf.Min(Mathf.Min(box, Mathf.Max(handleTop, -(y - 0.20f))), Mathf.Min(antR, antTip));
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            if (antTip <= 0f) return InkAmber;
            // Left speaker grille slats
            if (x > -0.52f && x < 0.04f && y > -0.48f && y < 0.06f)
            {
                if (((int)Mathf.Floor((y + 2f) * 14f) & 1) == 0) return InkDark;
            }
            // Right tuning dial + amber freq strip
            if (SdCircle(x - 0.34f, y + 0.28f, 0.14f) < 0f) return InkDark;
            if (SdBox(x - 0.34f, y + 0.04f, 0.18f, 0.06f) < 0f) return InkAmber;
            return InkCream;
        }

        private static Color DrawCo2(float x, float y)
        {
            // Tall crimson CO2 tank + curved squeeze valve + wide flared black discharge horn
            float tank = SdRoundBox(x + 0.18f, y + 0.14f, 0.26f, 0.58f, 0.14f);
            float valve = SdBox(x + 0.18f, y - 0.56f, 0.10f, 0.12f);
            float lever = SdCapsule(x + 0.20f, y - 0.66f, x + 0.56f, y - 0.74f, 0.042f);
            float hose = SdCapsule(x + 0.08f, y - 0.56f, x - 0.34f, y - 0.44f, 0.045f);
            float horn = SdTriangle(x, y, 0.22f, 0.44f, 0.74f, 0.24f, 0.74f, 0.62f);
            float shape = Mathf.Min(Mathf.Min(tank, valve), Mathf.Min(Mathf.Min(lever, hose), horn));
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            if (horn <= 0f && tank > 0f) return InkCream;
            if (Mathf.Abs(y + 0.10f) < 0.09f && tank < -0.02f) return InkCream;
            return (tank <= 0f) ? InkRed : InkSteel;
        }

        private static Color DrawNagant(float x, float y)
        {
            // Iconic Nagant M1895 side silhouette pointing right!
            float barrel = SdBox(x - 0.32f, y - 0.22f, 0.48f, 0.075f);
            float sight = SdTriangle(x, y, 0.68f, 0.29f, 0.78f, 0.29f, 0.75f, 0.38f);
            float rod = SdBox(x - 0.26f, y - 0.12f, 0.36f, 0.032f);
            float frame = SdBox(x + 0.16f, y - 0.18f, 0.28f, 0.16f);
            float cyl = SdRoundBox(x + 0.10f, y - 0.16f, 0.16f, 0.15f, 0.04f);
            float hammer = SdTriangle(x, y, -0.34f, 0.28f, -0.46f, 0.30f, -0.52f, 0.44f);
            float grip = SdCapsule(x + 0.36f, y - 0.04f, x + 0.58f, y + 0.54f, 0.12f);
            float guard = Mathf.Abs(SdCircle(x + 0.12f, y + 0.08f, 0.14f)) - 0.035f;
            float trigger = SdCapsule(x + 0.12f, y + 0.02f, x + 0.16f, y + 0.12f, 0.025f);
            float shape = Mathf.Min(
                Mathf.Min(Mathf.Min(barrel, sight), Mathf.Min(rod, frame)),
                Mathf.Min(Mathf.Min(cyl, hammer), Mathf.Min(grip, Mathf.Min(guard, trigger))));
            if (shape > 0.055f) return Color.clear;
            if (shape > 0f) return InkDark;
            // Wooden grip tone vs steel frame/cylinder flutes
            if (grip <= 0f && frame > 0.02f) return InkAmber;
            if (cyl < -0.02f && Mathf.Abs(y - 0.16f) < 0.025f) return InkDark;
            return InkCream;
        }

        private static Color DrawFilmReel(float x, float y)
        {
            // Circular archival 35mm reel with 5 sprocket holes + trailing perforated film strip
            float disk = SdCircle(x + 0.08f, y - 0.06f, 0.58f);
            float strip = SdBox(x - 0.36f, y + 0.50f, 0.48f, 0.14f);
            float shape = Mathf.Min(disk, strip);
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            // Center spindle hole
            if (SdCircle(x + 0.08f, y - 0.06f, 0.11f) < 0f) return InkDark;
            // 5 radial reel cutout holes
            for (int i = 0; i < 5; i++)
            {
                float ang = i * Mathf.PI * 2f / 5f + 0.3f;
                float hx = -0.08f + Mathf.Cos(ang) * 0.34f;
                float hy = 0.06f + Mathf.Sin(ang) * 0.34f;
                if (SdCircle(x - hx, y - hy, 0.12f) < 0f) return InkDark;
            }
            // Sprocket holes on trailing strip
            if (strip <= 0f && disk > 0f)
            {
                if (Mathf.Abs(y + 0.50f) > 0.06f && ((int)Mathf.Floor((x + 2f) * 14f) & 1) == 0) return InkDark;
                return InkAmber;
            }
            return InkCream;
        }

        private static Color DrawDossier(float x, float y)
        {
            // Thick Soviet classified manila folder + top tab + angled crimson TOP SECRET stamp
            float folder = SdRoundBox(x, y + 0.06f, 0.56f, 0.64f, 0.04f);
            float tab = SdRoundBox(x + 0.24f, y - 0.64f, 0.26f, 0.12f, 0.03f);
            float shape = Mathf.Min(folder, tab);
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            // Angled crimson stamp box across front
            float sx = x, sy = y;
            Rot(ref sx, ref sy, -16f);
            float stamp = SdBox(sx, sy + 0.04f, 0.42f, 0.14f);
            if (stamp <= 0f)
            {
                if (stamp > -0.045f) return InkRed;
                if (Mathf.Abs(sy + 0.04f) < 0.03f && Mathf.Abs(sx) < 0.30f) return InkRed;
                return InkCream;
            }
            // Document lines below
            if (y < -0.22f && y > -0.52f && Mathf.Abs(x) < 0.38f && ((int)Mathf.Floor((y + 2f) * 14f) & 1) == 0)
                return InkDark;
            return InkCream;
        }

        private static Color DrawIsotope(float x, float y)
        {
            // Armored vertical vial with bright glowing green core & steel rib cage
            float vial = SdRoundBox(x, y, 0.30f, 0.68f, 0.08f);
            float capTop = SdRoundBox(x, y - 0.62f, 0.36f, 0.12f, 0.04f);
            float capBot = SdRoundBox(x, y + 0.62f, 0.36f, 0.12f, 0.04f);
            float shape = Mathf.Min(vial, Mathf.Min(capTop, capBot));
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            if (capTop <= 0f || capBot <= 0f) return InkSteel;
            // Glowing radioactive core window
            float window = SdRoundBox(x, y, 0.20f, 0.42f, 0.05f);
            if (window <= 0f)
            {
                if (Mathf.Abs(y) < 0.04f) return InkDark; // cage crossbar
                return InkGreen;
            }
            return InkCream;
        }

        private static Color DrawTelemetryCore(float x, float y)
        {
            // Heavy armored octagonal military core box + twin top handles + amber scope screen
            float box = SdRoundBox(x, y + 0.10f, 0.64f, 0.48f, 0.10f);
            float hL = Mathf.Abs(SdRoundBox(x + 0.38f, y - 0.46f, 0.14f, 0.10f, 0.04f)) - 0.04f;
            float hR = Mathf.Abs(SdRoundBox(x - 0.38f, y - 0.46f, 0.14f, 0.10f, 0.04f)) - 0.04f;
            float shape = Mathf.Min(box, Mathf.Min(hL, hR));
            if (shape > 0.06f) return Color.clear;
            if (shape > 0f) return InkDark;
            // Recessed scope screen + waveform
            float scr = SdRoundBox(x + 0.14f, y + 0.10f, 0.34f, 0.24f, 0.03f);
            if (scr <= 0f)
            {
                float wave = Mathf.Abs(y + 0.10f - Mathf.Sin(x * 16f) * 0.10f) - 0.032f;
                return wave <= 0f ? InkAmber : InkDark;
            }
            // Right indicator lights
            if (SdCircle(x - 0.40f, y - 0.04f, 0.075f) < 0f) return InkRed;
            if (SdCircle(x - 0.40f, y + 0.16f, 0.075f) < 0f) return InkGreen;
            return InkCream;
        }

        // ==================== 2D SDF PRIMITIVES ====================

        private static void Rot(ref float x, ref float y, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            float nx = x * c - y * s;
            float ny = x * s + y * c;
            x = nx; y = ny;
        }

        private static float SdCircle(float x, float y, float r) => Mathf.Sqrt(x * x + y * y) - r;

        private static float SdBox(float x, float y, float bx, float by)
        {
            float dx = Mathf.Abs(x) - bx;
            float dy = Mathf.Abs(y) - by;
            float mx = Mathf.Max(dx, 0f);
            float my = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(mx * mx + my * my) + Mathf.Min(Mathf.Max(dx, dy), 0f);
        }

        private static float SdRoundBox(float x, float y, float bx, float by, float r)
            => SdBox(x, y, bx - r, by - r) - r;

        private static float SdCapsule(float px, float py, float ax, float ay, float bx, float by, float r)
        {
            float pax = px - ax, pay = py - ay;
            float bax = bx - ax, bay = by - ay;
            float denom = Mathf.Max(0.0001f, bax * bax + bay * bay);
            float h = Mathf.Clamp01((pax * bax + pay * bay) / denom);
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        // Overload using offset coords (x-ax, y-ay) style shorthand -> actually keep clean explicit signature!
        private static float SdCapsule(float ax, float ay, float bx, float by, float r)
            => SdCapsule(0f, 0f, ax, ay, bx, by, r);

        private static float SdTriangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            // Flip sign when drawing in y-up coords
            float e0x = bx - ax, e0y = by - ay;
            float e1x = cx - bx, e1y = cy - by;
            float e2x = ax - cx, e2y = ay - cy;
            float v0x = px - ax, v0y = py - ay;
            float v1x = px - bx, v1y = py - by;
            float v2x = px - cx, v2y = py - cy;

            float t0 = Mathf.Clamp01((v0x * e0x + v0y * e0y) / Mathf.Max(0.0001f, e0x * e0x + e0y * e0y));
            float t1 = Mathf.Clamp01((v1x * e1x + v1y * e1y) / Mathf.Max(0.0001f, e1x * e1x + e1y * e1y));
            float t2 = Mathf.Clamp01((v2x * e2x + v2y * e2y) / Mathf.Max(0.0001f, e2x * e2x + e2y * e2y));

            float pq0x = v0x - e0x * t0, pq0y = v0y - e0y * t0;
            float pq1x = v1x - e1x * t1, pq1y = v1y - e1y * t1;
            float pq2x = v2x - e2x * t2, pq2y = v2y - e2y * t2;

            float s = Mathf.Sign(e0x * e2y - e0y * e2x);
            float d0 = pq0x * pq0x + pq0y * pq0y;
            float d1 = pq1x * pq1x + pq1y * pq1y;
            float d2 = pq2x * pq2x + pq2y * pq2y;
            float dMin = Mathf.Min(d0, Mathf.Min(d1, d2));

            float c0 = s * (v0x * e0y - v0y * e0x);
            float c1 = s * (v1x * e1y - v1y * e1x);
            float c2 = s * (v2x * e2y - v2y * e2x);
            float cMin = Mathf.Min(c0, Mathf.Min(c1, c2));

            return -Mathf.Sqrt(dMin) * Mathf.Sign(cMin);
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
