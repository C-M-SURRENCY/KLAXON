using Klaxon.BombDolly;
using Klaxon.Containment;
using Klaxon.Core;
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
            inspectLight.range = 3.2f;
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
            domeLight.range = 3.2f;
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
            Material hazardMat)
        {
            GameObject root = new GameObject("SovietCargoTruck_UralZiL");
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(0f, 0f, -15.4f); // 6.0m pad clearance in front of closed blast door!

            GameObject bounceRoot = new GameObject("TruckBodyBounceRoot");
            bounceRoot.transform.SetParent(root.transform, false);

            // Flatbed chassis frame rails (deck top at y = 0.56m, width = 2.8m, length = 4.8m; +Z faces blast door!)
            CreateBox("ChassisRail_L", bounceRoot.transform, new Vector3(-0.78f, 0.36f, -0.45f), new Vector3(0.18f, 0.24f, 6.8f), darkIronMat, false);
            CreateBox("ChassisRail_R", bounceRoot.transform, new Vector3(+0.78f, 0.36f, -0.45f), new Vector3(0.18f, 0.24f, 6.8f), darkIronMat, false);
            CreateBox("CargoBed_Deck", bounceRoot.transform, new Vector3(0f, 0.50f, 0f), new Vector3(2.85f, 0.12f, 4.80f), steelMat, true);

            // Steel/wood drop-sides + cab bulkhead wall (keep rear +Z open for tailgate ramp!)
            CreateBox("BedSide_Left", bounceRoot.transform, new Vector3(-1.38f, 1.02f, 0f), new Vector3(0.10f, 0.94f, 4.80f), oliveMat, true);
            CreateBox("BedSide_Right", bounceRoot.transform, new Vector3(+1.38f, 1.02f, 0f), new Vector3(0.10f, 0.94f, 4.80f), oliveMat, true);
            CreateBox("BedWall_CabFront", bounceRoot.transform, new Vector3(0f, 1.18f, -2.35f), new Vector3(2.85f, 1.24f, 0.12f), oliveMat, true);

            // Arched Ural canvas-hoop ribs (open headroom so first-person view inside bed stays crisp!)
            float[] hoopZs = { -2.2f, -0.4f, 1.4f, 2.25f };
            for (int h = 0; h < hoopZs.Length; h++)
            {
                CreateBox($"CargoHoop_L_{h}", bounceRoot.transform, new Vector3(-1.34f, 2.12f, hoopZs[h]), new Vector3(0.06f, 1.35f, 0.06f), darkIronMat, false);
                CreateBox($"CargoHoop_R_{h}", bounceRoot.transform, new Vector3(+1.34f, 2.12f, hoopZs[h]), new Vector3(0.06f, 1.35f, 0.06f), darkIronMat, false);
                CreateBox($"CargoHoop_Top_{h}", bounceRoot.transform, new Vector3(0f, 2.80f, hoopZs[h]), new Vector3(2.74f, 0.06f, 0.06f), darkIronMat, false);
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
                spot.intensity = 14f;
                spot.range = 28f;
                spot.spotAngle = 46f;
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
                rLight.range = 8.5f;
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
            tailgatePivot.transform.localRotation = Quaternion.Euler(14.4f, 0f, 0f); // lowered rest angle for preview

            // Ramp deck (thickness 0.08m, top flush with hinge y=0.56!)
            CreateBox("TailgateRamp_Deck", tailgatePivot.transform, new Vector3(0f, -0.04f, 1.125f), new Vector3(2.60f, 0.08f, 2.25f), steelMat, true);
            // Smooth sloped toe lip apron so raycast wheels glide seamlessly onto concrete floor
            GameObject toeApron = CreateBox("Tailgate_ToeApron", tailgatePivot.transform, new Vector3(0f, -0.045f, 2.30f), new Vector3(2.60f, 0.06f, 0.36f), hazardMat, true);
            toeApron.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);

            // Side safety curb rails on ramp
            CreateBox("Tailgate_RailL", tailgatePivot.transform, new Vector3(-1.26f, 0.08f, 1.125f), new Vector3(0.08f, 0.16f, 2.20f), hazardMat, false);
            CreateBox("Tailgate_RailR", tailgatePivot.transform, new Vector3(+1.26f, 0.08f, 1.125f), new Vector3(0.08f, 0.16f, 2.20f), hazardMat, false);

            // Bed anchor transforms (bomb dolly + player safely anchored inside during reverse!)
            GameObject dollyAnchor = new GameObject("DollyBedAnchor");
            dollyAnchor.transform.SetParent(bounceRoot.transform, false);
            dollyAnchor.transform.localPosition = new Vector3(0f, 0.66f, 0.72f);
            dollyAnchor.transform.localRotation = Quaternion.identity;

            GameObject playerAnchor = new GameObject("PlayerBedAnchor");
            playerAnchor.transform.SetParent(bounceRoot.transform, false);
            playerAnchor.transform.localPosition = new Vector3(0f, 0.60f, -1.28f);
            playerAnchor.transform.localRotation = Quaternion.identity;

            SovietTruckIntro intro = root.AddComponent<SovietTruckIntro>();
            intro.ConfigureRig(bounceRoot.transform, tailgatePivot.transform, wheels, dollyAnchor.transform, playerAnchor.transform, dolly, playerTransform);
            return intro;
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
