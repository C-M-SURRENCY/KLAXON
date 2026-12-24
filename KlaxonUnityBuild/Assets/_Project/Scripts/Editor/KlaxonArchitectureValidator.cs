using System.Collections.Generic;
using System.Text;
using Klaxon.BunkerGen;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Data;
using Klaxon.Items;
using Klaxon.Networking;
using Klaxon.Settings;
using Klaxon.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Klaxon.Editor
{
    /// <summary>
    /// Phase 8 Automated Architecture, 10-Seed PCG, 18-Item, VFX, Audio, and Live PlayMode Validator.
    /// Zero mutation of committed assets — read-only audit + live PlayMode detonation/runtime assertions.
    /// </summary>
    public static class KlaxonArchitectureValidator
    {
        private static readonly WorldItemKind[] All18Items =
        {
            WorldItemKind.Canteen,
            WorldItemKind.SignalFlare,
            WorldItemKind.WindUpTimer,
            WorldItemKind.WheelGrease,
            WorldItemKind.CoolantPatch,
            WorldItemKind.Co2Extinguisher,
            WorldItemKind.FilmReel,
            WorldItemKind.ClassifiedDossier,
            WorldItemKind.IsotopeVial,
            WorldItemKind.TelemetryCore,
            WorldItemKind.RubberDoorWedge,
            WorldItemKind.CartBell,
            WorldItemKind.VodkaFlask,
            WorldItemKind.SovietFlashlight,
            WorldItemKind.DuctTape,
            WorldItemKind.ThermiteFlare,
            WorldItemKind.GramophoneRadio,
            WorldItemKind.NagantRevolver
        };

        private static readonly string[] RequiredShaders =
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

        private static readonly string[] RequiredVfxMaterials =
        {
            "VFX/Mat_VFX_CorditeSmoke",
            "VFX/Mat_VFX_ImpactSparks",
            "VFX/Mat_VFX_SteamPuff",
            "VFX/Mat_VFX_DustPuff",
            "VFX/Mat_VFX_DustMotes",
            "VFX/Mat_VFX_WaterSpray",
            "VFX/Mat_VFX_SlapSparks",
            "VFX/Mat_VFX_EmberGlow",
            "VFX/Mat_VFX_FlashlightBeam",
            "VFX/Mat_VFX_TracerLine"
        };

        [MenuItem("KLAXON/Validation/Run 10-Seed & Architecture Audit")]
        public static void RunFullEditModeAudit()
        {
            var sb = new StringBuilder();
            int failures = 0;
            sb.AppendLine("=== [KLAXON ARCH AUDIT] 10-SEED & ASSET MATRIX ===");

            // 1. 10-Seed Procedural Bunker Generation Matrix (1001..1010)
            sb.AppendLine("Seed | Dest         | Cells | Cycles | Depts | PBFS | DBFS | CorrH(m)   | SideH(m)   | ContH | DuctMin | Grate(m) | Status");
            var generator = new BunkerGenerator();
            for (int i = 0; i < 10; i++)
            {
                int seed = 1001 + i;
                BunkerDestination dest = (BunkerDestination)(i % 3); // rotates SaltDepot, PumpHouse, ReactorAnnex
                LayoutManifest m = generator.Generate(i % 3 + 1, 6, 3, 4, seed, dest);
                bool valid = BunkerGenerator.ValidateBunker(m, out List<string> issues);

                float minCorrH = 99f, maxCorrH = 0f, minSideH = 99f, maxSideH = 0f, contH = 0f, minDuct = 99f;
                for (int p = 0; p < m.Placements.Count; p++)
                {
                    ChunkPlacement cp = m.Placements[p];
                    if (cp.Kind == ChunkKind.ContainmentRoom) contH = cp.ClearHeightM;
                    else if (cp.Kind == ChunkKind.BypassCorridor) continue;
                    else if (cp.SpineOrderIndex < 0)
                    {
                        minSideH = Mathf.Min(minSideH, cp.ClearHeightM);
                        maxSideH = Mathf.Max(maxSideH, cp.ClearHeightM);
                    }
                    else
                    {
                        minCorrH = Mathf.Min(minCorrH, cp.ClearHeightM);
                        maxCorrH = Mathf.Max(maxCorrH, cp.ClearHeightM);
                        if (cp.OverheadDuctClearM > 0.01f) minDuct = Mathf.Min(minDuct, cp.OverheadDuctClearM);
                    }
                }

                bool rowOk = valid && !m.FallbackUsed && m.CycleCount >= 2 && m.AllDepartmentsPresent && m.PlayerBfsReachable && m.DollyBfsReachable;
                if (!rowOk) failures++;
                string destShort = m.Profile.Destination.ToString().PadRight(12);
                sb.AppendLine($"{seed} | {destShort} | {m.Placements.Count,5} | {m.CycleCount,6} | {(m.AllDepartmentsPresent ? "7/7" : "MISS"),5} | {(m.PlayerBfsReachable ? "PASS" : "FAIL"),4} | {(m.DollyBfsReachable ? "PASS" : "FAIL"),4} | {minCorrH:0.00}-{maxCorrH:0.00} | {minSideH:0.00}-{maxSideH:0.00} | {contH:0.00}m | {minDuct:0.00}m   | {m.StartingVentEuclideanDistM:00.0}m    | {(rowOk ? "PASS" : "FAIL: " + string.Join("; ", issues))}");
            }

            // 2. Player Scale & PhysicsFeelConfig Check
            PhysicsFeelConfigSO feel = AssetDatabase.LoadAssetAtPath<PhysicsFeelConfigSO>("Assets/_Project/Config/Game/PhysicsFeelConfig.asset");
            GameObject netPlayer = AssetDatabase.LoadAssetAtPath<GameObject>(KlaxonNetPrefabBuilder.NetworkPlayerPrefabPath);
            CharacterController npCc = netPlayer != null ? netPlayer.GetComponent<CharacterController>() : null;
            Transform npCam = netPlayer != null ? netPlayer.transform.Find("OwnerCamera") : null;
            bool scaleOk = feel != null && feel.standHeightM >= 1.58f && feel.standHeightM <= 1.65f
                && npCc != null && Mathf.Abs(npCc.height - 1.60f) < 0.02f && Mathf.Abs(npCc.radius - 0.43f) < 0.01f
                && npCam != null && npCam.localPosition.y >= 1.30f && npCam.localPosition.y <= 1.34f;
            if (!scaleOk) failures++;
            sb.AppendLine($"[SCALE] PhysicsFeel standH={(feel != null ? feel.standHeightM : 0f):0.00}m, crouchH={(feel != null ? feel.crouchHeightM : 0f):0.00}m | NetPlayer CC h={(npCc != null ? npCc.height : 0f):0.00}m r={(npCc != null ? npCc.radius : 0f):0.00}m eyeY={(npCam != null ? npCam.localPosition.y : 0f):0.00}m -> {(scaleOk ? "PASS" : "FAIL")}");

            // 3. Cel-Dither StylizedLookConfig Check
            StylizedLookConfigSO look = AssetDatabase.LoadAssetAtPath<StylizedLookConfigSO>("Assets/_Project/Config/Game/StylizedLookConfig.asset");
            bool lookOk = look != null && look.posterizeSteps == 10 && look.ditherStrength >= 0.38f && look.outlineStrength >= 0.85f
                && look.deepShadowAnchorColor.r >= 0.075f && look.inkColor.r >= 0.08f;
            if (!lookOk) failures++;
            sb.AppendLine($"[CEL-DITHER] steps={(look != null ? look.posterizeSteps : 0)} str={(look != null ? look.posterizeStrength : 0f):0.00} bandSharp={(look != null ? look.bandSharpness : 0f):0.00} dither={(look != null ? look.ditherStrength : 0f):0.00} outline={(look != null ? look.outlineStrength : 0f):0.00} -> {(lookOk ? "PASS" : "FAIL")}");

            // 4. Exhaustive 18-Item Audit (Prefab + Textured Materials + Icon + NetSync)
            int itemsPassed = 0;
            for (int i = 0; i < All18Items.Length; i++)
            {
                WorldItemKind k = All18Items[i];
                GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Items/Pickup_{k}.prefab");
                Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Project/UI/Icons/Icon_{k}.png");
                bool hasNet = pf != null && pf.GetComponent<NetworkItemPickupSync>() != null && pf.GetComponent<WorldItemPickup>() != null;
                int pinkMats = 0, texturedRends = 0, totalRends = 0;
                if (pf != null)
                {
                    Renderer[] rends = pf.GetComponentsInChildren<Renderer>(true);
                    totalRends = rends.Length;
                    for (int r = 0; r < rends.Length; r++)
                    {
                        Material mat = rends[r].sharedMaterial;
                        if (IsPinkOrBroken(mat)) pinkMats++;
                        else if (mat.mainTexture != null || mat.IsKeywordEnabled("_EMISSION")) texturedRends++;
                    }
                }
                bool iconOk = icon != null && icon.width == 128 && icon.height == 128;
                bool ok = pf != null && hasNet && iconOk && pinkMats == 0 && totalRends > 0 && texturedRends == totalRends;
                if (ok) itemsPassed++;
                else
                {
                    failures++;
                    sb.AppendLine($"  [ITEM FAIL] {k}: pf={pf != null} net={hasNet} icon={iconOk} pink={pinkMats} tex={texturedRends}/{totalRends}");
                }
            }
            sb.AppendLine($"[ITEMS-18] {itemsPassed}/{All18Items.Length} textured prefabs + 128x128 icons + FishNet sync -> {(itemsPassed == All18Items.Length ? "PASS" : "FAIL")}");

            // 5. Saved VFX Materials & Always Included Shaders Check
            int vfxOkCount = 0;
            for (int i = 0; i < RequiredVfxMaterials.Length; i++)
            {
                Material m = Resources.Load<Material>(RequiredVfxMaterials[i]);
                if (m != null && !IsPinkOrBroken(m)) vfxOkCount++;
                else { failures++; sb.AppendLine($"  [VFX FAIL] Missing or broken: {RequiredVfxMaterials[i]}"); }
            }

            int shadersRegistered = 0;
            Object[] gfxAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            var included = new HashSet<string>();
            if (gfxAssets != null && gfxAssets.Length > 0)
            {
                SerializedObject so = new SerializedObject(gfxAssets[0]);
                SerializedProperty arr = so.FindProperty("m_AlwaysIncludedShaders");
                if (arr != null && arr.isArray)
                {
                    for (int i = 0; i < arr.arraySize; i++)
                    {
                        Shader sh = arr.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                        if (sh != null) included.Add(sh.name);
                    }
                }
            }
            for (int i = 0; i < RequiredShaders.Length; i++)
            {
                if (included.Contains(RequiredShaders[i])) shadersRegistered++;
                else { failures++; sb.AppendLine($"  [SHADER FAIL] Not in Always Included Shaders: {RequiredShaders[i]}"); }
            }
            sb.AppendLine($"[VFX & SHADERS] VFX mats={vfxOkCount}/{RequiredVfxMaterials.Length} | AlwaysIncluded={shadersRegistered}/{RequiredShaders.Length} -> {(vfxOkCount == RequiredVfxMaterials.Length && shadersRegistered == RequiredShaders.Length ? "PASS" : "FAIL")}");

            // 6. Scene Audit (StagingLobby fog==false, player scale, 0 pink materials, 0 unassigned scene AudioSources)
            string originalScene = SceneManager.GetActiveScene().path;
            string[] scenes =
            {
                "Assets/_Project/Scenes/StagingLobby.unity",
                "Assets/_Project/Scenes/Phase1_GreyboxTest.unity",
                "Assets/_Project/Scenes/TitleScreen.unity"
            };
            for (int s = 0; s < scenes.Length; s++)
            {
                Scene opened = EditorSceneManager.OpenScene(scenes[s], OpenSceneMode.Single);
                int pinkInScene = 0;
                int unroutedAudio = 0;
                GameObject[] roots = opened.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                {
                    Renderer[] rends = roots[r].GetComponentsInChildren<Renderer>(true);
                    for (int k = 0; k < rends.Length; k++)
                    {
                        if (rends[k] is ParticleSystemRenderer && rends[k].sharedMaterial == null) continue;
                        if (IsPinkOrBroken(rends[k].sharedMaterial)) pinkInScene++;
                    }
                    AudioSource[] srcs = roots[r].GetComponentsInChildren<AudioSource>(true);
                    for (int k = 0; k < srcs.Length; k++)
                    {
                        if (srcs[k].outputAudioMixerGroup == null) unroutedAudio++;
                    }
                }

                bool fogOk = !scenes[s].Contains("StagingLobby") || !RenderSettings.fog;
                bool sceneOk = pinkInScene == 0 && unroutedAudio == 0 && fogOk;
                if (!sceneOk) failures++;
                sb.AppendLine($"[SCENE] {opened.name}: fog={RenderSettings.fog} (ok={fogOk}), pinkMats={pinkInScene}, unroutedSceneAudio={unroutedAudio} -> {(sceneOk ? "PASS" : "FAIL")}");
            }

            if (!string.IsNullOrEmpty(originalScene))
            {
                EditorSceneManager.OpenScene(originalScene, OpenSceneMode.Single);
            }

            sb.AppendLine($"=== [KLAXON ARCH AUDIT] COMPLETE: {(failures == 0 ? "ALL PASSED (0 FAILURES)" : $"{failures} FAILURE(S)")} ===");
            if (failures == 0) Debug.Log(sb.ToString());
            else Debug.LogError(sb.ToString());
        }

        [MenuItem("KLAXON/Validation/Run Live PlayMode Runtime Audit")]
        public static void RunLivePlayModeAudit()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[KLAXON RUNTIME AUDIT] Enter Play Mode first!");
                return;
            }

            string sceneName = SceneManager.GetActiveScene().name;
            var sb = new StringBuilder();
            int failures = 0;
            sb.AppendLine($"=== [KLAXON RUNTIME AUDIT] Scene={sceneName} ===");

            // 1. Shadow budget <= 3 active shadow-casting lights
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            int shadowLights = 0;
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].isActiveAndEnabled && lights[i].shadows != LightShadows.None && lights[i].intensity > 0.01f)
                {
                    shadowLights++;
                }
            }
            bool shadowOk = shadowLights <= 3;
            if (!shadowOk) failures++;
            sb.AppendLine($"[SHADOWS] activeShadowLights={shadowLights} (cap<=3) -> {(shadowOk ? "PASS" : "FAIL")}");

            // 2. StagingLobby fog == false
            if (sceneName.Contains("StagingLobby"))
            {
                bool fogOk = !RenderSettings.fog;
                if (!fogOk) failures++;
                sb.AppendLine($"[LOBBY FOG] RenderSettings.fog={RenderSettings.fog} -> {(fogOk ? "PASS" : "FAIL")}");
            }

            // 3. 100% AudioSource mixer routing check
            AudioSource[] allAudio = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int unrouted = 0;
            for (int i = 0; i < allAudio.Length; i++)
            {
                if (allAudio[i] != null && allAudio[i].outputAudioMixerGroup == null)
                {
                    unrouted++;
                    sb.AppendLine($"  [AUDIO UNROUTED] {allAudio[i].gameObject.name}");
                }
            }
            if (unrouted > 0) failures++;
            sb.AppendLine($"[AUDIO] {allAudio.Length - unrouted}/{allAudio.Length} AudioSources routed through KlaxonMixer.mixer -> {(unrouted == 0 ? "PASS" : "FAIL")}");

            // 4. 100% ParticleSystemRenderer material check (0 pink/null)
            ParticleSystemRenderer[] psRends = Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int brokenPs = 0;
            for (int i = 0; i < psRends.Length; i++)
            {
                if (IsPinkOrBroken(psRends[i].sharedMaterial))
                {
                    brokenPs++;
                    sb.AppendLine($"  [VFX BROKEN] {psRends[i].gameObject.name}");
                }
            }
            if (brokenPs > 0) failures++;
            sb.AppendLine($"[PARTICLES] {psRends.Length - brokenPs}/{psRends.Length} ParticleSystems have valid saved URP materials -> {(brokenPs == 0 ? "PASS" : "FAIL")}");

            // 5. PropSurfaceAnchor & Phase 4 Detonation Chamber check (Phase1_GreyboxTest only)
            if (sceneName.Contains("Phase1_GreyboxTest"))
            {
                PropSurfaceAnchor[] anchors = Object.FindObjectsByType<PropSurfaceAnchor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                int occupiedAnchors = 0;
                for (int i = 0; i < anchors.Length; i++)
                {
                    if (anchors[i] != null && anchors[i].IsOccupied) occupiedAnchors++;
                }
                bool anchorsOk = anchors.Length > 0 && occupiedAnchors > 0;
                if (!anchorsOk) failures++;
                sb.AppendLine($"[SURFACE ANCHORS] total={anchors.Length}, occupied={occupiedAnchors} -> {(anchorsOk ? "PASS" : "FAIL")}");

                // Live Phase 4 Detonation Chamber verification!
                DetonationSequenceController det = Object.FindAnyObjectByType<DetonationSequenceController>();
                if (det != null)
                {
                    det.TriggerDetonationSequenceNow("AUTOMATED VALIDATION OVERHEAT", skipToChamber: true);
                    Camera repCam = det.ReplayCamera;
                    bool chamberOk = det.IsDetonationChamberActive
                        && repCam != null
                        && repCam.enabled
                        && repCam.clearFlags == CameraClearFlags.SolidColor
                        && RenderSettings.skybox == null
                        && det.IsTinnitusFilterActive;
                    if (!chamberOk) failures++;
                    sb.AppendLine($"[DETONATION CHAMBER] active={det.IsDetonationChamberActive}, camClear={(repCam != null ? repCam.clearFlags.ToString() : "null")}, skyboxNull={RenderSettings.skybox == null}, tinnitusLpf={det.IsTinnitusFilterActive} -> {(chamberOk ? "PASS" : "FAIL")}");
                }
            }

            sb.AppendLine($"=== [KLAXON RUNTIME AUDIT] COMPLETE: {(failures == 0 ? "ALL PASSED (0 FAILURES)" : $"{failures} FAILURE(S)")} ===");
            if (failures == 0) Debug.Log(sb.ToString());
            else Debug.LogError(sb.ToString());
        }

        private static bool IsPinkOrBroken(Material m)
        {
            if (m == null || m.shader == null) return true;
            string n = m.shader.name;
            return string.IsNullOrEmpty(n) || n.Contains("InternalErrorShader") || n.Contains("Error");
        }
    }
}
