using System.Collections.Generic;
using Klaxon.Core;
using Klaxon.Data;
using UnityEditor;
using UnityEngine;

namespace Klaxon.Editor
{
    /// <summary>
    /// Creates Assets/_Project/Data/DefaultCharacterCatalog.asset and Assets/_Project/Prefabs/KlaxonCrewAvatar.prefab
    /// with stubby, goofy, wide-shouldered olive-drab EOD-7 heavy bomb-suit proportions (~1.42–1.46m H x 0.92–0.96m W):
    /// - Oversized (~1.22x) domed helmet + heavy hinged blast visor shield
    /// - Massive flared high horseshoe blast collar swallowing the lower helmet
    /// - Broad barrel chest + black diagonal harness straps/buckles + chest/back stencil (01..04)
    /// - Low oversized swinging V-shaped groin/pelvis blast apron
    /// - Short stubby bowed padded arms (15 deg A-frame) + Velcro cuff straps + chunky mitts
    /// - Short thick pillar legs with rounded black molded knee pads, Velcro straps, &amp; goofy square-toed boots.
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

            Material suitMat = GetOrCreateLitMat("Crew_SuitBase", new Color(0.25f, 0.30f, 0.21f), 0.08f, 0.22f);
            Material accentMat = GetOrCreateLitMat("Crew_AccentBase", new Color(0.32f, 0.37f, 0.25f), 0.22f, 0.38f);
            Material darkMat = GetOrCreateLitMat("Crew_GearDark", new Color(0.09f, 0.10f, 0.10f), 0.45f, 0.34f);
            Material strapMat = GetOrCreateLitMat("Crew_StrapBlack", new Color(0.06f, 0.065f, 0.068f), 0.25f, 0.26f);
            Material visorMat = GetOrCreateLitMat("Crew_VisorBase", new Color(0.14f, 0.16f, 0.16f), 0.65f, 0.88f);
            Material skinMat = GetOrCreateLitMat("Crew_HoodMask", new Color(0.14f, 0.15f, 0.14f), 0.05f, 0.18f);
            Material patchMat = GetOrCreateLitMat("Crew_PatchBase", new Color(0.84f, 0.62f, 0.18f), 0.08f, 0.24f);

            GameObject root = BuildCrewAvatarInstance(catalog, suitMat, accentMat, darkMat, strapMat, visorMat, skinMat, patchMat);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[KLAXON] Built stubby EOD-7 customization assets: {CatalogPath} & {PrefabPath}.");
            return (catalog, prefab);
        }

        public static GameObject BuildCrewAvatarInstance(
            CharacterCustomizationCatalogSO catalog,
            Material suitMat, Material accentMat, Material darkMat, Material visorMat, Material skinMat, Material patchMat)
        {
            return BuildCrewAvatarInstance(catalog, suitMat, accentMat, darkMat, darkMat, visorMat, skinMat, patchMat);
        }

        public static GameObject BuildCrewAvatarInstance(
            CharacterCustomizationCatalogSO catalog,
            Material suitMat, Material accentMat, Material darkMat, Material strapMat, Material visorMat, Material skinMat, Material patchMat)
        {
            var suitRends = new List<Renderer>();
            var helmAccentRends = new List<Renderer>();
            var visorRends = new List<Renderer>();
            var patchRends = new List<Renderer>();

            GameObject root = new GameObject("KlaxonCrewAvatar");
            GameObject upperRoot = new GameObject("UpperBodyPivot");
            upperRoot.transform.SetParent(root.transform, false);
            // Calibrated chunky 1.60m EOD-7 height (keeps 0.92-0.96m wide shoulders & flush boot soles at y=0.00m!)
            upperRoot.transform.localScale = new Vector3(1.0f, 1.111f, 1.0f);

            // Wide chunky padded pelvis block (sits low atop short stubby legs!)
            suitRends.Add(Box("Pelvis_Block", upperRoot.transform, new Vector3(0f, 0.53f, 0f), new Vector3(0.56f, 0.22f, 0.36f), suitMat));
            Box("Waist_Belt", upperRoot.transform, new Vector3(0f, 0.63f, 0f), new Vector3(0.60f, 0.08f, 0.39f), strapMat);
            Box("Waist_Buckle", upperRoot.transform, new Vector3(0f, 0.63f, 0.205f), new Vector3(0.11f, 0.09f, 0.03f), darkMat);

            // Low oversized V-shaped groin blast apron (flaps between the big black knee pads!)
            GameObject groinPivot = new GameObject("GroinApronPivot");
            groinPivot.transform.SetParent(upperRoot.transform, false);
            groinPivot.transform.localPosition = new Vector3(0f, 0.61f, 0.195f);
            suitRends.Add(Box("GroinApron_Top", groinPivot.transform, new Vector3(0f, -0.07f, 0.02f), new Vector3(0.38f, 0.15f, 0.085f), suitMat, Quaternion.Euler(-5f, 0f, 0f)));
            suitRends.Add(Box("GroinApron_Mid", groinPivot.transform, new Vector3(0f, -0.17f, 0.03f), new Vector3(0.28f, 0.12f, 0.085f), suitMat, Quaternion.Euler(-5f, 0f, 0f)));
            suitRends.Add(Box("GroinApron_Tip", groinPivot.transform, new Vector3(0f, -0.25f, 0.035f), new Vector3(0.15f, 0.11f, 0.080f), suitMat, Quaternion.Euler(-5f, 0f, 45f)));
            Box("GroinApron_TrimL", groinPivot.transform, new Vector3(-0.135f, -0.17f, 0.032f), new Vector3(0.030f, 0.165f, 0.090f), strapMat, Quaternion.Euler(-5f, 0f, -28f));
            Box("GroinApron_TrimR", groinPivot.transform, new Vector3(0.135f, -0.17f, 0.032f), new Vector3(0.030f, 0.165f, 0.090f), strapMat, Quaternion.Euler(-5f, 0f, 28f));

            // SUPER STUBBY, wide-set pillar legs (hip y=0.50m, x=±0.175m, big knee pads & goofy oversized boots!)
            (Transform legL, Transform kneeL) = BuildStubbyLeg("L", -0.175f, upperRoot.transform, suitMat, strapMat, darkMat, suitRends);
            (Transform legR, Transform kneeR) = BuildStubbyLeg("R", +0.175f, upperRoot.transform, suitMat, strapMat, darkMat, suitRends);

            // Broad Stubby Barrel Torso (base y=0.62m -> 0.62..1.06m!)
            GameObject torsoPivot = new GameObject("TorsoPivot");
            torsoPivot.transform.SetParent(upperRoot.transform, false);
            torsoPivot.transform.localPosition = new Vector3(0f, 0.62f, 0f);

            suitRends.Add(Box("TorsoMesh", torsoPivot.transform, new Vector3(0f, 0.22f, 0f), new Vector3(0.60f, 0.44f, 0.37f), suitMat));
            suitRends.Add(Box("ChestArmor_Plate", torsoPivot.transform, new Vector3(0f, 0.22f, 0.16f), new Vector3(0.52f, 0.36f, 0.11f), suitMat));
            suitRends.Add(Box("ShoulderPad_L", torsoPivot.transform, new Vector3(-0.33f, 0.39f, 0f), new Vector3(0.22f, 0.13f, 0.35f), suitMat, Quaternion.Euler(0f, 0f, 16f)));
            suitRends.Add(Box("ShoulderPad_R", torsoPivot.transform, new Vector3(+0.33f, 0.39f, 0f), new Vector3(0.22f, 0.13f, 0.35f), suitMat, Quaternion.Euler(0f, 0f, -16f)));

            // Thick black diagonal shoulder harness straps + heavy chest buckles + side straps
            Box("HarnessDiag_L", torsoPivot.transform, new Vector3(-0.14f, 0.22f, 0.205f), new Vector3(0.068f, 0.42f, 0.045f), strapMat, Quaternion.Euler(0f, 0f, 12f));
            Box("HarnessDiag_R", torsoPivot.transform, new Vector3(+0.14f, 0.22f, 0.205f), new Vector3(0.068f, 0.42f, 0.045f), strapMat, Quaternion.Euler(0f, 0f, -12f));
            Box("ChestStrap_Top", torsoPivot.transform, new Vector3(0f, 0.29f, 0.215f), new Vector3(0.46f, 0.060f, 0.040f), strapMat);
            Box("ChestBuckle_L", torsoPivot.transform, new Vector3(-0.14f, 0.29f, 0.238f), new Vector3(0.085f, 0.088f, 0.032f), darkMat);
            Box("ChestBuckle_R", torsoPivot.transform, new Vector3(+0.14f, 0.29f, 0.238f), new Vector3(0.085f, 0.088f, 0.032f), darkMat);
            Renderer micLedRend = Box("RadioMicLed", torsoPivot.transform, new Vector3(-0.155f, 0.345f, 0.232f), new Vector3(0.026f, 0.026f, 0.014f), darkMat);
            micLedRend.gameObject.SetActive(false); // stays hidden when silent — zero stray box on chest!
            Box("SideStrap_L", torsoPivot.transform, new Vector3(-0.300f, 0.14f, 0f), new Vector3(0.032f, 0.065f, 0.365f), strapMat);
            Box("SideStrap_R", torsoPivot.transform, new Vector3(+0.300f, 0.14f, 0f), new Vector3(0.032f, 0.065f, 0.365f), strapMat);

            // Rear ballast/oxygen pack
            Box("Backpack_Tank", torsoPivot.transform, new Vector3(0f, 0.22f, -0.25f), new Vector3(0.42f, 0.36f, 0.19f), darkMat);
            Box("Backpack_Strap", torsoPivot.transform, new Vector3(0f, 0.22f, -0.345f), new Vector3(0.44f, 0.055f, 0.03f), strapMat);

            // EXAGGERATED flared high horseshoe EOD-7 blast collar (dominates upper half!)
            GameObject collarPivot = new GameObject("BlastCollarPivot");
            collarPivot.transform.SetParent(torsoPivot.transform, false);
            collarPivot.transform.localPosition = new Vector3(0f, 0.42f, -0.01f);
            suitRends.Add(Box("Collar_Back", collarPivot.transform, new Vector3(0f, 0.10f, -0.175f), new Vector3(0.54f, 0.26f, 0.15f), suitMat, Quaternion.Euler(-16f, 0f, 0f)));
            suitRends.Add(Box("Collar_SideL", collarPivot.transform, new Vector3(-0.265f, 0.09f, -0.02f), new Vector3(0.15f, 0.24f, 0.38f), suitMat, Quaternion.Euler(0f, 10f, 16f)));
            suitRends.Add(Box("Collar_SideR", collarPivot.transform, new Vector3(+0.265f, 0.09f, -0.02f), new Vector3(0.15f, 0.24f, 0.38f), suitMat, Quaternion.Euler(0f, -10f, -16f)));
            suitRends.Add(Box("Collar_FrontRimL", collarPivot.transform, new Vector3(-0.205f, -0.02f, 0.155f), new Vector3(0.15f, 0.11f, 0.11f), suitMat, Quaternion.Euler(14f, -18f, 0f)));
            suitRends.Add(Box("Collar_FrontRimR", collarPivot.transform, new Vector3(+0.205f, -0.02f, 0.155f), new Vector3(0.15f, 0.11f, 0.11f), suitMat, Quaternion.Euler(14f, 18f, 0f)));
            Box("Collar_TrimBack", collarPivot.transform, new Vector3(0f, 0.22f, -0.21f), new Vector3(0.52f, 0.04f, 0.14f), strapMat, Quaternion.Euler(-16f, 0f, 0f));

            // Short Stubby Bowed Padded Arms (wide 15 deg A-frame stance!)
            (Transform armL, Transform elbowL) = BuildStubbyArm("L", -0.385f, torsoPivot.transform, suitMat, strapMat, darkMat, suitRends);
            (Transform armR, Transform elbowR) = BuildStubbyArm("R", +0.385f, torsoPivot.transform, suitMat, strapMat, darkMat, suitRends);

            // Shoulder patch socket (4 distinct pre-parented options on upper left sleeve!)
            GameObject patchSocket = new GameObject("Socket_ShoulderPatch");
            patchSocket.transform.SetParent(armL, false);
            patchSocket.transform.localPosition = new Vector3(-0.105f, -0.09f, 0.02f);

            GameObject p0 = new GameObject("Patch_0_Plain"); p0.transform.SetParent(patchSocket.transform, false);
            GameObject p1 = new GameObject("Patch_1_Chevron"); p1.transform.SetParent(patchSocket.transform, false);
            patchRends.Add(Box("ChevA", p1.transform, new Vector3(0f, 0.02f, -0.025f), new Vector3(0.020f, 0.08f, 0.032f), patchMat, Quaternion.Euler(35f, 0f, 0f)));
            patchRends.Add(Box("ChevB", p1.transform, new Vector3(0f, 0.02f, 0.025f), new Vector3(0.020f, 0.08f, 0.032f), patchMat, Quaternion.Euler(-35f, 0f, 0f)));
            GameObject p2 = new GameObject("Patch_2_HazardBar"); p2.transform.SetParent(patchSocket.transform, false);
            patchRends.Add(Box("BarTop", p2.transform, new Vector3(0f, 0.035f, 0f), new Vector3(0.022f, 0.034f, 0.145f), patchMat));
            patchRends.Add(Box("BarBot", p2.transform, new Vector3(0f, -0.035f, 0f), new Vector3(0.022f, 0.034f, 0.145f), patchMat));
            GameObject p3 = new GameObject("Patch_3_BioCircle"); p3.transform.SetParent(patchSocket.transform, false);
            patchRends.Add(Cyl("BioDisc", p3.transform, Vector3.zero, new Vector3(0.115f, 0.014f, 0.115f), Quaternion.Euler(0f, 0f, 90f), patchMat));
            var patchVariants = new[] { p0, p1, p2, p3 };

            // OVERSIZED (~1.22x) Head, Hinged Visor & Domed Helmet (top reaches ~1.42–1.45m!)
            GameObject headPivot = new GameObject("HeadMesh");
            headPivot.transform.SetParent(torsoPivot.transform, false);
            headPivot.transform.localPosition = new Vector3(0f, 0.50f, 0.01f); // world y ≈ 1.12m
            Box("HeadBalaclava", headPivot.transform, Vector3.zero, new Vector3(0.28f, 0.27f, 0.29f), skinMat);
            Cyl("MaskFilter", headPivot.transform, new Vector3(0f, -0.085f, 0.175f), new Vector3(0.11f, 0.06f, 0.11f), Quaternion.Euler(90f, 0f, 0f), darkMat);

            // Oversized Socket_Visor (heavy hinged black blast shield visor plate + brow bracket + side bolts!)
            GameObject visorSocket = new GameObject("Socket_Visor");
            visorSocket.transform.SetParent(headPivot.transform, false);
            visorSocket.transform.localPosition = new Vector3(0f, 0.105f, 0.095f);
            Box("VisorTopBracket", visorSocket.transform, new Vector3(0f, 0.025f, 0.10f), new Vector3(0.39f, 0.06f, 0.09f), darkMat);
            Box("VisorFrame_L", visorSocket.transform, new Vector3(-0.180f, -0.10f, 0.10f), new Vector3(0.050f, 0.21f, 0.060f), darkMat);
            Box("VisorFrame_R", visorSocket.transform, new Vector3(+0.180f, -0.10f, 0.10f), new Vector3(0.050f, 0.21f, 0.060f), darkMat);
            Box("VisorFrame_Bot", visorSocket.transform, new Vector3(0f, -0.205f, 0.10f), new Vector3(0.405f, 0.048f, 0.064f), darkMat);
            Cyl("VisorHingeL", visorSocket.transform, new Vector3(-0.205f, 0.0f, 0.055f), new Vector3(0.062f, 0.032f, 0.062f), Quaternion.Euler(0f, 0f, 90f), strapMat);
            Cyl("VisorHingeR", visorSocket.transform, new Vector3(+0.205f, 0.0f, 0.055f), new Vector3(0.062f, 0.032f, 0.062f), Quaternion.Euler(0f, 0f, 90f), strapMat);
            visorRends.Add(Box("VisorLens", visorSocket.transform, new Vector3(0f, -0.10f, 0.104f), new Vector3(0.320f, 0.175f, 0.034f), visorMat));

            // Oversized Socket_Helmet (top dome ~1.40m, top bracket ~1.44m!)
            GameObject helmSocket = new GameObject("Socket_Helmet");
            helmSocket.transform.SetParent(headPivot.transform, false);
            helmSocket.transform.localPosition = new Vector3(0f, 0.095f, -0.01f);

            // 0: Oversized EOD-7 Heavy Dome (default!)
            GameObject h0 = new GameObject("Helmet_0_EodDome"); h0.transform.SetParent(helmSocket.transform, false);
            helmAccentRends.Add(Sphere("DomeMain", h0.transform, new Vector3(0f, 0.02f, 0f), new Vector3(0.41f, 0.31f, 0.43f), accentMat));
            Box("TopBracket", h0.transform, new Vector3(0f, 0.125f, 0.125f), new Vector3(0.13f, 0.060f, 0.10f), darkMat);
            Box("RimBand", h0.transform, new Vector3(0f, -0.035f, 0.01f), new Vector3(0.425f, 0.048f, 0.435f), strapMat);

            // 1: Ribbed Miner Dome
            GameObject h1 = new GameObject("Helmet_1_MinerDome"); h1.transform.SetParent(helmSocket.transform, false);
            helmAccentRends.Add(Sphere("Dome", h1.transform, new Vector3(0f, 0.02f, 0f), new Vector3(0.40f, 0.29f, 0.42f), accentMat));
            Box("RibC", h1.transform, new Vector3(0f, 0.11f, 0f), new Vector3(0.065f, 0.13f, 0.39f), darkMat);
            Box("LampMount", h1.transform, new Vector3(0f, 0.08f, 0.205f), new Vector3(0.085f, 0.065f, 0.075f), darkMat);

            // 2: Radio Comms Cap
            GameObject h2 = new GameObject("Helmet_2_RadioCap"); h2.transform.SetParent(helmSocket.transform, false);
            helmAccentRends.Add(Sphere("CapShell", h2.transform, new Vector3(0f, 0.02f, -0.01f), new Vector3(0.37f, 0.28f, 0.39f), accentMat));
            Box("EarCupL", h2.transform, new Vector3(-0.200f, -0.04f, 0f), new Vector3(0.075f, 0.145f, 0.145f), darkMat);
            Box("EarCupR", h2.transform, new Vector3(+0.200f, -0.04f, 0f), new Vector3(0.075f, 0.145f, 0.145f), darkMat);
            Cyl("Antenna", h2.transform, new Vector3(-0.208f, 0.21f, -0.06f), new Vector3(0.020f, 0.22f, 0.020f), Quaternion.identity, darkMat);

            // 3: Welded Utility Helm
            GameObject h3 = new GameObject("Helmet_3_WeldedUtility"); h3.transform.SetParent(helmSocket.transform, false);
            helmAccentRends.Add(Box("BoxShell", h3.transform, new Vector3(0f, 0.03f, 0f), new Vector3(0.40f, 0.27f, 0.41f), accentMat));
            Box("WeldRim", h3.transform, new Vector3(0f, -0.07f, 0.035f), new Vector3(0.43f, 0.050f, 0.45f), darkMat);
            Box("BrowPlate", h3.transform, new Vector3(0f, 0.025f, 0.210f), new Vector3(0.37f, 0.085f, 0.050f), darkMat);
            var helmVariants = new[] { h0, h1, h2, h3 };

            // Stencil Quads / Depth-tested Text ("01".."04") on chest plate & rear pack
            TextMesh chestText = CreateStencilText("ChestStencilQuad", torsoPivot.transform, new Vector3(0f, 0.16f, 0.226f), 180f, 0.025f);
            TextMesh backText = CreateStencilText("BackStencilQuad", torsoPivot.transform, new Vector3(0f, 0.22f, -0.352f), 0f, 0.028f);

            CharacterAppearanceApplier applier = root.AddComponent<CharacterAppearanceApplier>();
            applier.ConfigureRig(
                catalog, helmSocket.transform, visorSocket.transform, patchSocket.transform,
                helmVariants, patchVariants,
                suitRends.ToArray(), helmAccentRends.ToArray(), visorRends.ToArray(), patchRends.ToArray(),
                chestText, backText,
                upperRoot.transform, legL, legR, armL, armR,
                torsoPivot.transform, headPivot.transform, groinPivot.transform, collarPivot.transform,
                kneeL, kneeR, elbowL, elbowR, micLedRend);
            applier.Apply(CharacterAppearanceState.Default, catalog);
            return root;
        }

        private static (Transform hip, Transform knee) BuildStubbyLeg(
            string tag, float hipX, Transform parent,
            Material suitMat, Material strapMat, Material darkMat, List<Renderer> suitRends)
        {
            GameObject hip = new GameObject($"LegPivot_{tag}");
            hip.transform.SetParent(parent, false);
            hip.transform.localPosition = new Vector3(hipX, 0.50f, 0f);
            suitRends.Add(Box($"Thigh_{tag}", hip.transform, new Vector3(0f, -0.11f, 0f), new Vector3(0.235f, 0.24f, 0.265f), suitMat));
            Box($"ThighBand_{tag}", hip.transform, new Vector3(0f, -0.16f, 0f), new Vector3(0.25f, 0.044f, 0.28f), strapMat);

            GameObject knee = new GameObject($"KneePivot_{tag}");
            knee.transform.SetParent(hip.transform, false);
            knee.transform.localPosition = new Vector3(0f, -0.22f, 0f); // y = 0.28m off ground

            // Big oversized rounded black molded knee pad + 2 thick shin straps!
            Sphere($"KneePad_{tag}", knee.transform, new Vector3(0f, 0.01f, 0.135f), new Vector3(0.235f, 0.195f, 0.15f), darkMat);
            suitRends.Add(Box($"Shin_{tag}", knee.transform, new Vector3(0f, -0.10f, 0f), new Vector3(0.23f, 0.20f, 0.255f), suitMat));
            Box($"ShinStrap1_{tag}", knee.transform, new Vector3(0f, -0.02f, -0.01f), new Vector3(0.248f, 0.042f, 0.275f), strapMat);
            Box($"ShinStrap2_{tag}", knee.transform, new Vector3(0f, -0.12f, 0f), new Vector3(0.248f, 0.042f, 0.272f), strapMat);

            // Goofy oversized chunky square-toed armored boot cover (bottom touches y = 0.00m!)
            Box($"Boot_{tag}", knee.transform, new Vector3(0f, -0.20f, 0.065f), new Vector3(0.275f, 0.16f, 0.38f), darkMat);
            Box($"BootToe_{tag}", knee.transform, new Vector3(0f, -0.228f, 0.215f), new Vector3(0.265f, 0.105f, 0.12f), strapMat);
            return (hip.transform, knee.transform);
        }

        private static (Transform shoulder, Transform elbow) BuildStubbyArm(
            string tag, float shoulderX, Transform parent,
            Material suitMat, Material strapMat, Material darkMat, List<Renderer> suitRends)
        {
            GameObject shoulder = new GameObject($"ArmPivot_{tag}");
            shoulder.transform.SetParent(parent, false);
            shoulder.transform.localPosition = new Vector3(shoulderX, 0.34f, 0f);
            suitRends.Add(Box($"UpperArm_{tag}", shoulder.transform, new Vector3(0f, -0.105f, 0f), new Vector3(0.20f, 0.23f, 0.21f), suitMat));

            GameObject elbow = new GameObject($"ElbowPivot_{tag}");
            elbow.transform.SetParent(shoulder.transform, false);
            elbow.transform.localPosition = new Vector3(0f, -0.20f, 0f);
            suitRends.Add(Box($"Forearm_{tag}", elbow.transform, new Vector3(0f, -0.095f, 0f), new Vector3(0.19f, 0.21f, 0.20f), suitMat));
            Box($"WristCuff_{tag}", elbow.transform, new Vector3(0f, -0.17f, 0f), new Vector3(0.208f, 0.056f, 0.218f), strapMat);
            Box($"Glove_{tag}", elbow.transform, new Vector3(0f, -0.25f, 0.015f), new Vector3(0.185f, 0.16f, 0.195f), darkMat);
            return (shoulder.transform, elbow.transform);
        }

        private static TextMesh CreateStencilText(string name, Transform parent, Vector3 localPos, float rotY, float charSize)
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
            tm.characterSize = charSize;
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
            if (m != null)
            {
                m.SetColor("_BaseColor", col);
                m.SetFloat("_Metallic", metallic);
                m.SetFloat("_Smoothness", smoothness);
                EditorUtility.SetDirty(m);
                return m;
            }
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
