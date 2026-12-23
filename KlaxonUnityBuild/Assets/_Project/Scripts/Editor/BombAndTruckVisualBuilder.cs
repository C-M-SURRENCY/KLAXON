using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
using Klaxon.Items;
using Klaxon.Networking;
using UnityEngine;

namespace Klaxon.Editor
{
    /// <summary>
    /// Reusable stylized low-poly greybox builders for:
    /// 1) Cold-War atomic bomb silhouette + cradle straps + inspection window + Soviet stencil plate
    /// 2) Diegetic analog handlebar instrument panel (Heat needle, 3 Integrity bulbs, Coolant bar, Red warning dome)
    /// 3) Ural/ZiL Cold-War Soviet flatbed cargo truck with hinged unloading ramp &amp; fog-slicing lights
    /// Includes clean HumanArtSwapSlot transforms so human-authored meshes drop in cleanly later.
    /// </summary>
    public static class BombAndTruckVisualBuilder
    {
        public static (Renderer inspectRend, Light inspectLight, Renderer domeRend, Light domeLight) BuildAtomicBombAndPanel(
            Transform dollyRoot,
            Transform casingPivot,
            BombDollyController localDolly,
            NetworkBombDolly netDolly,
            Material steelMat,
            Material warheadMat,
            Material brassMat,
            Material hazardMat,
            Material darkIronMat,
            Material redEmissiveMat,
            Material greenEmissiveMat,
            Material cyanEmissiveMat)
        {
            // Clean swap slot for human-authored atomic bomb mesh later (Valve Jan 2026 policy compliant)
            GameObject swapSlot = new GameObject("HumanArtSwapSlot_AtomicBomb");
            swapSlot.transform.SetParent(casingPivot, false);
            swapSlot.transform.localPosition = new Vector3(0f, 0.34f, 0f);

            // Central riveted steel casing drum
            CreateCyl("Casing_CenterDrum", swapSlot.transform, Vector3.zero, new Vector3(0.68f, 0.42f, 0.68f), Quaternion.Euler(90f, 0f, 0f), warheadMat, true);
            // Tapered forward shoulder & rear aft cone
            CreateCyl("Casing_ForwardShoulder", swapSlot.transform, new Vector3(0f, 0f, 0.48f), new Vector3(0.56f, 0.16f, 0.56f), Quaternion.Euler(90f, 0f, 0f), warheadMat, false);
            CreateCyl("Casing_RearTaper", swapSlot.transform, new Vector3(0f, 0f, -0.46f), new Vector3(0.54f, 0.16f, 0.54f), Quaternion.Euler(90f, 0f, 0f), warheadMat, false);
            CreateCyl("Casing_TailNeck", swapSlot.transform, new Vector3(0f, 0f, -0.66f), new Vector3(0.36f, 0.14f, 0.36f), Quaternion.Euler(90f, 0f, 0f), darkIronMat, false);

            // Bolted rounded nose cone + contact probe + lifting eye ring
            GameObject nose = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            nose.name = "Casing_BoltedNoseCone";
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            nose.transform.SetParent(swapSlot.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0f, 0.62f);
            nose.transform.localScale = new Vector3(0.52f, 0.52f, 0.58f);
            nose.GetComponent<Renderer>().sharedMaterial = steelMat;

            CreateCyl("Nose_ProbeTip", swapSlot.transform, new Vector3(0f, 0f, 0.96f), new Vector3(0.08f, 0.11f, 0.08f), Quaternion.Euler(90f, 0f, 0f), brassMat, false);
            CreateBox("Nose_LiftingLug", swapSlot.transform, new Vector3(0f, 0.30f, 0.42f), new Vector3(0.06f, 0.14f, 0.16f), steelMat, false);

            // 3 raised bolted compression bands + rivet studs
            float[] bandZs = { -0.26f, 0.04f, 0.32f };
            for (int b = 0; b < bandZs.Length; b++)
            {
                CreateCyl($"Casing_Band_{b}", swapSlot.transform, new Vector3(0f, 0f, bandZs[b]), new Vector3(0.73f, 0.032f, 0.73f), Quaternion.Euler(90f, 0f, 0f), darkIronMat, false);
                for (int r = 0; r < 8; r++)
                {
                    float ang = r * Mathf.PI * 2f / 8f;
                    Vector3 rPos = new Vector3(Mathf.Cos(ang) * 0.365f, Mathf.Sin(ang) * 0.365f, bandZs[b]);
                    CreateBox($"Rivet_{b}_{r}", swapSlot.transform, rPos, Vector3.one * 0.035f, brassMat, false);
                }
            }

            // Amber/black hazard stripe collar + Soviet stencil plate on flanks
            CreateCyl("Casing_HazardCollar", swapSlot.transform, new Vector3(0f, 0f, 0.21f), new Vector3(0.705f, 0.065f, 0.705f), Quaternion.Euler(90f, 0f, 0f), hazardMat, false);
            CreateBox("Casing_SovietStencilPlate_L", swapSlot.transform, new Vector3(-0.345f, 0.08f, 0.0f), new Vector3(0.02f, 0.16f, 0.34f), hazardMat, false);
            CreateBox("Casing_SovietStencilPlate_R", swapSlot.transform, new Vector3(+0.345f, 0.08f, 0.0f), new Vector3(0.02f, 0.16f, 0.34f), hazardMat, false);
            CreateBox("Casing_RedStripe_Top", swapSlot.transform, new Vector3(0f, 0.335f, -0.05f), new Vector3(0.14f, 0.025f, 0.42f), redEmissiveMat, false);

            // 4 bolted tail fins + circular stabilizer shroud ring
            for (int f = 0; f < 4; f++)
            {
                float deg = 45f + f * 90f;
                GameObject finPivot = new GameObject($"TailFin_{f}");
                finPivot.transform.SetParent(swapSlot.transform, false);
                finPivot.transform.localPosition = new Vector3(0f, 0f, -0.68f);
                finPivot.transform.localRotation = Quaternion.Euler(0f, 0f, deg);
                CreateBox("FinBlade", finPivot.transform, new Vector3(0f, 0.31f, 0f), new Vector3(0.032f, 0.38f, 0.34f), steelMat, false);
            }

            // Compact shroud bars approximating a bolted tail stabilizer ring (keeps rear view clean!)
            CreateBox("TailRing_Top", swapSlot.transform, new Vector3(0f, 0.34f, -0.78f), new Vector3(0.46f, 0.035f, 0.12f), darkIronMat, false);
            CreateBox("TailRing_Bot", swapSlot.transform, new Vector3(0f, -0.34f, -0.78f), new Vector3(0.46f, 0.035f, 0.12f), darkIronMat, false);
            CreateBox("TailRing_L", swapSlot.transform, new Vector3(-0.34f, 0f, -0.78f), new Vector3(0.035f, 0.46f, 0.12f), darkIronMat, false);
            CreateBox("TailRing_R", swapSlot.transform, new Vector3(0.34f, 0f, -0.78f), new Vector3(0.035f, 0.46f, 0.12f), darkIronMat, false);

            // Twin external coolant valve pipes with brass shutoff wheels along flanks
            for (int side = -1; side <= 1; side += 2)
            {
                string tag = side < 0 ? "L" : "R";
                CreateCyl($"CoolantPipe_{tag}", swapSlot.transform, new Vector3(side * 0.38f, -0.05f, 0.02f), new Vector3(0.055f, 0.34f, 0.055f), Quaternion.Euler(90f, 0f, 0f), steelMat, false);
                CreateCyl($"CoolantValve_{tag}", swapSlot.transform, new Vector3(side * 0.43f, -0.05f, 0.14f), new Vector3(0.14f, 0.022f, 0.14f), Quaternion.Euler(0f, 0f, 90f), brassMat, false);
            }

            // Recessed armored glowing inspection window visible directly while pushing from rear!
            CreateBox("InspectionBezel", swapSlot.transform, new Vector3(0f, 0.25f, -0.35f), new Vector3(0.24f, 0.16f, 0.08f), darkIronMat, false);
            GameObject winObj = CreateBox("InspectionCoreWindow", swapSlot.transform, new Vector3(0f, 0.25f, -0.39f), new Vector3(0.17f, 0.10f, 0.03f), greenEmissiveMat, false);
            Renderer inspectRend = winObj.GetComponent<Renderer>();
            Light inspectLight = winObj.AddComponent<Light>();
            inspectLight.type = LightType.Point;
            inspectLight.range = 2.2f;
            inspectLight.intensity = 0.7f;

            // Physical steel hold-down strap bands cinching the bomb inside the cradle
            CreateBox("CradleStrap_Front", casingPivot, new Vector3(0f, 0.22f, 0.26f), new Vector3(0.76f, 0.48f, 0.05f), darkIronMat, false);
            CreateBox("CradleStrap_Rear", casingPivot, new Vector3(0f, 0.22f, -0.22f), new Vector3(0.76f, 0.48f, 0.05f), darkIronMat, false);

            // Diegetic brutalist Soviet analog handlebar instrument console (mounted between rear push handles!)
            GameObject panelRoot = new GameObject("DiegeticHandlebarPanel");
            panelRoot.transform.SetParent(dollyRoot, false);
            panelRoot.transform.localPosition = new Vector3(0f, 1.01f, -1.00f);
            panelRoot.transform.localRotation = Quaternion.Euler(34f, 0f, 0f); // tilted cleanly toward first-person pusher!

            // Angled armored housing box
            CreateBox("PanelHousing", panelRoot.transform, Vector3.zero, new Vector3(0.58f, 0.22f, 0.10f), darkIronMat, false);
            CreateBox("PanelFaceplate", panelRoot.transform, new Vector3(0f, 0f, -0.048f), new Vector3(0.53f, 0.18f, 0.015f), steelMat, false);

            // 1) Physical rotating needle Heat Gauge (left side of panel — crisp raised colored zone ticks!)
            CreateCyl("HeatGaugeBezel", panelRoot.transform, new Vector3(-0.145f, 0.005f, -0.056f), new Vector3(0.145f, 0.012f, 0.145f), Quaternion.Euler(90f, 0f, 0f), darkIronMat, false);
            CreateBox("Arc_Green", panelRoot.transform, new Vector3(-0.190f, 0.024f, -0.068f), new Vector3(0.032f, 0.016f, 0.008f), greenEmissiveMat, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 38f);
            CreateBox("Arc_Amber", panelRoot.transform, new Vector3(-0.145f, 0.052f, -0.068f), new Vector3(0.042f, 0.016f, 0.008f), hazardMat, false);
            CreateBox("Arc_Red", panelRoot.transform, new Vector3(-0.100f, 0.024f, -0.068f), new Vector3(0.032f, 0.016f, 0.008f), redEmissiveMat, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, -38f);

            GameObject needlePivot = new GameObject("HeatNeedlePivot");
            needlePivot.transform.SetParent(panelRoot.transform, false);
            needlePivot.transform.localPosition = new Vector3(-0.145f, -0.012f, -0.072f);
            CreateBox("NeedleBlade", needlePivot.transform, new Vector3(0f, 0.028f, 0f), new Vector3(0.012f, 0.060f, 0.008f), redEmissiveMat, false);
            CreateCyl("NeedleHub", needlePivot.transform, Vector3.zero, new Vector3(0.024f, 0.008f, 0.024f), Quaternion.Euler(90f, 0f, 0f), brassMat, false);

            // 2) 3 Physical glass Integrity Bulbs (top-right)
            Renderer[] bulbs = new Renderer[3];
            for (int i = 0; i < 3; i++)
            {
                GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bulb.name = $"IntegrityBulb_{i}";
                Object.DestroyImmediate(bulb.GetComponent<Collider>());
                bulb.transform.SetParent(panelRoot.transform, false);
                bulb.transform.localPosition = new Vector3(0.02f + i * 0.068f, 0.038f, -0.068f);
                bulb.transform.localScale = Vector3.one * 0.044f;
                Renderer br = bulb.GetComponent<Renderer>();
                br.sharedMaterial = hazardMat;
                bulbs[i] = br;
            }

            // 3) Coolant / Steam Pressure Bar (bottom-right, glowing cyan-white tube!)
            CreateBox("CoolantTubeBack", panelRoot.transform, new Vector3(0.09f, -0.038f, -0.060f), new Vector3(0.22f, 0.034f, 0.012f), darkIronMat, false);
            GameObject coolantAnchor = new GameObject("CoolantFillPivot");
            coolantAnchor.transform.SetParent(panelRoot.transform, false);
            coolantAnchor.transform.localPosition = new Vector3(-0.012f, -0.038f, -0.069f);
            GameObject coolantFill = CreateBox("CoolantBarFill", coolantAnchor.transform, new Vector3(0.10f, 0f, 0f), new Vector3(0.20f, 0.022f, 0.010f), cyanEmissiveMat, false);

            // 4) Recessed Red Warning Dome Lamp (top center edge)
            GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "WarningDomeLamp";
            Object.DestroyImmediate(dome.GetComponent<Collider>());
            dome.transform.SetParent(panelRoot.transform, false);
            dome.transform.localPosition = new Vector3(0f, 0.118f, -0.01f);
            dome.transform.localScale = new Vector3(0.095f, 0.075f, 0.095f);
            Renderer domeRend = dome.GetComponent<Renderer>();
            domeRend.sharedMaterial = redEmissiveMat;
            Light domeLight = dome.AddComponent<Light>();
            domeLight.type = LightType.Point;
            domeLight.range = 2.2f;
            domeLight.intensity = 0.35f;

            DiegeticHandlebarPanel panel = panelRoot.AddComponent<DiegeticHandlebarPanel>();
            panel.ConfigureParts(localDolly, netDolly, needlePivot.transform, bulbs, coolantAnchor.transform, coolantFill.GetComponent<Renderer>(), domeRend, domeLight, inspectRend, inspectLight);

            return (inspectRend, inspectLight, domeRend, domeLight);
        }

        public static SovietTruckIntro BuildSovietTruck(
            Transform parent,
            BombDollyController dolly,
            Transform playerTransform,
            Material oliveMat,
            Material darkIronMat,
            Material steelMat,
            Material tireMat,
            Material glassMat,
            Material headlightMat,
            Material taillightMat,
            Material hazardMat,
            Material woodBenchMat = null,
            bool parkedInLobbyMode = false)
        {
            GameObject root = new GameObject("SovietCargoTruck_UralZiL");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.position = parkedInLobbyMode ? Vector3.zero : new Vector3(0f, 0f, -15.4f);

            GameObject bounceRoot = new GameObject("TruckBodyBounceRoot");
            bounceRoot.transform.SetParent(root.transform, false);

            // Flatbed chassis frame rails (deck top at y = 0.56m, width = 2.85m, length = 4.80m; +Z faces blast door!)
            CreateBox("ChassisRail_L", bounceRoot.transform, new Vector3(-0.78f, 0.36f, -0.45f), new Vector3(0.18f, 0.24f, 6.8f), darkIronMat, false);
            CreateBox("ChassisRail_R", bounceRoot.transform, new Vector3(+0.78f, 0.36f, -0.45f), new Vector3(0.18f, 0.24f, 6.8f), darkIronMat, false);
            CreateBox("CargoBed_Deck", bounceRoot.transform, new Vector3(0f, 0.50f, 0f), new Vector3(2.85f, 0.12f, 4.80f), steelMat, true);

            // Steel/wood drop-sides + cab bulkhead wall (keep rear +Z open for tailgate ramp!)
            CreateBox("BedSide_Left", bounceRoot.transform, new Vector3(-1.38f, 1.02f, 0f), new Vector3(0.10f, 0.94f, 4.80f), oliveMat, true);
            CreateBox("BedSide_Right", bounceRoot.transform, new Vector3(+1.38f, 1.02f, 0f), new Vector3(0.10f, 0.94f, 4.80f), oliveMat, true);
            CreateBox("BedWall_CabFront", bounceRoot.transform, new Vector3(0f, 1.56f, -2.35f), new Vector3(2.85f, 2.00f, 0.12f), oliveMat, true);

            // ===== ARCHED MILITARY CANVAS CANOPY (drab-olive, open rolled-back rear flap facing +Z!) =====
            float[] hoopZs = { -2.20f, -0.75f, 0.70f, 2.18f };
            for (int h = 0; h < hoopZs.Length; h++)
            {
                float hz = hoopZs[h];
                CreateBox($"CargoHoop_L_{h}", bounceRoot.transform, new Vector3(-1.34f, 1.98f, hz), new Vector3(0.055f, 1.08f, 0.055f), darkIronMat, false);
                CreateBox($"CargoHoop_R_{h}", bounceRoot.transform, new Vector3(+1.34f, 1.98f, hz), new Vector3(0.055f, 1.08f, 0.055f), darkIronMat, false);
                CreateBox($"CargoArch_L_{h}", bounceRoot.transform, new Vector3(-0.98f, 2.66f, hz), new Vector3(0.84f, 0.055f, 0.055f), darkIronMat, false).transform.localRotation = Quaternion.Euler(0f, 0f, 28f);
                CreateBox($"CargoArch_R_{h}", bounceRoot.transform, new Vector3(+0.98f, 2.66f, hz), new Vector3(0.84f, 0.055f, 0.055f), darkIronMat, false).transform.localRotation = Quaternion.Euler(0f, 0f, -28f);
                CreateBox($"CargoArch_Top_{h}", bounceRoot.transform, new Vector3(0f, 2.88f, hz), new Vector3(1.26f, 0.055f, 0.055f), darkIronMat, false);
            }

            // Drab-olive canvas sides + curved roof panels (open rear flap facing tailgate!)
            CreateBox("Canopy_SideL", bounceRoot.transform, new Vector3(-1.37f, 1.98f, 0f), new Vector3(0.045f, 1.06f, 4.46f), oliveMat, false);
            CreateBox("Canopy_SideR", bounceRoot.transform, new Vector3(+1.37f, 1.98f, 0f), new Vector3(0.045f, 1.06f, 4.46f), oliveMat, false);
            CreateBox("Canopy_SlopeL", bounceRoot.transform, new Vector3(-0.98f, 2.70f, 0f), new Vector3(0.86f, 0.045f, 4.48f), oliveMat, false).transform.localRotation = Quaternion.Euler(0f, 0f, 28f);
            CreateBox("Canopy_SlopeR", bounceRoot.transform, new Vector3(+0.98f, 2.70f, 0f), new Vector3(0.86f, 0.045f, 4.48f), oliveMat, false).transform.localRotation = Quaternion.Euler(0f, 0f, -28f);
            CreateBox("Canopy_RoofTop", bounceRoot.transform, new Vector3(0f, 2.91f, 0f), new Vector3(1.28f, 0.045f, 4.48f), oliveMat, false);
            CreateBox("Canopy_FrontCap", bounceRoot.transform, new Vector3(0f, 2.48f, -2.28f), new Vector3(2.68f, 0.86f, 0.045f), oliveMat, false);

            // Rolled-back rear canvas flap tied cleanly above the open tailgate
            CreateCyl("Canopy_RolledRearFlap", bounceRoot.transform, new Vector3(0f, 2.76f, 2.24f), new Vector3(0.24f, 0.68f, 0.24f), Quaternion.Euler(0f, 0f, 90f), oliveMat, false);
            CreateBox("Canopy_TieStrapL", bounceRoot.transform, new Vector3(-0.56f, 2.78f, 2.24f), new Vector3(0.06f, 0.28f, 0.28f), darkIronMat, false);
            CreateBox("Canopy_TieStrapR", bounceRoot.transform, new Vector3(+0.56f, 2.78f, 2.24f), new Vector3(0.06f, 0.28f, 0.28f), darkIronMat, false);

            // Subtle warm dim interior dome light hanging from center canopy rib (zero shadow cost!)
            GameObject domeGo = new GameObject("CanopyDomeLight");
            domeGo.transform.SetParent(bounceRoot.transform, false);
            domeGo.transform.localPosition = new Vector3(0f, 2.78f, 0.30f);
            CreateCyl("DomeFixture", domeGo.transform, Vector3.zero, new Vector3(0.20f, 0.06f, 0.20f), Quaternion.identity, darkIronMat, false);
            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(bulb.GetComponent<Collider>());
            bulb.name = "DomeBulb";
            bulb.transform.SetParent(domeGo.transform, false);
            bulb.transform.localPosition = new Vector3(0f, -0.04f, 0f);
            bulb.transform.localScale = new Vector3(0.14f, 0.08f, 0.14f);
            bulb.GetComponent<Renderer>().sharedMaterial = headlightMat;
            Light domeLight = domeGo.AddComponent<Light>();
            domeLight.type = LightType.Point;
            domeLight.color = new Color(1.0f, 0.78f, 0.46f, 1f);
            domeLight.intensity = 5.4f;
            domeLight.range = 6.2f;
            domeLight.shadows = LightShadows.None;

            // ===== DUAL LENGTHWISE WOODEN-SLAT TROOP BENCHES (clear center lane = 1.96m >= 1.40m for BombDolly!) =====
            Material benchMat = woodBenchMat != null ? woodBenchMat : oliveMat;
            for (int side = -1; side <= 1; side += 2)
            {
                string tag = side < 0 ? "L" : "R";
                float bx = side * 1.15f;
                CreateBox($"TroopBench_{tag}_Slat", bounceRoot.transform, new Vector3(bx, 0.96f, 0.25f), new Vector3(0.34f, 0.06f, 3.60f), benchMat, true);
                CreateBox($"TroopBench_{tag}_Bk1", bounceRoot.transform, new Vector3(side * 1.24f, 0.76f, -1.10f), new Vector3(0.06f, 0.36f, 0.08f), darkIronMat, false);
                CreateBox($"TroopBench_{tag}_Bk2", bounceRoot.transform, new Vector3(side * 1.24f, 0.76f, 0.25f), new Vector3(0.06f, 0.36f, 0.08f), darkIronMat, false);
                CreateBox($"TroopBench_{tag}_Bk3", bounceRoot.transform, new Vector3(side * 1.24f, 0.76f, 1.60f), new Vector3(0.06f, 0.36f, 0.08f), darkIronMat, false);
            }

            // Boxy Soviet olive cab (local -Z away from bunker door)
            CreateBox("Cab_MainBox", bounceRoot.transform, new Vector3(0f, 1.56f, -3.15f), new Vector3(2.38f, 1.56f, 1.48f), oliveMat, true);
            CreateBox("Cab_Hood", bounceRoot.transform, new Vector3(0f, 1.22f, -4.38f), new Vector3(1.88f, 0.88f, 1.05f), oliveMat, false);
            CreateBox("Cab_Windshield", bounceRoot.transform, new Vector3(0f, 1.88f, -3.90f), new Vector3(1.96f, 0.56f, 0.06f), glassMat, false);
            CreateBox("Cab_BumperFront", bounceRoot.transform, new Vector3(0f, 0.68f, -4.96f), new Vector3(2.50f, 0.24f, 0.22f), darkIronMat, false);
            CreateBox("Cab_Grille", bounceRoot.transform, new Vector3(0f, 1.18f, -4.91f), new Vector3(1.52f, 0.58f, 0.06f), darkIronMat, false);
            CreateBox("RearBumper", bounceRoot.transform, new Vector3(0f, 0.36f, 2.42f), new Vector3(2.60f, 0.16f, 0.18f), hazardMat, false);

            // Twin round headlights (-Z slicing through fog!)
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject hl = CreateCyl($"Headlight_{(side < 0 ? "L" : "R")}", bounceRoot.transform, new Vector3(side * 0.94f, 1.05f, -4.95f), new Vector3(0.28f, 0.08f, 0.28f), Quaternion.Euler(90f, 0f, 0f), headlightMat, false);
                Light spot = hl.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.color = new Color(1.0f, 0.93f, 0.72f, 1f);
                spot.intensity = 12f;
                spot.range = 26f;
                spot.spotAngle = 46f;
                spot.shadows = LightShadows.None;
                hl.transform.localRotation = Quaternion.Euler(8f, 180f, 0f);
            }

            // Twin rear red taillights (+Z glowing against concrete bunker wall & blast door!)
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject tl = CreateBox($"Taillight_{(side < 0 ? "L" : "R")}", bounceRoot.transform, new Vector3(side * 1.12f, 0.42f, 2.49f), new Vector3(0.22f, 0.14f, 0.06f), taillightMat, false);
                Light rLight = tl.AddComponent<Light>();
                rLight.type = LightType.Point;
                rLight.color = new Color(1.0f, 0.16f, 0.10f, 1f);
                rLight.intensity = 3.2f;
                rLight.range = 5.0f;
                rLight.shadows = LightShadows.None;
            }

            // 6 heavy off-road tires (2 front steer + 4 twin rear duals)
            Transform[] wheels = new Transform[6];
            float[] wheelZ = { -4.10f, -4.10f, 0.35f, 0.35f, 1.50f, 1.50f };
            float[] wheelX = { -1.20f, +1.20f, -1.24f, +1.24f, -1.24f, +1.24f };
            for (int i = 0; i < 6; i++)
            {
                float width = i < 2 ? 0.32f : 0.46f;
                GameObject w = CreateCyl($"TruckWheel_{i}", root.transform, new Vector3(wheelX[i], 0.48f, wheelZ[i]), new Vector3(0.96f, width * 0.5f, 0.96f), Quaternion.Euler(0f, 0f, 90f), tireMat, false);
                wheels[i] = w.transform;
            }

            // Hinged Rear Tailgate Unloading Ramp (zero lip snag!)
            GameObject tailgatePivot = new GameObject("TailgateRampPivot");
            tailgatePivot.transform.SetParent(bounceRoot.transform, false);
            tailgatePivot.transform.localPosition = new Vector3(0f, 0.56f, 2.40f);
            tailgatePivot.transform.localRotation = Quaternion.Euler(14.4f, 0f, 0f);

            CreateBox("TailgateRamp_Deck", tailgatePivot.transform, new Vector3(0f, -0.04f, 1.125f), new Vector3(2.60f, 0.08f, 2.25f), steelMat, true);
            GameObject toeApron = CreateBox("Tailgate_ToeApron", tailgatePivot.transform, new Vector3(0f, -0.045f, 2.30f), new Vector3(2.60f, 0.06f, 0.36f), hazardMat, true);
            toeApron.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            CreateBox("Tailgate_RailL", tailgatePivot.transform, new Vector3(-1.26f, 0.08f, 1.125f), new Vector3(0.08f, 0.16f, 2.20f), hazardMat, false);
            CreateBox("Tailgate_RailR", tailgatePivot.transform, new Vector3(+1.26f, 0.08f, 1.125f), new Vector3(0.08f, 0.16f, 2.20f), hazardMat, false);

            // Bed anchor transforms (bomb dolly + clear disembark deck aisle + 4 bench seats!)
            GameObject dollyAnchor = new GameObject("DollyBedAnchor");
            dollyAnchor.transform.SetParent(bounceRoot.transform, false);
            dollyAnchor.transform.localPosition = new Vector3(0f, 0.66f, 0.72f);

            GameObject playerAnchor = new GameObject("PlayerBedAnchor");
            playerAnchor.transform.SetParent(bounceRoot.transform, false);
            playerAnchor.transform.localPosition = new Vector3(0f, 0.60f, -1.62f);

            Transform[] seatAnchors =
            {
                MakeSeat(bounceRoot.transform, "SeatAnchor_0_LeftRear",   new Vector3(-1.02f, 0.56f, 1.38f), 58f),
                MakeSeat(bounceRoot.transform, "SeatAnchor_1_RightRear",  new Vector3(+1.02f, 0.56f, 1.38f), -58f),
                MakeSeat(bounceRoot.transform, "SeatAnchor_2_LeftFront",  new Vector3(-1.02f, 0.56f, -0.45f), 46f),
                MakeSeat(bounceRoot.transform, "SeatAnchor_3_RightFront", new Vector3(+1.02f, 0.56f, -0.45f), -46f)
            };

            // Open-top stenciled Soviet Supply Crate mounted on accessible rear-left flank (-X faces Quartermaster in Lobby!)
            // Offset clear of TruckWheel_4 (max.x=1.47 world in Lobby => local x <= -1.535 on inner wall).
            BuildTruckSideSupplyCrate(bounceRoot.transform, new Vector3(-1.96f, 0.36f, 2.02f), benchMat, darkIronMat, hazardMat);

            SovietTruckIntro intro = root.AddComponent<SovietTruckIntro>();
            intro.ConfigureRig(bounceRoot.transform, tailgatePivot.transform, wheels, dollyAnchor.transform, playerAnchor.transform, dolly, playerTransform, seatAnchors, !parkedInLobbyMode);
            return intro;
        }

        private static TruckCargoCrate BuildTruckSideSupplyCrate(Transform parent, Vector3 localPos, Material woodMat, Material steelMat, Material hazardMat)
        {
            GameObject root = new GameObject("TruckSideSupplyCrate");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;

            // Sturdy steel mounting brackets tying crate flush to truck bed rail
            CreateBox("MountArmA", root.transform, new Vector3(0.50f, 0.14f, -0.22f), new Vector3(0.56f, 0.08f, 0.08f), steelMat, false);
            CreateBox("MountArmB", root.transform, new Vector3(0.50f, 0.14f, +0.22f), new Vector3(0.56f, 0.08f, 0.08f), steelMat, false);

            // Open-top wooden-and-steel crate (~0.85m W x 0.65m D x 0.55m H)
            CreateBox("Crate_Floor", root.transform, new Vector3(0f, 0.04f, 0f), new Vector3(0.85f, 0.06f, 0.65f), woodMat, true);
            CreateBox("Crate_WallF", root.transform, new Vector3(0f, 0.28f, -0.30f), new Vector3(0.85f, 0.52f, 0.05f), woodMat, true);
            CreateBox("Crate_WallB", root.transform, new Vector3(0f, 0.28f, +0.30f), new Vector3(0.85f, 0.52f, 0.05f), woodMat, true);
            CreateBox("Crate_WallL", root.transform, new Vector3(-0.40f, 0.28f, 0f), new Vector3(0.05f, 0.52f, 0.65f), woodMat, true);
            CreateBox("Crate_WallR", root.transform, new Vector3(+0.40f, 0.28f, 0f), new Vector3(0.05f, 0.52f, 0.65f), woodMat, true);
            CreateBox("Crate_TrimTop", root.transform, new Vector3(-0.40f, 0.53f, 0f), new Vector3(0.08f, 0.04f, 0.68f), hazardMat, false);
            CreateBox("Crate_TrimB", root.transform, new Vector3(0f, 0.53f, +0.30f), new Vector3(0.88f, 0.04f, 0.08f), hazardMat, false);

            // Lid hinged wide open toward truck wall so tossing items in is super easy!
            GameObject lid = CreateBox("Crate_OpenLid", root.transform, new Vector3(0.41f, 0.86f, 0f), new Vector3(0.85f, 0.045f, 0.65f), woodMat, false);
            lid.transform.localRotation = Quaternion.Euler(0f, 0f, -84f);

            // Clear yellow stencil lettering ("СНАРЯЖЕНИЕ / GEAR") + diegetic "STOWED: 0/6" readout (sized cleanly inside 0.65m flank)
            TextMesh label = CreateCrateText("GearStencil", root.transform, "GEAR / СНАРЯЖ.", new Vector3(-0.44f, 0.36f, 0f), 90f, 0.014f, new Color(0.98f, 0.78f, 0.20f, 1f));
            TextMesh readout = CreateCrateText("StowedManifest", root.transform, "STOWED: 0/6", new Vector3(-0.44f, 0.19f, 0f), 90f, 0.014f, new Color(0.92f, 0.94f, 0.86f, 1f));
            CreateCrateText("GearStencilRear", root.transform, "GEAR / СНАРЯЖ.", new Vector3(0f, 0.34f, 0.34f), 180f, 0.015f, new Color(0.98f, 0.78f, 0.20f, 1f));

            // Soft warm rim highlight (LightShadows.None => 0 shadow-atlas cost!)
            Light rim = new GameObject("CrateWarmRim").AddComponent<Light>();
            rim.transform.SetParent(root.transform, false);
            rim.transform.localPosition = new Vector3(-0.55f, 1.32f, 0.20f);
            rim.type = LightType.Point;
            rim.color = new Color(1.0f, 0.80f, 0.44f, 1f);
            rim.intensity = 1.05f;
            rim.range = 3.2f;
            rim.shadows = LightShadows.None;

            // Generous throw-to-stow trigger volume inside the open rim
            GameObject trigGo = new GameObject("CrateStowTrigger");
            trigGo.transform.SetParent(root.transform, false);
            trigGo.transform.localPosition = new Vector3(0f, 0.36f, 0f);
            BoxCollider trig = trigGo.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.size = new Vector3(0.86f, 0.56f, 0.66f);

            GameObject origin = new GameObject("StowOrigin");
            origin.transform.SetParent(root.transform, false);
            origin.transform.localPosition = new Vector3(0f, 0.08f, 0f);

            TruckCargoCrate crate = trigGo.AddComponent<TruckCargoCrate>();
            crate.Configure(origin.transform, readout, 6);
            return crate;
        }

        private static TextMesh CreateCrateText(string name, Transform parent, string text, Vector3 localPos, float rotY, float charSize, Color col)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 42;
            tm.characterSize = charSize;
            tm.color = col;
            Shader zSh = Shader.Find("Klaxon/DepthTestedText");
            if (zSh != null && tm.font != null && tm.font.material != null)
            {
                Material m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Greybox/KlaxonWhiteZText.mat");
                if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
            }

            return tm;
        }

        private static Transform MakeSeat(Transform parent, string name, Vector3 localPos, float localYawDeg)
        {
            GameObject s = new GameObject(name);
            s.transform.SetParent(parent, false);
            s.transform.localPosition = localPos;
            s.transform.localRotation = Quaternion.Euler(0f, localYawDeg, 0f);
            return s.transform;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject CreateCyl(string name, Transform parent, Vector3 localPos, Vector3 scale, Quaternion localRot, Material mat, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }
    }
}
