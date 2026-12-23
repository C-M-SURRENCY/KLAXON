using System.Collections.Generic;
using Klaxon.Core;
using Klaxon.Data;
using UnityEditor;
using UnityEngine;

namespace Klaxon.Editor
{
    /// <summary>
    /// Creates Assets/_Project/Data/DefaultCharacterCatalog.asset and Assets/_Project/Prefabs/KlaxonCrewAvatar.prefab
    /// with modular attach sockets (Socket_Helmet, Socket_Visor, Socket_ShoulderPatch) ready for future human-made meshes.
    /// </summary>
    public static class CharacterAssetBuilder
    {
        public const string CatalogPath = "Assets/_Project/Data/DefaultCharacterCatalog.asset";
        public const string PrefabPath = "Assets/_Project/Prefabs/KlaxonCrewAvatar.prefab";
        private const string MatsDir = "Assets/_Project/Art/Greybox";

        [MenuItem("KLAXON/Build Character Customization Assets")]
        public static (CharacterCustomizationCatalogSO catalog, GameObject prefab) BuildAll()
        {
            EnsureFolders();

            CharacterCustomizationCatalogSO catalog = AssetDatabase.LoadAssetAtPath<CharacterCustomizationCatalogSO>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CharacterCustomizationCatalogSO>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            EditorUtility.SetDirty(catalog);

            Material suitMat = GetOrCreateLitMat("Crew_SuitBase", new Color(0.25f, 0.30f, 0.22f), 0.12f, 0.24f);
            Material accentMat = GetOrCreateLitMat("Crew_AccentBase", new Color(0.78f, 0.56f, 0.16f), 0.25f, 0.38f);
            Material darkMat = GetOrCreateLitMat("Crew_GearDark", new Color(0.11f, 0.12f, 0.12f), 0.65f, 0.36f);
            Material visorMat = GetOrCreateLitMat("Crew_VisorBase", new Color(0.66f, 0.74f, 0.72f), 0.55f, 0.85f);
            Material skinMat = GetOrCreateLitMat("Crew_HoodMask", new Color(0.16f, 0.17f, 0.16f), 0.05f, 0.20f);
            Material patchMat = GetOrCreateLitMat("Crew_PatchBase", new Color(0.84f, 0.62f, 0.18f), 0.08f, 0.25f);

            GameObject root = BuildCrewAvatarInstance(catalog, suitMat, accentMat, darkMat, visorMat, skinMat, patchMat);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Built customization assets: {CatalogPath} & {PrefabPath}.");
            return (catalog, prefab);
        }

        public static GameObject BuildCrewAvatarInstance(
            CharacterCustomizationCatalogSO catalog,
            Material suitMat, Material accentMat, Material darkMat, Material visorMat, Material skinMat, Material patchMat)
        {
            var suitRends = new List<Renderer>();
            var helmAccentRends = new List<Renderer>();
            var visorRends = new List<Renderer>();
            var patchRends = new List<Renderer>();

            GameObject root = new GameObject("KlaxonCrewAvatar");
            GameObject upperRoot = new GameObject("UpperBodyPivot");
            upperRoot.transform.SetParent(root.transform, false);

            // Legs (hinged at hips y=0.86 so seated pose bends cleanly!)
            GameObject legL = new GameObject("LegPivot_L");
            legL.transform.SetParent(upperRoot.transform, false);
            legL.transform.localPosition = new Vector3(-0.14f, 0.86f, 0f);
            suitRends.Add(Box("Thigh_L", legL.transform, new Vector3(0f, -0.34f, 0f), new Vector3(0.20f, 0.68f, 0.22f), suitMat));
            Box("Boot_L", legL.transform, new Vector3(0f, -0.76f, 0.05f), new Vector3(0.21f, 0.20f, 0.32f), darkMat);

            GameObject legR = new GameObject("LegPivot_R");
            legR.transform.SetParent(upperRoot.transform, false);
            legR.transform.localPosition = new Vector3(0.14f, 0.86f, 0f);
            suitRends.Add(Box("Thigh_R", legR.transform, new Vector3(0f, -0.34f, 0f), new Vector3(0.20f, 0.68f, 0.22f), suitMat));
            Box("Boot_R", legR.transform, new Vector3(0f, -0.76f, 0.05f), new Vector3(0.21f, 0.20f, 0.32f), darkMat);

            // Bulky EOD Soviet coat torso + webbing harness + lead bib + oxygen pack
            suitRends.Add(Box("TorsoMesh", upperRoot.transform, new Vector3(0f, 1.18f, 0f), new Vector3(0.50f, 0.62f, 0.30f), suitMat));
            suitRends.Add(Box("CoatSkirt", upperRoot.transform, new Vector3(0f, 0.88f, 0f), new Vector3(0.48f, 0.20f, 0.28f), suitMat));
            Box("Harness_L", upperRoot.transform, new Vector3(-0.14f, 1.20f, 0.01f), new Vector3(0.06f, 0.56f, 0.33f), darkMat);
            Box("Harness_R", upperRoot.transform, new Vector3(0.14f, 1.20f, 0.01f), new Vector3(0.06f, 0.56f, 0.33f), darkMat);
            Box("ChestBelt", upperRoot.transform, new Vector3(0f, 1.00f, 0f), new Vector3(0.52f, 0.08f, 0.32f), darkMat);
            Box("Backpack_Tank", upperRoot.transform, new Vector3(0f, 1.22f, -0.22f), new Vector3(0.32f, 0.44f, 0.16f), darkMat);
            Box("Collar_Ring", upperRoot.transform, new Vector3(0f, 1.50f, 0f), new Vector3(0.36f, 0.08f, 0.28f), darkMat);

            // Arms
            GameObject armL = new GameObject("ArmPivot_L");
            armL.transform.SetParent(upperRoot.transform, false);
            armL.transform.localPosition = new Vector3(-0.34f, 1.40f, 0f);
            suitRends.Add(Box("ArmsMesh_L", armL.transform, new Vector3(0f, -0.28f, 0.02f), new Vector3(0.16f, 0.56f, 0.17f), suitMat));
            Box("Glove_L", armL.transform, new Vector3(0f, -0.58f, 0.03f), new Vector3(0.14f, 0.14f, 0.14f), darkMat);

            GameObject armR = new GameObject("ArmPivot_R");
            armR.transform.SetParent(upperRoot.transform, false);
            armR.transform.localPosition = new Vector3(0.34f, 1.40f, 0f);
            suitRends.Add(Box("ArmsMesh_R", armR.transform, new Vector3(0f, -0.28f, 0.02f), new Vector3(0.16f, 0.56f, 0.17f), suitMat));
            Box("Glove_R", armR.transform, new Vector3(0f, -0.58f, 0.03f), new Vector3(0.14f, 0.14f, 0.14f), darkMat);

            // Shoulder patch socket (4 distinct pre-parented options on upper left sleeve!)
            GameObject patchSocket = new GameObject("Socket_ShoulderPatch");
            patchSocket.transform.SetParent(armL.transform, false);
            patchSocket.transform.localPosition = new Vector3(-0.088f, -0.10f, 0.02f);

            GameObject p0 = new GameObject("Patch_0_Plain"); p0.transform.SetParent(patchSocket.transform, false);
            GameObject p1 = new GameObject("Patch_1_Chevron"); p1.transform.SetParent(patchSocket.transform, false);
            patchRends.Add(Box("ChevA", p1.transform, new Vector3(0f, 0.02f, -0.025f), new Vector3(0.018f, 0.08f, 0.03f), patchMat, Quaternion.Euler(35f, 0f, 0f)));
            patchRends.Add(Box("ChevB", p1.transform, new Vector3(0f, 0.02f, 0.025f), new Vector3(0.018f, 0.08f, 0.03f), patchMat, Quaternion.Euler(-35f, 0f, 0f)));
            GameObject p2 = new GameObject("Patch_2_HazardBar"); p2.transform.SetParent(patchSocket.transform, false);
            patchRends.Add(Box("BarTop", p2.transform, new Vector3(0f, 0.035f, 0f), new Vector3(0.020f, 0.032f, 0.14f), patchMat));
            patchRends.Add(Box("BarBot", p2.transform, new Vector3(0f, -0.035f, 0f), new Vector3(0.020f, 0.032f, 0.14f), patchMat));
            GameObject p3 = new GameObject("Patch_3_BioCircle"); p3.transform.SetParent(patchSocket.transform, false);
            patchRends.Add(Cyl("BioDisc", p3.transform, Vector3.zero, new Vector3(0.11f, 0.012f, 0.11f), Quaternion.Euler(0f, 0f, 90f), patchMat));
            var patchVariants = new[] { p0, p1, p2, p3 };

            // Head & Balaclava/Hood + Gas Mask Filter
            GameObject headPivot = new GameObject("HeadMesh");
            headPivot.transform.SetParent(upperRoot.transform, false);
            headPivot.transform.localPosition = new Vector3(0f, 1.66f, 0f);
            Box("HeadBalaclava", headPivot.transform, Vector3.zero, new Vector3(0.24f, 0.26f, 0.24f), skinMat);
            Cyl("MaskFilter", headPivot.transform, new Vector3(0f, -0.08f, 0.15f), new Vector3(0.09f, 0.06f, 0.09f), Quaternion.Euler(90f, 0f, 0f), darkMat);

            // Socket_Visor (goggle frame + tinted glass lens)
            GameObject visorSocket = new GameObject("Socket_Visor");
            visorSocket.transform.SetParent(headPivot.transform, false);
            visorSocket.transform.localPosition = new Vector3(0f, 0.02f, 0.125f);
            Box("VisorFrame", visorSocket.transform, Vector3.zero, new Vector3(0.23f, 0.105f, 0.045f), darkMat);
            visorRends.Add(Box("VisorLens", visorSocket.transform, new Vector3(0f, 0f, 0.018f), new Vector3(0.195f, 0.072f, 0.025f), visorMat));

            // Socket_Helmet (4 distinct Soviet silhouettes!)
            GameObject helmSocket = new GameObject("Socket_Helmet");
            helmSocket.transform.SetParent(headPivot.transform, false);
            helmSocket.transform.localPosition = new Vector3(0f, 0.11f, 0f);

            // 0: Standard Tin Dish
            GameObject h0 = new GameObject("Helmet_0_TinDish"); h0.transform.SetParent(helmSocket.transform, false);
            helmAccentRends.Add(Cyl("DishDome", h0.transform, new Vector3(0f, 0.02f, 0f), new Vector3(0.32f, 0.10f, 0.32f), Quaternion.identity, accentMat));
            helmAccentRends.Add(Cyl("DishBrim", h0.transform, new Vector3(0f, -0.05f, 0f), new Vector3(0.39f, 0.018f, 0.39f), Quaternion.identity, accentMat));
            Box("DishTape", h0.transform, new Vector3(0f, -0.01f, 0f), new Vector3(0.335f, 0.036f, 0.335f), darkMat);

            // 1: Ribbed Miner Dome
            GameObject h1 = new GameObject("Helmet_1_MinerDome"); h1.transform.SetParent(helmSocket.transform, false);
            helmAccentRends.Add(Sphere("Dome", h1.transform, new Vector3(0f, 0.01f, 0f), new Vector3(0.31f, 0.24f, 0.33f), accentMat));
            helmAccentRends.Add(Box("RibC", h1.transform, new Vector3(0f, 0.09f, 0f), new Vector3(0.05f, 0.12f, 0.31f), darkMat));
            Box("LampMount", h1.transform, new Vector3(0f, 0.06f, 0.165f), new Vector3(0.07f, 0.06f, 0.06f), darkMat);

            // 2: Radio Comms Cap
            GameObject h2 = new GameObject("Helmet_2_RadioCap"); h2.transform.SetParent(helmSocket.transform, false);
            helmAccentRends.Add(Box("CapShell", h2.transform, new Vector3(0f, 0.03f, -0.01f), new Vector3(0.28f, 0.19f, 0.30f), accentMat));
            Box("EarCupL", h2.transform, new Vector3(-0.155f, -0.05f, 0f), new Vector3(0.06f, 0.12f, 0.12f), darkMat);
            Box("EarCupR", h2.transform, new Vector3(0.155f, -0.05f, 0f), new Vector3(0.06f, 0.12f, 0.12f), darkMat);
            Cyl("Antenna", h2.transform, new Vector3(-0.16f, 0.18f, -0.06f), new Vector3(0.016f, 0.20f, 0.016f), Quaternion.identity, darkMat);

            // 3: Welded Utility Helm
            GameObject h3 = new GameObject("Helmet_3_WeldedUtility"); h3.transform.SetParent(helmSocket.transform, false);
            helmAccentRends.Add(Box("BoxShell", h3.transform, new Vector3(0f, 0.03f, 0f), new Vector3(0.32f, 0.22f, 0.32f), accentMat));
            Box("WeldRim", h3.transform, new Vector3(0f, -0.07f, 0.03f), new Vector3(0.35f, 0.04f, 0.36f), darkMat);
            Box("BrowPlate", h3.transform, new Vector3(0f, 0.01f, 0.168f), new Vector3(0.30f, 0.07f, 0.04f), darkMat);
            var helmVariants = new[] { h0, h1, h2, h3 };

            // Stencil Quads / Depth-tested Text ("01".."04") on chest & back
            TextMesh chestText = CreateStencilText("ChestStencilQuad", upperRoot.transform, new Vector3(0f, 1.24f, 0.165f), 180f);
            TextMesh backText = CreateStencilText("BackStencilQuad", upperRoot.transform, new Vector3(0f, 1.28f, -0.31f), 0f);

            CharacterAppearanceApplier applier = root.AddComponent<CharacterAppearanceApplier>();
            applier.ConfigureRig(
                catalog, helmSocket.transform, visorSocket.transform, patchSocket.transform,
                helmVariants, patchVariants,
                suitRends.ToArray(), helmAccentRends.ToArray(), visorRends.ToArray(), patchRends.ToArray(),
                chestText, backText,
                upperRoot.transform, legL.transform, legR.transform, armL.transform, armR.transform);
            applier.Apply(CharacterAppearanceState.Default, catalog);
            return root;
        }

        private static TextMesh CreateStencilText(string name, Transform parent, Vector3 localPos, float rotY)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = "01";
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 48;
            tm.characterSize = 0.026f;
            tm.color = new Color(0.92f, 0.88f, 0.72f, 1f);
            Shader zSh = Shader.Find("Klaxon/DepthTestedText");
            if (zSh != null && tm.font != null && tm.font.material != null)
            {
                string matPath = $"{MatsDir}/Crew_StencilText.mat";
                Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (m == null)
                {
                    m = new Material(zSh);
                    AssetDatabase.CreateAsset(m, matPath);
                }
                else m.shader = zSh;
                m.SetTexture("_MainTex", tm.font.material.mainTexture);
                m.SetColor("_Color", new Color(0.92f, 0.88f, 0.72f, 1f));
                EditorUtility.SetDirty(m);
                go.GetComponent<MeshRenderer>().sharedMaterial = m;
            }

            return tm;
        }

        private static Renderer Box(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion rot = default)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot == default ? Quaternion.identity : rot;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return r;
        }

        private static Renderer Cyl(string name, Transform parent, Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return r;
        }

        private static Renderer Sphere(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return r;
        }

        private static Material GetOrCreateLitMat(string name, Color col, float metallic, float smoothness)
        {
            string path = $"{MatsDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(sh);
            m.SetColor("_BaseColor", col);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Data")) AssetDatabase.CreateFolder("Assets/_Project", "Data");
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Prefabs")) AssetDatabase.CreateFolder("Assets/_Project", "Prefabs");
            if (!AssetDatabase.IsValidFolder(MatsDir)) AssetDatabase.CreateFolder("Assets/_Project/Art", "Greybox");
        }
    }
}
